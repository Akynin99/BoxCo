# BOXCO — technical plan

Approved 2026-08-09. Derived from `GDD_BOXCO_sorting_depot.md`, which is a living draft: where this plan and
the GDD disagree, the GDD wins on *what the game is* and this plan wins on *how it is built*.

## 1. The game in one paragraph

Co-op depot simulator for 1–4 players (demo). Trucks arrive in waves (~90 s), players unload the dock, sort
parcels into four storage sectors, hand them to customers at the window, and carry the rare defective parcel
(ticking, leaking) to the isolator. A shift is 12 minutes. One resource: money. Between shifts: five
purchases and free rebuilding of the warehouse. The end of shift report attributes every mistake by name.
Solo is playable with one AI worker.

Four consequences that drive every technical decision:

- **The content engine is the product.** A parcel is one mesh, one sticker and a row of data; its contents
  are never modelled, only revealed as a line of text in the report. A content update must be assets only.
- **Chaos is the product.** No roles, no station locks. Nothing may be gated behind one player.
- **Audio is a mechanic, not polish.** Defect detection is perceptual — a 3D sound everyone nearby hears.
- **Networking is the main risk**, and the GDD pre-empts it with three rules (see §4).

## 2. Architecture

1. **The host is the only writer of game state.** Clients send intent, the host validates and mutates, the
   result replicates. One serialisation point resolves every race over a box, a slot or a purchase.
2. **Content is addressed by id**, and travels over the network as an index into a deterministic registry.
3. **State is flat records, objects are views.** "Which parcel occupies which cells" is a record; GameObjects
   only visualise records. Late join, reconnect and the save file read the same records.
4. **A shift phase machine limits which requests are legal at all.** No racks move during a shift, no
   parcels are carried during build mode. Whole classes of race conditions become impossible by design.
5. **No framework built for a hypothetical future.**

| Layer | What | Where |
|---|---|---|
| Definitions | Immutable authored content + balance | `Assets/BoxCo/Content`, indexed by `DefinitionRegistry` |
| Authoritative state | SyncTypes + host-only simulation (waves, customers, economy, event log) | FishNet behaviours, host services |
| Presentation | Meshes, stickers, audio, particles, UI | local on every client |
| Persistence | JSON snapshot of the same records | host only, one slot |

Scenes: `Boot` (services, network manager) → `Depot` (the only gameplay scene; lobby, shift, build mode and
the report are phases and UI on top of it).

### Storage model

Everything a parcel can be put on is a **cell grid**, and every parcel is a whole number of cells on every
axis. Metres are derived from the cell size, never authored separately, so geometry and rules cannot drift
apart — a shelf is exactly as deep as the cells it offers.

- `StorageSurface` — a rectangular grid with a headroom in cells. A shelf is one. So is **the top face of
  every parcel**, which is what makes stacking work without a second system.
- `CellGrid` — occupancy only: which parcel holds which cells. This is the record that gets replicated from
  M2 and saved from M7; it is deliberately free of Unity types.
- A stacked parcel rests on exactly one surface below it, never bridging two parcels. Support is therefore a
  single reference rather than a search, and the rule stays visible to the player: it fits on that box or it
  does not.
- A tower is carried, validated and placed as one unit. The base decides the footprint (everything above is
  no larger, by the stacking rule) and the tallest branch decides the height.
- Free physics only ever touches a *loose* parcel. A tower that is set down stays standing and comes apart on
  four defined events: it is thrown, another parcel hits it hard enough, a player walks into it, or its base
  tilts past a threshold. Landing flat after a deliberate drop is not one of them.

**How this replicates (built in M2).** Stacking is expressed locally with transform parenting, but that
parenting is *never* what travels over the network. A parcel replicates where it is, not what it hangs off:
`{definition index, state, carrier, surface reference, origin cell}`, where a surface reference is either a
shelf on the layout or the top face of another parcel identified by that parcel's network id. Every client
rebuilds parenting and position from those fields.

This avoids nesting networked objects inside each other, which is the expensive way to do stacking, and it
keeps the same records serving replication, late join and the save file. It also means a tower is not a thing
that can desync as a unit: each parcel independently knows the one surface it stands on.

Four rules that came out of actually building it, each earned the hard way:

- **The placement is one value, not several.** State, carrier, surface and cell change together or not at all.
  Sent separately they arrive separately, and a client would briefly believe a parcel is parked on a surface
  it has not heard of yet.
- **Applying a placement must be idempotent.** Replicated state can be delivered twice - a host receives its
  own change both as the server and as its own client - and an apply that corrupts state on the second pass
  produces a bug that appears on the host only, which is a miserable thing to chase.
- **A parcel's transform is only synchronised while it is loose.** Held, its position comes from a hand that
  is already replicated; parked, from a surface and a cell that are already replicated. Syncing it anyway
  wastes bandwidth on every shelved box and fights the parenting a prediction depends on.
- **Every refusal is answered.** A silent no is indistinguishable from a dropped keypress, and the losing side
  of a race is exactly who most needs to be told what happened.

## 3. Core data model

| Bucket | Parcel | Elsewhere |
|---|---|---|
| Static definition | id, size class, sticker, destination, route, defect, reveal text, spawn weight, fragile flag; cell footprint per size class in `BalanceConfig` | destinations, defects, equipment, customer archetypes, `BalanceConfig` |
| Networked authoritative | instance id, definition index, lifecycle state, carrier, defect active, pickup code, supporting surface + origin cell | phase + end time, money, cell grids, truck manifest, customer queue, layout, claims |
| Host-only runtime | perishable decay timer, `placedBy` for attribution | wave schedule, event log, AI job queue |
| Persistent | parked records: surface + origin cell + definition (+ decay) | money, shift number, purchases, layout, format version |
| Local / visual | mesh, sticker, code text, tick sound, puddle decals, placement ghost | animation, HUD, report screen, customer barks |

Parcel lifecycle (authoritative): `InTruckManifest → Held(player) → InFlight → Loose → Parked(surface, cell)
→ HandedOver`, with `Lost` when a truck leaves loaded and `Spoiled` when a cold parcel decays outside the
fridge. A parcel parked on another parcel's top surface is how a stack is represented — there is no separate
stack object.

**The contract this buys:** a new parcel type, destination, price or reveal line is an asset. A new defect is
an asset plus a sound; code is needed only for a new *behaviour*. A new station is an equipment definition
plus a prefab carrying a storage surface with its own cell grid — the fridge, the pallet truck bed and the
pickup counter are all the same component with different cell counts.

## 4. Networking model

FishNet, host-authoritative (the host plays), transport via Multipass: Tugboat for local iteration,
FishySteamworks (Steam relay) for real sessions. No dedicated servers. **No in-game voice chat** — cut on
2026-08-09; players use Discord.

Canonical flow:

```
client: interaction → ServerRpc Request
host:   validate (exists? free? in range? right phase?) → mutate → replicate
client: OnChange → presentation
denied: TargetRpc → local feedback, no rollback of state that never changed
```

**Latency model (decided 2026-08-09).** Nothing tactile may wait for a round trip:

- **Own movement** — client-authoritative NetworkTransform. Zero input latency, no prediction machinery.
  Remote avatars interpolate ~100 ms behind; unavoidable and unreadable at this pace.
- **Grab / place / drop** — optimistic local prediction. The initiator sees the box in hand immediately and
  sends the request; the host's confirmation normally matches the prediction, so nothing flickers. On a lost
  race the host denies and the loser's box visibly snaps away — rare, and thematically a feature.
- **Throws and falls** — every client simulates the flight locally from a broadcast throw event; the host's
  simulation is authoritative for *outcomes* and sends a settle position. Two events instead of a stream of
  transforms.
- **Money, purchases, handovers, equipment claims** stay strict request→confirm. Latency is imperceptible
  there and a desynced wallet would be a real bug.
- **Parcels at rest are kinematic.** They cannot be kicked around. Ambient physics on shared objects is the
  main desync generator; impulses come only from explicit actions.

Explicitly rejected: full client-side physics for shared objects (no judge for two simulations of one
contested box) and FishNet's prediction/rollback stack (weeks of work for a competitive problem this game
does not have).

Edge cases that must be tested (M2 and M9): two players racing for one box / slot / purchase; disconnect
while carrying (parcel drops where the avatar stood); late join and reconnect (rejoin maps by SteamID so
attribution survives); acting on stale state; host quitting (session ends — no host migration in the demo).

## 5. Milestones

Estimates are clean solo days — a dependency ordering, not a promise.

**Progress as of 2026-08-09:** M0 and M1 done. M1 went further than planned — the flat slot list became the
cell grid described in §2, with stacking. That was scope added deliberately, because the fridge, the pallet
truck and the pickup counter now cost a configuration rather than a system.

**Audio spike result (2026-08-09): passed.** A ticking parcel among ten, in a depot with four spatialised
noise sources, is found by ear quickly and without hesitation. The GDD's central bet — that a defect can
announce itself well enough to be hunted — holds, so the isolator, the missed-defect penalty and the whole
perceptual-inspection design stay in. Re-test at M4 with four people talking over each other, which is the
condition that actually matters.

| # | Milestone | Days | Gate it closes |
|---|---|---|---|
| M0 | ✅ Foundation: stack compiles, folders, definition registry, greybox, offline controller | 2–3 | R7 version compatibility |
| M1 | ✅ Offline carry slice: interaction, carrying, throwing, cell grid, stacking, audio spike | 2–3 | carrying feels good; a tick is audible |
| M2 | ✅ Same over the network, 2 players, races, disconnects, prediction | 5–6 | **first multiplayer interaction test — passed** |
| M3 | Crude shift: truck → racks → window → money → report | 5–6 | **first 2-player gameplay test** |
| M4 | Steam invites, 4 players, ticking defect, isolator | 5–6 | **the gate: is it audible, is it funny** |
| M5 | 25 parcel types, conveyor, leaking, sorting audit, report v1, full 12 minutes | 6–8 | **first full shift** |
| M6 | Shop: pallet truck, fridge + perishables | 4–5 | does new cargo really break the layout |
| M7 | Build mode, expansion, save | 6–7 | **first progression playtest** |
| M8 | Solo AI worker | 4–5 | solo playability |
| M9 | Reconnect and session resilience | 3–4 | R8 state integrity |
| M10 | Performance and proxy LOD | 3–4 | R6 |
| M11 | Polish to a complete demo | 5–7 | — |

**M4 is a real gate.** The GDD says that if nobody laughs after twenty minutes with four people, the project
closes rather than continues. The plan deliberately spends no day on M5+ before that check.

## 6. Schedule reality

Sum: ~50–60 clean days, i.e. 10–12 weeks solo for the full demo. The GDD's "3–4 weeks" is realistic only up
to the M4 gate (~20 days), which is almost certainly what it meant. Decide on the full demo after the gate.
Cuts that do not damage the core hypothesis (chaos co-op + attribution + perceptual defects), in order:
AI worker; warehouse expansion; second conveyor; leaking defect; customer archetypes down to one model.
Never cut: the report with attribution, waves + window + queue, ticking + isolator, the 25 stickers, basic
build mode, saving.

## 7. GDD ambiguities

None of these block M0–M2. A4, A5 and A12 are wanted before M3.

| # | Question | Placeholder until answered |
|---|---|---|
| A1 | Demo scope lists 4 stations, §5 lists 6 (packing, cleaning) | no packing station; cleaning is what happens to puddles (A8) |
| A2 | Fragile cargo appears in the balance table and report but not the demo scope | `fragile` flag exists in data, no mechanic |
| A3 | Pallet truck is both a base dock tool and purchase #1 | start without it, so the first purchase is felt |
| A4 | ✅ **Answered:** a destination is where the parcel is addressed to. Each destination owns a rack sector, sorting means putting a parcel in the sector its address belongs to, and the pickup code carries that sector | — |
| A5 | ✅ **Answered:** an isolated parcel can be taken back out and handed over. A customer whose parcel is lost for good can be turned away by the player. A customer whose parcel is merely still somewhere in the depot comes back on a later day | — |
| A6 | When is a sorting mistake locked in? | wrong handover instantly; sector mistakes audited at end of shift, so re-sorting fixes them |
| A6b | **Does a parcel merely thrown onto a shelf count as sorted?** It lies there physically but occupies no cells, so the end of shift audit cannot see it. Three options: it does not count (throwing is fast but has to be tidied up), it counts (snapping becomes optional), or it settles into free cells by itself. This changes the tempo of the whole sorting loop and is needed before M5. | does not count — a loose parcel is invisible to storage |
| A7 | Is spoiled perishable the same as the leaking defect? | separate `Spoiled` state: lost payout, not a 150 penalty |
| A8 | What cleans up puddles with no cleaning station? | they evaporate after N seconds; slippery while present |
| A9 | Is isolated cargo paid for? Does it still bang? Superseded in part by A5: the customer does come and the parcel can be fetched back out, so what is the penalty for handing over a parcel that is still defective? | fetching it out and handing it over pays normally but counts as a delivered defect; bang only outside the isolator |
| A20 | ✅ **Agreed:** turning a customer away and customers returning on a later day both wait for persistence. In M3 an unserved customer simply leaves | — |
| A21 | ✅ **Answered:** one isolator per defect type. Four were named, not three - ticking, leaking, moving, stinking - which is exactly the `DefectBehaviour` set, so the rooms are generated one per registered defect rather than counted in code. Adding a defect asset adds its room | — |
| A22 | ⚠️ **Answered: taking parcels *from* customers is a new mechanic.** This is a second cargo flow the GDD does not have anywhere - not in the shift loop, not in the economy, not in the report. It inverts the depot: today cargo enters by truck and leaves by window; this makes it also enter by window, and presumably leave by truck. Needed before it can be built: does an outgoing parcel have to be sorted or stored before collection, does the truck gain a loading phase, is it paid on acceptance or on dispatch, and does it count toward the shift's parcel quota? **Recommended: build it after M5**, once the one-directional loop is proven - a second flow doubles the debugging surface of a loop that does not exist yet | outbound only until the questions above are answered |
| A10 | Does ticking explode mid-shift? | no, only at end of shift |
| A11 | Solo promises an AI worker, but hiring is purchase #5 at 5000 | one free AI in solo from shift one; the purchase is an extra hire |
| A12 | ✅ **Answered:** rooms, not one hall. A large central rack room, and from it doors to the isolator space, to the customer room with the service windows, and to the truck bay | — |
| A13 | Is XL carried by one player? | yes, with a speed penalty; two-handed oversize is EA. Shelves no longer refuse XL by a flag — it fits or it does not, by cells. To keep it homeless, make shelves shallower than its footprint |
| A14 | Parcel schema has no price, pickup code or spawn weight | price from size/route tables in `BalanceConfig`, code generated at runtime, weight on the definition |
| A15 | Stink is described as an effect of spoiled perishables, but is not a demo defect | puddle without the cloud in the demo |
| A17 | "You'll have to demolish something" — selling equipment is undefined | equipment is never sold, only moved |
| A18 | Does the save belong to the host? | yes, one slot, host-owned; the wallet is shared |
| A19 | Language (GDD is Russian, Next Fest traffic is English) | all game text lives in data; decide the language set by M11 |
| — | **Voice chat is still promised in GDD §10** but was cut on 2026-08-09. The EA "dispatcher with a PA system" idea rested entirely on it. Designer decision needed. |

## 8. Critical path

```
M0 foundation → M1 carry/snap offline → M2 the same networked (2p)
  → M3 crude shift → M4 Steam + 4p + ticking  ◀── GATE
  → M5 content + conveyor + full 12 minutes → M6 shop → M7 build mode + save
  → M8 AI, M9 reconnect, M10 performance → M11 polish → complete demo
```

| Check | After | Clean days in |
|---|---|---|
| First multiplayer interaction test — **passed 2026-08-09** | M2 | ~10 |
| First 2-player gameplay test | M3 | ~15 |
| First 4-player chaos/fun test | M4 | ~21 |
| First full 12-minute shift | M5 | ~28 |
| First progression playtest | M7 | ~39 |

## 9. Post-demo / EA

Live cargo, oversize, valuables and a safe, a second window, 12 destinations, 5–6 players, pen, forklift,
night shift, second floor, second location, cosmetics. Cheap hooks taken now because they cost nothing:
`Pen`/`Wide` routes and `Alive`/`Stinking` defects already exist in the enums but never spawn; a pen, a safe
or a fridge is a storage surface with a different cell count rather than a new system; the pickup window is an
instance, not a singleton; destinations and player counts are data. Not pre-built: multi-carrier oversize,
second floor, host migration.
