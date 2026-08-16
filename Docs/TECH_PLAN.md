# BOXCO — technical plan

Approved 2026-08-09. Derived from `GDD_BOXCO_sorting_depot.md`, which is a living draft: where this plan and
the GDD disagree, the GDD wins on *what the game is* and this plan wins on *how it is built*.

## 1. The game in one paragraph

Co-op depot simulator for 1–4 players (demo). A shift is one truck and about 12 minutes. It arrives loaded
with parcels addressed to this town; players empty it, sort them onto the racks and hand them over at the
window. Meanwhile customers walk up with parcels addressed *elsewhere*, which are taken in, stored, and then
loaded into that same truck before it leaves. The rare defective parcel (ticking, leaking) goes to the
isolator instead. Dispatching the truck ends the day and opens the report, which attributes every mistake by
name. One resource: money. Between shifts: five purchases and free rebuilding of the warehouse. Solo is
playable with one AI worker.

Four consequences that drive every technical decision:

- **The content engine is the product.** A parcel is one mesh, one sticker and a row of data; its contents
  are never modelled, only revealed as a line of text in the report. A content update must be assets only.
- **Chaos is the product.** No roles, no station locks. Nothing may be gated behind one player.
- **Audio is a mechanic, not polish.** Defect detection is perceptual — a 3D sound everyone nearby hears.
- **Networking is the main risk**, and the GDD pre-empts it with three rules (see §4).

### The day, end to end (decided 2026-08-09, extends the GDD)

Cargo moves in two directions, and the truck is the clock.

| Phase | What is possible | Ends when |
|---|---|---|
| **Unloading** | The truck is full. Parcels come out, get sorted onto the racks, get handed to customers. Customers also start arriving with parcels of their own. | The last parcel leaves the truck bed |
| **Loading** | The empty truck accepts parcels. Anything on the racks may be put in — correctly or not. | A player presses the dispatch button, or the shift timer runs out |
| **Report** | Nothing. The truck is closed and gone. | The players close it |

- **Inbound cargo is addressed here.** Almost all of what the truck brings is for a customer in this town: it
  is sorted, then collected at the window against a pickup code. The exception is a parcel this depot itself
  misrouted on an earlier day, which comes back still addressed away and has to be shipped again.
- **Outbound cargo is addressed away.** Only customers produce it. It is taken in at the window, stored like
  anything else, and its whole purpose is to be in the truck when the truck leaves.
- **The truck's route is random and may be two destinations at once.** A parcel loaded for a destination the
  truck is not visiting is a paid mistake, charged once when the truck goes; a later truck brings it back and
  it has to be shipped correctly after all.
- **Nothing is finished in one day.** A customer may hand in a parcel for a city no truck is visiting this
  shift, so outbound cargo waits on the racks for the right route. The warehouse carries over between shifts
  and the depot is never empty at the start of a day. Storage is therefore a resource before the shop ever
  sells more of it.
- **The two phases never overlap.** Loading cannot begin while a single parcel is still on the bed, which
  makes "is the truck empty" the only state the phase machine has to watch, and makes the switch legible in
  the room rather than announced by UI.

The report is itemised by where the money came from — handed to customers, shipped out — and every penalty is
a line of its own with the name of whoever earned it. That is the one part of the design that must not be
simplified: the whole co-op hypothesis is that the day ends with an argument about the list.

Two things this needs from systems that already exist, and nothing more: **the truck bed is a
`StorageSurface`** with a cell grid, exactly like a shelf, and **the service window sill is another one** —
that is how a parcel physically changes hands in either direction. Loading is placement, unloading is a pick
up, and both are already networked. The new code is the phase machine, the route roll, the scoring and the
button.

The consequence for content is that a destination is now two kinds of thing: **local** destinations name
sectors of this town and are what inbound parcels are sorted by, **remote** ones are cities the truck drives
to and are what outbound parcels are addressed to. That is a flag on `DestinationDefinition` and more assets,
not a second system — rack sectors are still generated one per destination.

### Entering a session (decided 2026-08-10)

The game opens on a main menu, offline: Multiplayer, Settings, Customisation (a stub until it is designed),
Quit. Multiplayer either creates a room or joins one by address. Creating or joining loads the gameplay scene
once, and that is the last load a player ever sees — from the moment a session exists, every transition is
physical.

Players spawn in the **mail car** (built 2026-08-10, from primitives until the authored train lands): a
train car docked flush against the depot's east wall, windows facing away, scenery streaming past them while
the crew configures. The journey is fake - the car never moves, the world outside the windows does -
because a vehicle that really carried players would need moving-platform physics for a trick invisible from
inside. Starting the shift eases the scenery to a stop, the door into the hall opens, and the crew walks
out; once the last player steps off, the door seals and the empty car pulls away. The doorway is cut to
the car and sealed by its body, truck-and-garage style, so it is never a way outside.

Two buttons on the car's end wall: one opens the invite panel, the other starts the shift. **Anyone may
press start** — this is a game with no roles, and a lobby that waits for one particular person to notice a
button is a worse problem than an impatient start. The teleport that used to move the crew is gone; walking
out of the doors replaced it, exactly as planned. What remains for later is the tunnel — there is nothing to
stream yet, so there is nothing for it to hide. Late joiners during a shift skip the car and spawn on the
floor, since by then it has usually already left.

Before Steam, an invite is an address: the panel shows the host's address with a copy button, and the main
menu can join by one. It is one view; Steam later replaces its backend, not the flow. A host who leaves ends
the session for everyone — there is no host migration, by plan.

The dev loop survives untouched: pressing Play in `Depot` still auto-hosts or auto-joins and skips the menu,
because Multiplayer Play Mode virtual players cannot click through one. The menu path is exercised from
`Boot`.

### The truck arrives (decided 2026-08-10)

The truck stops being parked scenery. It waits on the street west of the hall, drives up when the shift
starts, and docks against the wall; the garage door opens onto the open end of its bed, so the doorway is
sealed by the truck itself and there is never a way outside. Dispatch closes the door and the truck drives
off. A window beside the door is how the crew watches it come and go.

Two phases carry the theatre — `TruckArriving` and `TruckLeaving` — and everything else derives: the door is
a pure function of phase, and the truck moves kinematically from the phase-change tick on every client, which
is the conveyor rule applied to a lorry. Parked parcels ride the bed for free, because a parked parcel's
position comes from its surface rather than the network. Customers stop teleporting the same way: the queue
slot replicates as before, and the walk to it is local presentation.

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
| Authoritative state | SyncTypes + host-only simulation (shift phases, the truck, customers, economy, event log) | FishNet behaviours, host services |
| Presentation | Meshes, stickers, audio, particles, UI | local on every client |
| Persistence | JSON snapshot of the same records | host only, one slot |

Scenes: `Boot` (services, then the offline main menu) → `Depot` (the only gameplay scene; the waiting room
and the depot floor are two areas of one world, and the shift, build mode and the report are phases and UI
on top of it). Entering a room loads `Depot` once; nothing loads after that — see §1.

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

### Interface (decided 2026-08-09)

Everything on screen today - the prompt, the shift banner, the address card, the report, the pause menu and
its settings - is **IMGUI**, drawn from code in `OnGUI`. That is a deliberate placeholder, not a choice of UI
framework: it costs no prefabs, no canvas assets and no inspector wiring, which is what let each mechanic
arrive with a readable interface on the same day it was built.

It cannot ship. IMGUI allocates every frame, does not scale with resolution, has no gamepad navigation and
cannot be styled. The pause menu in particular is the most photographed screen in the game.

**The replacement is UI Toolkit, pulled forward into M4.5 (2026-08-10)**: the main menu and the waiting room
need real menus anyway, so the whole migration rides along — menus first, HUD second, done when `OnGUI`
appears nowhere. Not uGUI: menus with tabs, sliders and a rebinding list are exactly what UXML and USS are
for, the markup lives apart from the code so a designer can move things without a programmer, and it is the
system Unity is actually developing. Two risks are named up front, and both are checked in a player build in
the first stage rather than the last: the font must cover Cyrillic, and runtime click handling under the
Input System package must be proven.

## 3. Core data model

| Bucket | Parcel | Elsewhere |
|---|---|---|
| Static definition | id, size class, sticker, destination, route, defect, reveal text, spawn weight, fragile flag; cell footprint per size class in `BalanceConfig` | destinations, defects, equipment, customer archetypes, `BalanceConfig` |
| Networked authoritative | instance id, definition index, lifecycle state, carrier, defect active, pickup code, supporting surface + origin cell | phase + end time, money, cell grids, today's truck route, customer queue, layout, claims |
| Host-only runtime | perishable decay timer, `placedBy` for attribution | wave schedule, event log, AI job queue |
| Persistent | parked records: surface + origin cell + definition (+ decay) | money, shift number, purchases, layout, format version |
| Local / visual | mesh, sticker, code text, tick sound, puddle decals, placement ghost | animation, HUD, report screen, customer barks |

Parcel lifecycle (authoritative): `Held(player) → InFlight → Loose → Parked(surface, cell)`, entered either
from the truck bed or from a customer at the window, and left by `HandedOver` (to a customer) or `Dispatched`
(the truck drove off with it). A `Dispatched` parcel whose destination the truck was not visiting is charged
as a misroute and comes back in a later manifest, so nothing but `Spoiled` — a cold parcel that decayed
outside the fridge — actually removes a parcel from the game. Being in the truck is not a lifecycle state:
the bed is a storage surface, so a parcel waiting there is `Parked` like any other. A parcel parked on another parcel's top surface is how a stack is represented — there is no separate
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

**M4.5 is built (2026-08-10).** The game opens on a menu, a session is created or joined by address, the
crew waits in a room until somebody starts the shift, the truck drives in behind a garage door cut to its own
bed, customers walk to the window, and every pixel of interface is UI Toolkit with `OnGUI` gone from the
project. Three things are worth keeping:

- **A note between scenes, not a service.** `SessionIntent` holds host-or-join and nothing else, so the
  launcher never learns that menus exist - and pressing Play straight into `Depot` still works, which is the
  only way Multiplayer Play Mode can test two players.
- **Presentation is derived, not sent.** The truck's phase and the tick it started on already replicate, and
  that is enough for every machine to place a moving lorry, a rising door and a walking customer. A client
  joining mid-journey lands on the same answer as everybody else.
- **One block of colour.** Every interface colour is a variable in `BoxCo.uss`; the real palette arrives with
  the 3D assets and will cost a dozen lines.

**M4's solo half is built (2026-08-10).** All four defects exist and are findable: ticking is heard,
stinking hangs in a haze, a live parcel twitches, a leak spouts from the lid. Isolator rooms have pens, a
night in the right pen turns a parcel back into ordinary cargo, and anything still broken when the truck
leaves goes off and costs 150 with somebody's name on it. What is left of M4 needs people: Steam invites,
four players, and re-running the audio spike with everyone talking at once. De-gated on 2026-08-10 — it runs
whenever people are available, and nothing waits for it (see §5).

Three decisions worth keeping:

- **A defect belongs to the box, not to the type.** It was authored on `ParcelDefinition` and that made the
  parcel card read the defect out loud - a type that always ticks is a label players learn instead of a sound
  they hunt. It is now instance state rolled by the host at spawn, and the authored field survives only for
  content that is meant to be always suspicious.
- **Only the mesh shakes.** The collider, the cell grid and anything stacked on top hang off the parcel root,
  so a twitching box occupies exactly the cells it did and towers on it stand still. Shaking the root would
  have made a live parcel unstackable.
- **A defect with no signal never spawns.** Detectability is a property of the asset - a sound, an effect or a
  shake - and a defect authored without one stays out of the world rather than shipping an unavoidable
  penalty.

Beyond the plan, and worth the days they cost the moment anybody else plays this: a pause menu that stops the
world only in solo, settings that persist, a rebindable control scheme, and an F1 sheet. All IMGUI, all
placeholder (§2).

**M3 is built and unproven.** The phase machine, the truck, the window, the queue, the economy and a report
that names players all exist and run. The truck bed, the counter and the racks are one component with
different cell counts, so unloading, loading and both directions of handover needed no placement code of
their own. A pause menu with persisted settings came along with it, which was not in the plan and is worth
the day it cost the moment somebody else has to play this.

What closes M3 is not more code: **a player build and a two-player session.** Play mode is not proof, and the
one milestone nobody built shipped magenta.

The three loose ends going into M4: defects do not spawn at all yet, A9 needs an answer before the isolator
can score anything, and A29 - how many towns against how many routes - can only be settled by playing.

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
| M3 | Crude shift, both directions: truck unload → racks → window → take-in → truck load → dispatch → report → next day on the same racks | 7–9 | **first 2-player gameplay test** |
| M4 | Steam invites, 4 players, audio re-test — floats until people are available; ~~defects, isolator~~ ✅ | 5–6 | is it audible, is it funny — **de-gated 2026-08-10**, blocks nothing |
| M4.5 | ✅ Front end: main menu, waiting room, invite-by-address, UI Toolkit everywhere, the arriving truck, walking customers | 7–9 | menu → room → shift, two players — **in a build, still to run** |
| M5 | 25 parcel types, conveyor, leaking, sorting audit, report v1, full 12 minutes | 6–8 | **first full shift** |
| M6 | Shop: pallet truck, fridge + perishables | 4–5 | does new cargo really break the layout |
| M7 | Build mode, expansion, save | 6–7 | **first progression playtest** |
| M8 | Solo AI worker | 4–5 | solo playability |
| M9 | Reconnect and session resilience | 3–4 | R8 state integrity |
| M10 | Performance and proxy LOD | 3–4 | R6 |
| M11 | Polish to a complete demo, including the real interface in UI Toolkit (see §2) | 5–7 | — |

**The M4 gate was removed on 2026-08-10, by the designer's call.** The four-player fun check still exists —
the GDD's question of whether anybody laughs has not been answered, only postponed — but it needs people who
are not currently available, and waiting on it had started to block everything else. It now floats: it runs
whenever there are hands, no later milestone waits for it, and the plan accepts that some built work may end
up postdating a failed check.

## 6. Schedule reality

Sum: ~59–72 clean days, i.e. 12–15 weeks solo for the full demo — M3 grew by the second cargo flow (A22),
and M4.5 added the front end: menu, waiting room, UI Toolkit and the truck that actually arrives. The GDD's
"3–4 weeks" was realistic up to the four-player check (~20 days), which is almost certainly what it meant;
that check is now unscheduled, so the full-demo decision has no fixed date either.
Cuts that do not damage the core hypothesis (chaos co-op + attribution + perceptual defects), in order:
AI worker; warehouse expansion; second conveyor; leaking defect; customer archetypes down to one model.
Never cut: the report with attribution, the truck's two phases, window + queue, ticking + isolator, the 25 stickers, basic
build mode, saving.

## 7. GDD ambiguities

None of these block M0–M2. A4, A5 and A12 were wanted before M3 and are answered. A23, A24, A26, A29 and A30 came out of A22 and were agreed on
2026-08-09. They are still guesses at a mechanic the GDD does not contain rather than things the GDD says,
so they are worth re-reading once the loop is playable — A29 in particular can only be settled by playing.

| # | Question | Placeholder until answered |
|---|---|---|
| A1 | Demo scope lists 4 stations, §5 lists 6 (packing, cleaning) | no packing station; cleaning is what happens to puddles (A8) |
| A2 | Fragile cargo appears in the balance table and report but not the demo scope | `fragile` flag exists in data, no mechanic |
| A3 | Pallet truck is both a base dock tool and purchase #1 | start without it, so the first purchase is felt |
| A4 | ✅ **Answered:** a destination is where the parcel is addressed to. Each destination owns a rack sector, sorting means putting a parcel in the sector its address belongs to, and the pickup code carries that sector. **Amended by A22:** inbound parcels are all addressed to this town, so they cannot be sorted by city. A destination gains a local/remote flag — local ones are town sectors and sort the inbound flow, remote ones are truck routes and address the outbound flow | — |
| A5 | ✅ **Answered:** an isolated parcel can be taken back out and handed over. A customer whose parcel is lost for good can be turned away by the player. A customer whose parcel is merely still somewhere in the depot comes back on a later day | — |
| A6 | When is a sorting mistake locked in? **Amended 2026-08-09:** there is no wrong handover any more. A customer reads the code off whatever lands on the counter and takes their parcel or says it is not theirs, so the window cannot be got wrong - only got slowly. The mistakes that remain are the truck's route and a customer who ran out of patience | sector mistakes audited at end of shift, so re-sorting fixes them |
| A6b | **Does a parcel merely thrown onto a shelf count as sorted?** It lies there physically but occupies no cells, so the end of shift audit cannot see it. Three options: it does not count (throwing is fast but has to be tidied up), it counts (snapping becomes optional), or it settles into free cells by itself. This changes the tempo of the whole sorting loop and is needed before M5. | does not count — a loose parcel is invisible to storage |
| A7 | Is spoiled perishable the same as the leaking defect? | separate `Spoiled` state: lost payout, not a 150 penalty |
| A8 | What cleans up puddles with no cleaning station? | they evaporate after N seconds; slippery while present |
| A23b | ✅ **Answered 2026-08-10:** a parcel that spends the night in the pen for its own defect is ordinary cargo the next morning. Containment is a state a parcel passes through on its way back to being deliverable, not the end of its life - without this an isolator is a bin, a posted defect can never be shipped, and the pens fill up over a long session until there is nowhere to put the next one | — |
| A9 | Is isolated cargo paid for? Does it still bang? Superseded in part by A5: the customer does come and the parcel can be fetched back out, so what is the penalty for handing over a parcel that is still defective? | fetching it out and handing it over pays normally but counts as a delivered defect; bang only outside the isolator |
| A20 | ✅ **Built 2026-08-10:** a customer at the window can be sent home with a key of its own, for a small penalty. It exists because a parcel really can be gone - misrouted, blown up, buried - and a queue whose front cannot be cleared eats the whole shift behind it. Customers still do not come back on a later day; that part waits | — |
| A21 | ✅ **Answered:** one isolator per defect type. Four were named, not three - ticking, leaking, moving, stinking - which is exactly the `DefectBehaviour` set, so the rooms are generated one per registered defect rather than counted in code. Adding a defect asset adds its room | — |
| A22 | ✅ **Answered, and it replaces the GDD's shift structure.** Cargo runs both ways: the truck brings parcels addressed here (plus this depot's own misroutes coming back), customers bring only parcels addressed away. Outbound cargo is stored like any other and loaded into the same truck. The truck has an unloading phase and a loading phase, the second beginning the moment the bed is empty; a dispatch button closes it, and its departure ends the day. Loading a parcel for a destination the truck is not visiting is a penalty. See §1 "The day, end to end". It lands in M3, not after M5 — deferring it would mean building the shift loop twice | — |
| A23 | ✅ **Agreed.** The GDD's waves are gone: it describes trucks every ~90 s across a 12-minute shift, A22 describes one truck whose departure *is* the end of the day. These cannot both be true, and the truck wins. It describes trucks arriving every ~90 s across a 12-minute shift; A22 describes one truck whose departure *is* the end of the day. These cannot both be true | one truck per shift. Its cargo is sized to fill the 12 minutes. Revisit at M5 when the full shift is first tuned |
| A24 | ✅ **Agreed:** the shift timer forces the truck out; the button only ends the day early. | the shift timer forces the truck out; the button only ends it early. An unbounded day is not a state the report can be written from |
| A25 | ✅ **Answered:** yes, a customer may hand in a parcel for a city the truck is not visiting today. It stays in the warehouse until a truck goes there. Note the two different meanings of "saved": cargo surviving **from one shift to the next inside a session** is just state that nobody clears, and belongs in M3; cargo surviving **quitting the game** is a file, and stays in M7 | — |
| A26 | ✅ **Agreed:** paid on dispatch. | on dispatch. The report the design asks for has a "shipped" line, and paying at both ends would double-count. Accepting a parcel and never shipping it earns nothing and costs nothing |
| A27 | ✅ **Answered:** yes, a parcel handed in by a customer can be defective. Inspection now has two doors instead of one, which is the strongest version of the mechanic — a stranger puts a ticking box on your counter and walks off | the rule is in from M3; the spawn weight for defective take-ins stays at 0 until M4, because until the isolator exists such a parcel has nowhere to go |
| A28 | ✅ **Answered:** a parcel sent to the wrong city is not lost — a later truck returns it, and it must then be shipped correctly. The penalty is charged once, when it leaves | — |
| A29 | ✅ **Agreed on a starting value, but this one is only settled by playing.** How many remote destinations against how many routes a day? With N cities and 2 routes an outbound parcel waits ~N/2 shifts, and the racks quietly fill with cargo nobody can ship yet | 2–3 remote destinations in M3, so a parcel rarely waits more than a day. This is the number that decides whether storage pressure is a mechanic or a softlock, and only playing can set it |
| A30 | ✅ **Agreed.** Follows from A27: what may a player do with a defective parcel a customer is holding out? Refuse it at the window, take it and isolate it, or take it and ship it? | take it, and it is then an ordinary defect — isolating it is right and shipping it is a penalty. Refusing at the window is the same feature as turning a customer away (A20), so it waits for the same milestone |
| A31 | The new menus force the language half of A19 early: Russian menus over English prompts is not a state anything ships in | the visible interface speaks Russian for now, matching the people who will playtest it; proper localisation stays an M11 question |
| A32 | What is a room code before Steam? | the host's address, on the invite panel with a copy button, joined by a field in the main menu. One view — Steam later replaces its backend, not the flow |
| A33 | How long does the truck take to drive in and out? | a few seconds each, in `BalanceConfig`. Pure theatre, tuned by eye |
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
  → M3 crude shift → M4.5 front end
  → M5 content + conveyor + full 12 minutes → M6 shop → M7 build mode + save
  → M8 AI, M9 reconnect, M10 performance → M11 polish → complete demo

M4 (Steam, 4 players, the fun check) floats beside the path: it runs whenever
people are available, and nothing waits for it.
```

| Check | After | Clean days in |
|---|---|---|
| First multiplayer interaction test — **passed 2026-08-09** | M2 | ~10 |
| First 2-player gameplay test | M3 | ~17 |
| Menu → room → shift, two players, in a build | M4.5 | ~25 |
| First full 12-minute shift | M5 | ~32 |
| First progression playtest | M7 | ~43 |
| First 4-player chaos/fun test | M4 | whenever people are available (+5–6 days when it runs) |

## 9. Post-demo / EA

Live cargo, oversize, valuables and a safe, a second window, 12 destinations, 5–6 players, pen, forklift,
night shift, second floor, second location, cosmetics. Cheap hooks taken now because they cost nothing:
`Pen`/`Wide` routes and `Alive`/`Stinking` defects already exist in the enums but never spawn; a pen, a safe
or a fridge is a storage surface with a different cell count rather than a new system; the pickup window is an
instance, not a singleton; destinations and player counts are data. Not pre-built: multi-carrier oversize,
second floor, host migration.
