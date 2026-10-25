# BOXCO — engineering plan

Rewritten 2026-08-20 for **GDD v2** — the chapter set in `Docs/GDD/` (owned by the game designer,
imported from Confluence). The previous plan tracked the single-file draft GDD; that game was a
city-sorting depot with timed shifts and hidden defects. GDD v2 is a different frame: **we are a
parcel pickup point (ПВЗ)**, there are **no timers anywhere**, cargo arrives as a **shrink-wrapped
pallet**, damage is **caused by players** rather than hidden in boxes, and the pressure is space and
consumables, not a clock.

Everything below M5 describes the new frame. History: M0–M4.5 shipped against GDD v1 and their
engineering survives — the network architecture, the storage model, the front end and the vehicle
theatre all carry over. The gameplay written on top of them is what changes.

## 1. What the game is now, end to end

One day, no clocks:

```
УТРО ──▶ ДЕНЬ ──▶ ВЕЧЕР ──▶ НОЧЬ ──▶ СВОДКА ──▶ УТРО
```

- **Morning.** Consequences of the night materialise (puddles, slid boxes — M6); the pallet from
  yesterday evening stands untouched; world news (M10). Ends automatically after a short beat.
- **Day.** Opens by button. A finite list of clients comes to the window one at a time, nobody has a
  patience meter, and the length of the list *is* the length of the day. Four parallel jobs: the
  window, taking returns, unpacking the pallet, tidying. Day ends when the last client leaves.
- **Evening.** The one vehicle arrives: it leaves tomorrow's pallet and takes everything flagged
  outbound. Loading is the whole crew's job. The red button sends it off.
- **Night.** No time at all. Unpack leftovers, restore damaged boxes (M6), buy and rearrange (M9).
  The green button ("Открыться") ends it.
- **Summary.** The svodka screen: per-crew totals and per-player attribution. It names the guilty;
  the morning shows the cost. Closing it starts the next morning.

Cargo model: every parcel is born with an **owner client** who will come for it on a known day, so
"asked for a parcel that does not exist" is impossible by construction. A parcel is a cube S/M/L with
a storage condition, a fragile flag, a code `ЗОНА-NNNN`, and a condition (intact / damp / crushed /
opened — the damaged states arrive in M6). Money is **commission per handed-over parcel**; the only
negative number in the game is the buyout for cargo we ourselves ruined (M6). Two meters: progress
(only up, unlocks content) and reputation (swings, changes conditions).

## 2. What carries over unchanged

- Host-authoritative state, client prediction with refusal, presentation derived from replicated
  ticks. All of it is exactly what a timerless, button-driven day needs.
- `StorageSurface` + cell grid as the one storage concept: shelves, the truck bed, counters, parcel
  tops — and now pallet layers.
- The front end: menu → train → depot, pause, settings, help, UI Toolkit everywhere.
- Builders-from-primitives with config-driven dimensions; every builder is one replacement seam for
  authored art.
- The co-op philosophy (no mechanic needs two players) and per-player attribution via
  `LastHandledBy` — GDD v2 asks for exactly this in §08.

## 3. What is deleted

Cities/destinations and truck routes; the 12-minute shift clock and every deadline; customer
patience; hidden defects (ticking/leaking/alive/stinking), isolator rooms, overnight neutralisation;
`ParcelDefinition`/`DestinationDefinition`/`DefectDefinition` and their content assets (parcel
*types* no longer exist — a parcel is its instance data). The registry keeps configs and prefabs.

## 4. Milestones

Re-cut 2026-09-15 for **GDD v2.1** (the September chapter set; what changed is in §8). M6.5 goes
before M8 because it is small, it corrects rules the game now gets wrong, and M8 — the biggest chunk
left — builds on its night rules.

| Milestone | Contents | Status |
|---|---|---|
| M0–M4.5 | greybox, carrying, storage, net, front end, train | ✅ under GDD v1 |
| M5 — ПВЗ core | new parcel model, phase machine (morning→svodka), pallet, owner-born clients, commission, progress/reputation, zone racks, svodka | ✅ |
| M6 — damage | damp/crushed states, fragile-throw, cold chain + fridge, puddles + mop, packing kits, shelf refusal, buyout, утилизатор | ✅ |
| M6.5 — night rules v2 & pallet v2 ✅ | damp cascade down contact layers (one layer per night, no depth limit); puddle rules v2 (1 m, appears the night the cascade reaches a surface, soaks everything in it that night, on shelves and tables too); spoiled boxes stay where they are (no slide-off); `сухо` retired; pallet film cut by one interaction, unpacking in any order, boxes cannot go back on the pallet | ✅ |
| M8.1 — handling & metric ✅ | player metric from §10 (1.7 / 1.55 / 2.5 / L 2.0 / reach 1.8) in the balance config; the arm, shown only while carrying; crosshair reacts to a target; Q is hold-to-charge with a bar on the box and mass in the range; ЛКМ places where the player looks; a thrown stack scatters; L does not fit the top shelf | ✅ |
| M8.2 — hidden properties & instruments ✅ | a bare box shows only size, tape, waybill and zone — the storage stripe is gone and the HUD card no longer names cold or fragile; the X-ray scanner with its own screen (snowflake / cracked glass); mechanical scales with a white-and-red dial and a spring that clicks or rings; the `heavy` property, its mass, and its overnight crush of one layer a night to a depth of two, reset when it is moved | ✅ |
| M8.3 — hand states ✅ | the five hand states of §10 enforced as one rule: a box, a tool, or nothing; the mop becomes a hand tool with a bracket on the wall; one mop for the whole crew, replicated as a holder id on the session (no prefab, because a tool has a home to go back to); the arm shows whatever is being held; a player who drops out hangs the mop back up | ✅ |
| M8.4 — the stamp and the rag ✅ | one shared stamp with a drum of player drawings, rolled on ПКМ and read off the tool itself; ЛКМ prints on the aimed face at the aimed spot; prints are replicated per parcel (slot, revision, face, u, v) and survive carrying, stacking and late join; redrawing a slot leaves old prints alone, because a print remembers its revision; the solvent rag turns a print into a smudge; a repack takes prints and smudges with the old cardboard | ✅ |
| M8.5 — the stamp editor ✅ | the base desk, with the stamp's holder, the rag and the tablet; pressing it unrolls the drum onto the desk as a strip of paper and moves the camera onto it — the fifth hand state, "режим станции"; ЛКМ picks a frame, the pencil draws and ПКМ turns it over to rub out, the «Готово» tab finishes and Esc does the same; a finished drawing goes to the host as 128 bytes and comes back to everybody as a new revision, so prints already made keep the symbol they were stamped with; a joiner is handed every drawing ever made, in order | ✅ |
| M7.1 — the fitting room ✅ | cabins on the customer side, each with a door that shuts and a shelf the box waits on; a served client leaves the queue and goes in, so the window keeps working (§05); a shut door is the pressure that makes a second cabin worth buying; the rustle from inside and the pleased "mmm" that says they will keep it; the box comes out with its flaps up; kept → commission and progress, returned → on the counter, opened and outbound | ✅ |
| M6.6a — the evening v2: the truck and the jack ✅ | the pallet arrives *on the bed* and the crew roll it off with a pallet jack (рохля) to any floor they can find — no spots, the geometry is the limit; the vehicle leaves only once the bed is clear; the film is cut with a knife from the tool area (the knife is in); shelves take spoiled boxes and boxes stack on them (§04 v2.2) — `IntactOnly` stays on the bed alone | ✅ |
| M6.6b — the film as rubbish ✅ | the cut film lands beside the pallet as a heap that fills the hands like a tool does, is dropped where the player looks or thrown in the bin in the bay, and lying on the floor is solid enough to stop a pallet being set down on it (C16) | ✅ |
| M7.2 — the code, spoken ✅ | the client at the window says the code in a speech bubble over their head (a zone-coloured chip and the code; a bringer says how many returns), drawn by the hud at the head's screen point, visible from anywhere within earshot; the prompt no longer repeats it and only offers the refusal (C29) | ✅ |
| M7.3 — replies ✅ | clients speak at seven moments - at the window, on the way to the cabin (with a dented-box variant), on the way out having kept or declined it, when refused, when their returns are taken - in the same bubble; lines are data in `CustomerLinesConfig` with `{code}`/`{count}`; the host sends only the moment and a line number; refused clients now walk out instead of vanishing (C30) | ✅ |
| M7.4 — the pre-handover check | not built: under §02.1 the box's condition is visible to the naked eye, and §99 asks whether a separate instrument is needed at all (C31) | waits for §99 |
| M7.5 — a client's own shipment ✅ | once progress reaches `shipmentsUnlockProgress`, each day plans `shippersPerDay` senders: a third errand, handled at the counter like returns, whose box is their own - cold/fragile/heavy under the same gates as pallet cargo - and leaves outbound on the evening vehicle; own lines, own jacket colour (C32) | ✅ |
| M9.1 — the ledger ✅ | equipment is a replicated record list (racks, fridge, scales, cabins) built by a keeper on every machine; the ledger on the base desk sells kits by the piece and equipment by the record, at night only, host-validated; progress gates on the lines (C25); content gates — no cold without a fridge, no heavy without the scales, no zone without its rack (C4 reversed); kits are bought, never refilled (C26) | ✅ |
| M9.2 — rearranging ✅ | night-only: aim at a rack, the fridge, the scales or a cabin, a translucent copy follows the aim on the cell grid, ПКМ turns it in quarter steps, ЛКМ sets it down where the floor is free (host-tested with the same overlap the pallet uses); the record's pose is the only thing that changes and the boxes ride along because they are parented to the shelves (C28) | ✅ |
| M9.3 — the premises | §09 v2.2's *expanding the premises* by progress — nothing to build until the GDD says what a bigger hall is (C27) | later |
| M10.1 — the news board ✅ | world events are assets (`WorldEventDefinition`: headline, body, one effect, weight) listed on the registry; the host draws tomorrow's event when tomorrow's pallet is packed and announces it in the morning; a board on the hall wall reads it, the hud shows it for the morning and while the board is aimed at; two placeholder events - a quiet day, and a competitor opening nearby that packs a smaller day (C33) | ✅ |
| **M11 — GDD v2.4 (the task pack)** | fifteen briefs in `Docs/TASKS/` (T01–T15): six parcel shapes on a 10 cm grid, state flags, night rules v2.4, the recipient's name instead of codes and zones, placement v2, the camera as a head, held items and inspect, pallet v2, driving the jack, scales and bin on pallets, scanner v2, the parcel's look, the prototype scene, the client zone, stamp polish. Order, dependencies and designer questions Q1–Q5 in `Docs/TASKS/README.md` | **next** |
| M10 — world, the rest | full svodka spec (waits for §07), garage-sale poster (on top of M10.1), the rest of the event catalog (post-demo) | → демка |
| M4 (floating) | Steam, four players, audio re-test | waits for people |

What is left and in what order, written for the next pass: `Docs/HANDOFF.md`.

Post-demo backlog (designer's own list, §99): garage sale event, тетрис-погрузка, bubble wrap as a
consumable, extra storage conditions and odd shapes, competitors/diversions/meta-events, easter eggs,
thieves, full outbound logistics.

## 5. M5 in detail — what is being built right now

**Parcel.** Instance data replicates as `size` (S/M/L cubes), `storage` (normal/cold), `fragile`,
`condition`, `zone` + `number` (the code), `outbound` flag. No definition index. The mesh is built
from size; the lid carries a colour stripe (storage), the HUD card reads the code. Cold and fragile
*generate* in M5 but have no consequences until M6 — the fridge does not exist yet, so M5 rolls
`storage = normal` only.

**Phases.** `Idle → Waiting → TrainArriving → Morning → Day → TruckArriving → Evening →
TruckLeaving → Night → Summary → Morning…`. Day 1 starts at Morning with the pallet already standing
(the designer's own leaning in §04). The truck rig and garage door reuse the old arriving/leaving
theatre unchanged.

**Pallet.** A 6×6-cell base at the truck bay; parcels pack into full-size layers (L, then M, then S),
each layer a `StorageSurface`; a translucent film box shrinks as layers empty. Top-down rule: a
parcel can be taken only when no layer above it holds anything; nothing can ever be placed back.
Pallet existence replicates as a record list; each machine builds the scenery for itself, and the
parcels on it replicate exactly like parcels anywhere else, so late join costs nothing.

**Clients.** Planned when their pallet spawns: every parcel gets an owner who comes on the pallet's
day, plus a few bringers with returns (outbound-flagged boxes, the old poster flow). One at a time,
no patience. Collector: the right parcel on the counter is taken, commission + progress. **E** is the
player's refusal: reputation down, client leaves, their parcel is flagged outbound (returns to the
aggregator — placeholder, see B5). Day ends when the plan and the queue are both empty.

**Economy.** `commissionBySize`, `shippedPayPerParcel`; progress +1 per handled parcel, reputation −1
per refusal, +1 per clean day. The truck bed accepts only outbound-flagged cargo (predicted and
enforced through the same `CanPlace`).

**Svodka.** The old report panel reworked: issued / returns taken / shipped / refusals, progress and
reputation deltas, per-player blame, and a continue button that starts the morning.

**Turning a box, and keeping the turn.** Holding `Player/Inspect` (RMB) turns the carried box in the
hands, freely, on both axes; the controller drops the look while it is held, so one mouse is never
doing two jobs. The turn itself is local — what the depot must agree on is where the box lands, not
the gesture — and on placement it becomes one of **four quarter turns about the shelf's upright**
(`ParcelOrientation`), sent as a byte inside `ParcelPlacement`.

Four rather than all twenty-four axis-aligned orientations: a parked box is always lid up, because its
lid is the face other boxes stack on and one laid on its side would be a hole in a rack that nothing
could be built over.

Which quarter is chosen by asking the player's question — *which side of this box am I looking at, and
which turn puts it back towards me* — not by taking the smallest turn. They agree whenever the box is
near square already and part company once it has been rolled about, where smallest-turn can leave the
side being read pointing away. Measured against the four candidates, the facing rule's worst case is
45°, which is the floor for a 90° step; smallest-turn reaches 180°.

Every parcel is a cube, so orientation never changes the cells filled and no placement rule moves. The
one thing it does touch is a parcel's own top face: its grid is counter-rotated back square with the
shelf, or cell (0,0) would start from a different corner on every box and a tower would step sideways
as it rose.

**Daylight, driven by work.** The day is one number, 0 (first light) to 1 (deep night), and the depot
walks along it *as the work gets done*: each phase owns a contiguous stretch, and the phase's own
progress says how far along it we are. `GameSession.PhaseProgress` answers with **work** for the
phases that contain work — clients served during the day, outbound cargo loaded during the evening —
and with elapsed seconds only for the beats that are pure theatre (the morning, a vehicle driving).
The work fraction is a replicated float the host recomputes as things happen, and it is deliberately
monotonic: taking a box back off the lorry does not put the sun back up.

`DaylightRig` samples four authored `SkyState` keys (`DepotGreyboxConfig`) around that position and
drives the sun, the flat ambient, the skybox and the depot's lamps. Easing is exponential rather than
constant-speed, so a five-percent step (one client of twenty) and a whole-phase jump both settle over
the same second and a half; a machine joining mid-day starts settled rather than watching a sunrise
it missed.

**No sun, and stars.** `Assets/BoxCo/Art/DepotSky.shader` draws a gradient and a generated star field
and never draws a sun disc — Unity's procedural skybox put a second, brighter sun in the window every
time the light swung. The directional light still moves and still drags the shadows with it. The
material is referenced from the greybox config (not `Resources`, so no name lookup) and instanced at
runtime, or writing colours into it would edit the asset on disk. The hall is roofed with one glazed
skylight over the central aisle - the only real sun indoors, so a patch of daylight crosses the floor
while the lamps do the rest of the lighting.

## 5b. M6 in detail — damage

The first milestone where money goes backwards, and every route into it is something a player did.

**States.** `ParcelCondition` becomes real: intact / damp / crushed / opened. Damp and crushed are one
state — spoiled — wearing two faces, and the face is the lesson: wet means cold cargo was left out,
dented means it was thrown. Opened is not damage (M7's fitting room) and cannot be repaired.

**Two causes, both avoidable by reading.** Fragile plus a throw is instant, with no dice roll
anywhere: the sticker says do not throw. Cold plus a night outside the fridge is the cycle one, and
it leaves a puddle. A puddle soaks whatever loose box is standing in it *the following* night — never
the same night it appeared, so a puddle is a warning the crew get a morning to act on rather than a
trap that has already sprung.

**The night resolves as it ends**, inside `CloseDay` before the svodka is stamped, so the svodka can
name who left what where — and the morning is the first time anyone *sees* the damp boxes and the
puddles. Splitting the accusation from the sight of it is GDD v2 §01's co-op loop, verbatim.

**Shelf = protection**, expressed as one flag: `StorageSurface.IntactOnly`. Racks, the fridge and the
lorry bed take whole cargo only; a box that spoils while on a shelf comes off it the moment it
happens, load and all. Broken boxes live on the floor, in the way, which is the pressure they are for.
`KeepsCold` is the fridge's other flag and the whole of the cold chain.

**Restoration is a place, not a number.** The packing bench mends whatever spoiled box is put on it,
spending one kit off the shelf beneath it. Kits are objects on that shelf, so "two repairs left" is
something the crew can see across the hall and argue about — and the day's second finite resource
after floor space. Nothing refills them: the ledger on the base desk sells them at night (M9.1), by
the piece, and the shelf's length is the only cap on stockpiling.

**The buyout.** Spoiling charges `penaltySpoiled` on the spot, and the wording matters: the aggregator
will not take back what we broke, so we buy the item and it becomes ours. That is what makes the
utiliser coherent — a chute that pays a pittance for something we now own, trading floor for money at
a rate that is never worth it. A spoiled box can also still be handed over: the client takes it and
reputation pays. Fix it, refuse them, or wear it — the three outcomes of §05.

## 5c. The visual prototype kit

Everything visible is procedural - no imported model, texture or asset anywhere - and it all comes
from one system under `Scripts/Visual/`:

- **`MeshKit`** generates the geometry the style is made of: chamfered boxes, low-poly cylinders,
  cones, faceted spheres and seed-jittered rocks. Flat shading everywhere (vertices never shared
  between facets) plus a small chamfer is the entire look. Meshes cache by parameters - a hundred
  parcels are one mesh.
- **`VisualTheme`** (asset in `Content/Config/`) is the one palette and the bevel rules. Restyling
  the game is editing that asset. Arrays (foliage, skin, outfits) exist for seeded variety:
  everything picks deterministically, never through Random, so all machines grow the same world.
- **`PartKit` / `MaterialKit`** place parts (never with colliders) and hand out cached matte,
  translucent and emissive materials off the one greybox template.
- **`CharacterKit`**, **`VehicleKit`**, **`ParcelVisualKit`**, **`EnvironmentKit`** compose models:
  people with heads, arms and caps; the truck's cab, wheels and lights; the mail car's underframe,
  bogies and window frames; taped parcels with labels; trees, bushes, rocks, hills, mountains,
  poles, lamps, rails and fences.

Visual and gameplay stay separated: dressing lives under a `VisualRoot` child, colliders and
surfaces stay where they were, and any kit call can later be swapped for instantiating an authored
prefab without touching logic. The journey outside the train is now three parallax bands (fence
line at full speed, forest at 0.45, mountains at 0.12) whose pieces wrap ahead of the ride, plus an
hour-tinted exponential fog that separates the planes.

**The showcase** (`Scenes/Showcase.unity`, «Галерея моделей» in the main menu) lays every generated
model out on one field: fly camera (F), sprint (Shift), the day on keys 1-4 through
`DaylightRig.OverridePosition`, key list on screen, Esc back to the menu. No session, no network,
no collisions - it is the workbench the style is judged on.

## 6. GDD v2 ambiguities and placeholder decisions

The old A1–A33 list tracked GDD v1 and is retired with it (git history keeps it). New list:

- **B1. Morning/Day/Night buttons.** §01 says morning ends "automatically" but day "opens by
  button", and night ends with «Открыться» while svodka sits between night and morning. Placeholder:
  night → green button → svodka → its continue button → morning → after `morningSeconds` (pacing,
  not pressure) the day begins and clients start walking. Needs the designer to bless the exact
  button count.
- **B2. All economy numbers.** Commission, shipping pay, reputation steps, parcels per day and
  growth, bringers per day — placeholders in `BalanceConfig`, tagged in tooltips.
- **B3. Shelf slots vs geometry.** §10 says S/M/L = 1/2/4 slots with 25/40/60 cm cubes; a 2D cell
  grid cannot express 1/2/4 with square cubes. Placeholder: cell 0.25 m, cubes 1³/2³/3³ cells
  (0.25/0.50/0.75 m), so real capacity ratio is 1/4/9. Designer to say whether 1/2/4 is load-bearing.
- **B4. Zones.** Codes are `ЗОНА-NNNN`; zone labels live in `DepotGreyboxConfig.rackZones` and name
  the racks. Which zone a parcel gets is random; sorting by zone is player convention, not a scored
  rule — nothing in GDD v2 penalises shelving into the "wrong" zone.
- **B5. A parcel whose client left without it.** GDD v2 has no unclaimed-parcel mechanic (§99
  rejects it). Placeholder: after a refusal the parcel is flagged outbound and returns to the
  aggregator that evening, so shelves do not silt up. Same for the day's-end leftovers of refused
  clients.
- **B6. Fitting room capacity, client archetypes, replies, how the code is spoken** — §05 open;
  M5 shows the code in the prompt line as before.
- **B7. Layout.** §06 blocks the level metric and start layout; the current greybox stays, minus the
  isolator wing, plus pallet spots in the bay. Player metrics from §10 (camera 1.55, walk 2.5, L
  slows) land in M8 with the rest of interaction.
- **B8. Vehicle capacity / overflow.** Placeholder: the bed is the capacity; what does not fit stays
  and ships next evening, no penalty.
- **B9. Pallet spots.** Up to 3 pallets stand in the bay; a fourth reuses the oldest spot. Silt is
  meant to be visible («три паллета посреди прохода»), so overlap is a feature until layout lands.
- **B11. What a puddle damages.** §02 gives the "сухо" property its own line (damaged by standing in
  a puddle) but §99 defers сухо to post-demo, while §06 says flatly that everything on the floor is
  vulnerable to puddles. Placeholder: the §06 reading — a puddle soaks any loose box standing in it
  overnight, and сухо when it lands can mean something stricter.
- **B12. Puddles do not grow.** §99 asks the prototype about "скорость роста зоны лужи", which implies
  they spread over time. A growing puddle is a countdown wearing a coat, so for now one appears at full
  size with the night and stays that size until mopped.
- **B13. Handing over a spoiled parcel.** §05 lists it as the third outcome and gives it no price. It
  costs `reputationSpoiledHandover` and pays the normal commission — the client did get their thing.
- **B14. The mop.** §10 makes the mop a tool that occupies the hands, which is the hand-state system in
  M8. Until then a puddle is cleared by holding the interact key on it with free hands.
- **B10. Svodka close.** One player's continue press moves everyone to morning. §08 leaves "who
  presses" open.

- **C1. Spoiled boxes and shelves.** §06 (a stub) says a spoiled box cannot be shelved and one that
  spoils on a shelf slides off; §03 and §99 (newer) say spoiled boxes stay where they are and a shelf
  does not push them off; §04 says брак cannot be shelved at all. Read together: a spoiled box is
  refused by a shelf when *placed* (keep `IntactOnly`), but one that spoils *on* a shelf stays there.
  M6's slide-off goes.
- **C2. The next day and an unpacked pallet.** §99 says a new day cannot start until the pallet is
  cut and unpacked; §04 says an unpacked pallet stays and a second one arrives beside it, and §99
  itself marks the link between delivery and the day cycle as needing its own discussion. Placeholder:
  no gate — pallets pile up as today, because that is the visible pressure §04 wants. Blocks the day
  cycle; the designer decides.
- **C2 → answered by v2.2.** There is no gate on unpacking at all; the one gate the evening has is
  that the vehicle will not leave with the pallet still on its bed. Pallets that nobody unpacks pile up
  where they were rolled to, which is §01's fourth source of pressure and the whole reason the jack
  exists.
- **C15. Where a rolled-off pallet may stand.** §01/§04 v2.2 say "any physically free floor". The jack
  is a moving platform the pallet rides on, so a pallet's position is replicated as the jack's - and
  "free" is a physics answer (the pallet's footprint overlaps nothing), never a list of spots.
  `palletMaxCount` and `palletSpotSpacing` go.
- **C16. The film as rubbish.** §04 v2.2 makes the cut film a physical thing to carry to a bin or to
  leave on the floor, and hands hold one thing (§10). The film is therefore a carried item like a box
  but not a parcel - the first of those. Placeholder: it takes the parcel's placement path with no
  cells (it lies where it is put), and the bin is a surface that swallows it.
- **C17. Spoiled boxes on shelves.** §04 v2.2's «Обращение с испорченными коробками» lets a spoiled
  box be shelved and stacked on, and §06 is now blank; §03 already said a shelf gives no immunity.
  So `IntactOnly` comes off racks and the fridge and stays only on the vehicle bed, where it enforces
  «целое грузим, сломанное оставляем» - the one rule about brak that survived.
- **C18 → answered (17 Sep).** The client does not accept a wrong box - as built. There is no
  strange-client mechanic to make: a mismatched code simply never hands over.
- **C19 → answered (17 Sep).** Returns and shipments are in the demo. Bringers stay; a client's own
  shipment (§05's third request) comes with progression, as its own stage.
- **C20 → answered (17 Sep).** One vehicle, one bed, one order: the pallet comes off first, then
  outbound goes on. The bed refuses cargo while the pallet is still on it.
- **C21. §06 is blank because it is being rewritten**, not because its rules are gone. «Полка не
  защищает от луж» is already §03's, and stays; «испорченное на полку не ставится» is contradicted by
  the newer §04 and goes.
- **C22. Day one's pallet.** §04 asks whether the first day starts with a pallet already delivered.
  It does: there was no evening for a vehicle to bring it in, so it stands on the bay floor at
  `firstPalletOffset`. Every later pallet arrives on the bed.
- **C23. A pallet's pose on the wire.** Five numbers on the record - on the bed, who is wheeling it,
  x, z, yaw. While it is on the jack its position is not sent at all: the holder's avatar already
  moves, the jack follows the avatar, the pallet sits on the jack's forks. Only the set-down writes.
- **C24. What is bought and what comes with the walls.** §09 says the point opens "с нуля" and §07's
  purchase tree is unwritten. Placeholder: the depot starts with `startingRacks` racks (2), one cabin,
  the scanner, the bench, the base desk, the counter and every tool; the fridge, the scales, more racks
  and the second cabin are bought. The scanner is never bought because it gates nothing. The pallet
  jack, the knife and the mop are not for sale either — the evening cannot happen without them.
- **C25. Prices and thresholds.** §07 has chosen no numbers. The ledger's lines live in
  `BalanceConfig.shop` — id, title, kind, price, progress needed, how many may be owned — and the
  numbers there are placeholders to be argued over with the svodka in hand. Progress gates a line
  rather than unlocking it as a reward, because §07's "заметное открытие" is not designed yet.
- **C26. Kits are stock, not a daily ration.** §03 says kits are bought at night and spent one at a
  time; nothing says they reset. So they do not: `startingKits` on day one, then only what is bought,
  capped by the length of the bench shelf (`kitShelfCapacity`).
- **C29. How the client gives the code.** §05 leaves it open: "голосом, текстовой репликой или через
  интерфейс". Placeholder: a text line - a speech bubble over the client who has reached the window,
  carrying the zone chip and the code, readable within `customerSpeechDistance` (9 m) of the camera
  and not blocked by walls. No voice. The code itself stays (C8). The bubble is part of the hud, not
  text in the world, because the game has no world-space text and its interface is UI Toolkit.
- **C30. Replies.** §05: "Формат, объём и тон реплик и претензий — не проработано". Placeholder: one
  short line per moment, picked by the host at random among the authored lines (cosmetic, so the
  no-penalising-randomness law is untouched), shown in the C29 bubble for as long as that stretch of
  the visit lasts. Seven moments, two or three placeholder lines each, all to be rewritten by the
  designer in `Content/Config/CustomerLinesConfig.asset`. No скандалящие клиенты, no memory, no
  archetypes. A refused client used to disappear at the counter; they now walk out like a client
  leaving a cabin, so the refusal has a face - the day still ends only once they are gone.
- **C31. The pre-handover state check.** §05 lists "инструмент проверки состояния посылки перед
  выдачей: журнал, сканер или индикатор" as not worked out, and §99 asks whether one is needed at all.
  Meanwhile §02.1 puts the external state - intact, damp, crushed, opened - among what is seen
  *without* instruments, and §03 has the player notice damage "по модели, пятнам, каплям, смятым
  граням". Already true in code: `ParcelView` deforms and stains damp and crushed boxes, and the HUD
  card names the condition. A scanner reading of the same thing would be an instrument for something
  the design says needs none, so nothing is built until §99 is answered. If the answer is yes, the
  cheapest form is two more symbols on the scanner screen (`Scanner`, `StationKit`).
- **C32. A client's own shipment.** §05: "принять личную посылку клиента, оформить и положить в
  исходящее — открывается по прогрессии"; §04: it goes "по адресу", not to the aggregator. What
  «оформить» means is not written, so no step is added: the sender puts the box on the counter, the
  crew take it in, it rides the evening vehicle like any outbound box (separate address logistics are
  post-demo in §99). Unlocked at `shipmentsUnlockProgress` (15), `shippersPerDay` (1) per day with
  `shipperParcelsMax` (1) box each - all placeholders. Unlike returns, the box can carry hidden
  properties under the same content gates, so the scanner and scales have a reason to be used on
  intake. Refusing a sender is sending them away, like a client with returns: no reputation.
- **C33. Morning news.** §09 is a stub: "текст и один системный флаг", examples only; format, tone,
  catalogue and frequency are "не проработано". Placeholder: one event every day, a weighted draw over
  `DefinitionRegistry.worldEvents` made on the host when the next pallet is packed (so an effect on the
  day's size lands in the cargo) and shown the next morning. One effect exists, `FewerClients`, a
  multiplier on the manifest - a smaller day, never a harder one, so a random draw never costs the crew
  anything they could have avoided. Lasts one day ("на несколько дней" in §09 needs a duration field
  once it matters). Day one draws only events marked `allowedOnDayOne`. «Более придирчивые клиенты»
  and sabotage are not built: the first has no mechanic to change, the second is §09's open question.
- **C28. How furniture moves.** §01 says only *when* (at night) and §00 says *what it is like*
  (Supermarket Together). Placeholder: no carrying - the piece stays put with its boxes until the
  set-down is accepted, and a ghost shows where it would go. Snapped to the storage cell, turned in
  90° steps, placed within `furnitureReach` of the player, refused where anything but people and
  tools stands. Grabbed by its uprights, walls or sign - a shelf answers as a shelf. A purchase lands
  on its default spot regardless of what stands there, and is moved from there.
- **C27. Expanding the premises.** §09 v2.2 says progress grows the room. The hall is one config
  rectangle; growing it is a rebuild of the greybox, not a record. Nothing built until the GDD says
  what a larger point looks like.
- **C3. Money for outbound.** §07's table leaves the money cell blank for «исходящее отгружено» while
  progress is earned «за каждую выданную и отправленную». Today shipping pays `shippingPay`.
  Placeholder: unchanged until the cell is filled in.
- **C4. Heavy before the scales → built (M9.1).** The gate is real now: no heavy cargo until the scales
  are bought, no cold until the fridge is, and no box addressed to a zone whose rack is not there. The
  scanner still stands from day one — every box has a label to read, so it gates nothing (C24).
- **C4a. Reading the weight of a whole tower.** §03 crushes "все коробки в площади опоры", but a box
  in this game rests on exactly one surface - a shelf, or one other box's top face, which it must fit
  inside. So a contact layer is always one box, and the rule collapses to "the box underneath". If
  boxes are ever allowed to span two supports, this becomes a real breadth-first walk.
- **C4b. Heavy before the scales (original).** §03's content gate says special cargo does not arrive before its
  station, and the scales are a station. M8 has no shop, so the scales stand in the depot from the
  start and the gate becomes real in M9 with everything else that is bought.
- **C5. A puddle on a shelf.** §03 has puddles appearing on shelves and tables. Placeholder: the same
  puddle object, parented to the surface, covering the cells within its 1 m; mopped the same way.
- **C6. Stamp editor numbers.** Resolution, line width and the starting slot count are prototype
  decisions in §02.1. Decided: 32×32, one ink colour, four slots (`stampSlots`), one pencil width.
- **C6a. Marks per box.** §02.1 does not cap them. Twelve (`stampPrintsPerParcel`), and past that the
  box refuses more - the cardboard is covered by then and another mark would mean nothing. Refusing
  rather than dropping the oldest, because the oldest is the one somebody meant.
- **C7. Sprint.** §10's input scheme has no sprint. It stays as an accessibility extra and is not on
  the GDD's list; if the designer objects it is one setting to remove.
- **C8. The code.** §02 now doubts the code is needed at all. Codes and zones stay until decided.
- **C9. Scanner result.** §02.1 asks when the screen clears. Placeholder: when the box is lifted off.
- **C10. Cancelling a throw.** §10.1 asks how. Decided: ЛКМ while charging cancels the wind-up and
  sets the box down. Not Esc - the pause menu owns that key, and two owners of Escape is how one press
  does two things.
- **C11. Day opens by button** — B1 stands; §01 v2.1 still says both things.
- **C12. When the commission is paid.** §05's flow pays on «забрал», which is after the fitting, not
  at the counter. So the money now arrives when the cabin door opens. A client who changes their mind
  pays nothing and the box ships that evening — which means a day's takings are no longer knowable
  from the counter alone, and that is the design.
- **C13. How long a fitting takes.** §05 says "некоторое количество его собственных действий" and
  gives no number. `fittingSeconds` (6) — a fixed beat like a vehicle arriving, which the plan already
  treats as pacing rather than a timer: nothing can be lost while it runs and nobody is waiting on it.
- **C14. A full cabin rank.** §05 does not say what happens when every cabin is busy. The box stays on
  the counter and the queue stays put, which is the shortage the second cabin is sold against.

## 7. Editor-side steps for the user

M5 needs no editor work: content assets are deleted, not added, and the registry asset is edited in
place. If the console complains about the UI catalog after pulling, run **BOXCO > Rebuild UI
Catalog** once.

## 8. GDD v2.1 (September 2026) — what changed against the code

The designer reissued every chapter and added three: §02.1 (properties and marking), §03 (consequences)
and §10.1 (handling). Rules the game currently gets wrong or lacks, chapter by chapter:

- **§02.** Storage is `обычное | холод` only — `сухо` is post-demo (enum value retired). `heavy` is in
  scope: size and weight are unrelated, and weight cannot be seen. L slows the player and does not fit
  the top shelf. Stacks are carried whole (done) and a thrown stack scatters its top boxes.
- **§02.1.** Nothing about a bare box reveals its properties: no storage stripe, no fragile icon.
  Cold and fragile are read on the **X-ray scanner's own screen**, heavy on **mechanical scales**
  (white/red dial, click vs bell). Marking is one **shared stamp** with a drum of player-drawn prints,
  ПКМ-scroll to pick a slot, ЛКМ to print on the aimed face; a **stamp editor** on the base desk
  (film strip of slots, pencil, ПКМ eraser, «Готово» tab); a **solvent rag** erases a print and leaves
  a smudge. Stickers are gone. The game never checks what a print means.
- **§03.** Two classes of consequence, instant and nightly. Heavy crushes the contact layer under it
  at night, one more layer the second night, two layers max, reset when moved. Cold outside the
  fridge goes damp at night and the layer under it the same night; damp travels one contact layer
  down per night without limit; when it reaches a surface a **1 m puddle** appears that night and
  soaks everything it touches at once; equipment in a puddle takes a consequence (candidates only).
  Spoiled boxes stay put. M6's "puddle soaks the next night" and "slide off the shelf" are both
  overruled.
- **§04 / §99.** The film is cut by one interaction and vanishes; unpacking is in any order; a lifted
  box cannot go back on the pallet. The layer-by-layer rule (`PalletLayer.IsCovered`) goes.
- **§05.** Unchanged in substance: the fitting room, странные клиенты and replies are still M7; the
  pre-handover check tool is now marked as blocking the returns system.
- **§07.** Table gains «Брак выброшен в утилизатор → small sum» (done) and leaves outbound money blank
  (C3). Kits are always purchasable at a fixed price (M9).
- **§10 / §10.1.** Player metrics: height 1.7, camera 1.55, walk 2.5, walk-with-L 2.0, reach 1.8 —
  the current 4.0 / 6.5 / 1.65 / 3.0 are placeholders from M1. The carried item shows bottom-right
  with a hand; the crosshair dot reacts to a target. Five exclusive hand states. **Q is hold-to-charge
  with a power bar drawn on the box; release throws; ЛКМ places** — today Q tap drops at the feet and
  Q hold throws at a fixed speed. ЛКМ on the floor places the box there. A thrown stack's top boxes
  detach with a smaller random-scattered impulse; mass sets range.
- **§01 / §99.** Unchanged frame. Open questions that block: the level metric and start layout (§06),
  the delivery-to-day-cycle link (C2), the check-before-handover tool (§05).

## 9. GDD v2.2 (17 September 2026) — what changed against the code

Seven chapters reissued: §00, §01, §04, §05, §06, §09, §99. Against the game as built:

- **§01 / §04 — the evening.** The vehicle now brings the pallet *on its bed*, and the crew take it
  off with a **pallet jack** the depot has from day one: roll under it, pull it out, find floor for it,
  clear the bed. There are no pallet spots; if the aisles are full the crew clear them first, "a
  physical consequence of mess, not a rule". The vehicle leaves only once the bed is empty, and the
  evening ends then. Opening and unpacking before the next day is optional. Today the pallet appears
  on a fixed spot in the bay by itself and the vehicle leaves on the button - all of that changes.
- **§04 — the knife and the film.** Cutting the film needs a **knife** from the tool area (a
  `ToolKind`), one stroke top to bottom; the cut film is **rubbish** - carried to a bin or left on the
  floor as clutter. Today the cut is a free-handed click and the film vanishes.
- **§04 — spoiled boxes are full boxes.** They can be shelved, stacked, stacked on, carried and
  thrown, keep their properties, and keep acting at night. §06, which said the opposite, is now
  empty. `IntactOnly` on racks and the fridge is wrong; on the bed it is still right.
- **§05 — the strange-client fork is open.** The document check, the reputation for a correct
  refusal and the table of mismatches are gone, replaced by "not decided". M7's second half stops
  here. The fitting room text is unchanged and M7.1 stands.
- **§05 / §04 — returns unconfirmed.** Whether returns and shipments exist in the early days is now
  an open question rather than a rule.
- **§09.** BoxCo starts as a small point the player opens from nothing and grows the premises with
  progress; the diversion question is sharpened into "may a random breakage be the one exception to
  the attentive-player principle?" Nothing to build yet.
- **§99.** Now only cross-cutting questions. New ones that touch code: the order of unloading a
  pallet and loading outbound into one vehicle; whether a wrong handover is physically possible;
  what the base desk does from the start.
- **§00.** Shorter; a one-line core loop; the glossary and anti-goals are no longer in this chapter.

## 10. GDD v2.3 (24 September 2026) — what changed against the code

Eight chapters landed at once, and between them they re-cut the two things everything else is measured
against: **how big a parcel is** and **how the player puts one down**. Nothing in this section is a
detail; the milestone table's M11 block is the work it creates. New chapters: **§02.2 Визуал посылок**
and **§06 Пространственная метрика**; §06 replaces the blank «Хранение и пространство», §10 is now
«Взаимодействие с миром» and §10.1 «Рохля и паллет» — both marked ГОТОВО ДЛЯ ПРОТОТИПА.

- **§06 is the new home of every world number** (and the rule that a number lives in exactly one
  chapter). Player **1.8 m**, camera **1.70 m** — we run 1.7 / 1.55. Walk 2.5, walk-with-L 2.0 and
  reach 1.8 are unchanged. New hard rule: **nothing may be placed on a surface whose top is higher
  than 1.70 m**, measured to the surface, not the top of the box. The grid step is **10 cm**; we use
  25 cm (`cellSize`). Rotations are 0/90/180/270 and overhang is zero, which is what we already do.
- **§02: the parcel is a shape, not a size class.** Six authored forms — 20×20×20, 30×20×20,
  40×30×30, 60×30×20, 80×60×40, 60×40×70 — and «маленькая/средняя/большая» is explicitly *only* an
  internal word: not shown, not printed, not scanned, and **never a permission**. Our `ParcelSize`
  enum with its cube edge of `size + 1` cells is exactly the thing the chapter forbids, and it is
  wired into the factory, the view, the racks, the stations, the pallet packer and the commission
  table. Non-cubes also make orientation matter for the first time.
- **§02: the states are independent.** «Мокрая», «мятая» and «вскрытая» are three flags that can
  combine; «целая» is the absence of all of them. We keep one `ParcelCondition` enum, so a box cannot
  currently be both wet and crushed.
- **§02 / §03: restoration is pulled back to a draft** — «НЕ БРАТЬ В РАЗРАБОТКУ», the workplace,
  the controls and the process are «будут разработаны отдельно». We have the packing bench, the kits
  and a shop line that sells them (M6, M9.1). Kept running as a placeholder rather than removed (C34).
- **§10: the floor is not a placement surface.** ЛКМ only puts things on shelves, tables, the top of
  a box, an open pallet and station beds; to leave something on the floor the player taps Q, which
  releases it to physics. We place on the floor through `PlacePoint` today.
- **§10: the ghost is the only refusal.** It stays milky white and says nothing beforehand; on a
  refused ЛКМ it goes red for 0.5 s, shakes about 2 cm twice, and a dull sound plays — **no text**.
  Our refusals are prompt strings, which is the opposite choice.
- **§10: Q is two verbs.** Under 0.25 s it releases the item; held, it winds up a throw. We have the
  throw; the short tap currently places at the feet rather than dropping to physics.
- **§10: the camera is a head.** ±80° of yaw around the body and +60/−70 of pitch, the body turning
  only with WASD, the head carrying the look, and nods and head-shakes readable by other players.
  We turn the body with the mouse and have no head aiming at all.
- **§10: inspect is ПКМ-hold for every item**, with the mouse turning the box (kept on exit), rolling
  the stamp's drum, or turning a tool. We have the drum and a box spin; the contract is now general.
- **§10.1: the pallet is a surface again, and the jack is a commitment.** An unwrapped pallet takes
  boxes back (our base is placement-locked with «Обратно на паллет не ставят» — that rule is gone);
  the jack cannot be freed until the pallet is *empty*, and the next pallet cannot be taken off the
  vehicle while it is busy; an empty pallet survives, can be reused, and can be wheeled to a skip
  outside and thrown away. Also: «После полного извлечения паллета машина уезжает» — the vehicle
  leaves on its own, not on our red button (C35).
- **§02.1: one box per station.** The scanner and the scales each hold exactly one box, auto-centred,
  with nothing stacked on it. Ours are ordinary 3×3 surfaces that would take a tower.
- **§02.2 is new and is the whole look of a parcel**: three warm cardboard tints unrelated to
  anything, one tape strip over the top seam, wet as a much darker cold grey-brown with streaks over
  20–30% of the surface, crushed as a purpose-made deformed model per form, opened flaps with crumpled
  paper inside, black stamp ink that smears when wet and leaves a dirty smudge when wiped.
- **§03 sharpens the cascade.** Any wet box is a source whatever made it wet; each night only boxes
  that were *already* wet before the pass wet the box under them, so exactly one new layer per night;
  moving the original cold box does not stop the old stack, it starts a second cascade where it lands;
  moving a heavy box onto fresh boxes restarts its two-layer count.
- **§04 is explicitly not ready for development** and now hands the jack and pallet rules to §10.1.
  Its open questions still include whether day one starts with a pallet already delivered (our C22).

### New ambiguities

- **C34. Restoration exists in code but is a draft again.** §02/§03 say the mechanic is not designed.
  The bench, the kits and the ledger line stay as they are - removing a working loop to match a
  document that says "not yet" would cost the crew the only answer to a spoiled box - but nothing new
  is built on them until the chapter is written.
- **C35. Who sends the vehicle away.** §10.1 and §04 say it leaves once the pallet is fully out;
  §04's own open questions still ask how loading outbound shares that vehicle, and C20 settled the
  order as unload-then-load. The red button stays until the two are reconciled: an automatic
  departure would drive off with the evening's outbound still on the floor.
- **C36. What a 10 cm grid does to the depot.** §06 keeps the step but leaves shelf depth, aisle
  width and station sizes «не определены». Placeholder: keep today's rack and station footprints in
  metres and re-express them in the new cells, so the hall keeps its shape while the boxes change.
- **C37. Six shapes against three commissions.** §07 still pays by size class and §02 says the class
  is internal only. Placeholder: the commission table stays indexed by the internal label, since the
  chapter forbids showing it, not using it.

## 11. GDD v2.4 (15 October 2026) — what changed against v2.3

Eleven chapters re-sent; most are v2.3 with formatting changes. What is new:

- **§10.2 «Управление рохлей и камера»** (new, ready for prototype): the jack is driven in a mode of its own -
  enter with ЛКМ anywhere on it, a raised work camera (`+0.14 × H`, `0.20 × H` back, 10° down, look ±45° /
  +30°…−45°), W/S push and pull, A/D steer only with W/S around a caster pivot, no turning on the spot,
  collisions on jack + pallet + load, three mouse-wheel pumps to lift, wheel down to lower, a lever and two
  lit arrows on the handle as the only indicator, a hidden alignment assist under the pallet (10°, 10% of its
  width), and the remote pose of a player holding the handle with both hands.
- **§02.1 / §02.2 — the scanner prints the recipient's name.** Boxes carry a QR code on top and nothing else;
  the scanner is an airport-style tunnel with a belt that runs by itself, shows the properties and the
  recipient's name on its side screen for 5 s after the box leaves, and prints the name on the box's side that
  faces the screen. The scales take one box. This is the first identity a box has — and the reason codes and
  zones are proposed to go (Q1 in the task pack).
- **«Сцена прототипа»** (new): the approved starting location — street, client zone with counter, cash
  register, queue of two plus waiting chairs, cooler and bin; warehouse with garage gates wider than the
  truck, one shelf, repair table, jack, scanner by the door, scales on a pallet, a wall tool panel; staff room
  with the player's desk (laptop + stamp tablet), sofa, coffee corner, news board and the mop in a bucket; a
  large outdoor skip and a mobile rubbish bin on a pallet holding five units. Scheme in `Docs/GDD/img/`.
- **§99** records the jack upgrade idea (3 / 2 / 1 pumps) and says only the manual jack is in the prototype.

**Answers, 15 October 2026** (the user, for the designer): **Q1** — yes, the client says their name, the
scanner prints it, codes and zones go. **Q2** — a pallet with boxes on it cannot be set down; the jack stays
busy until it is empty. **Q3** — the truck leaves by itself once its pallet is out if no outbound is waiting,
otherwise the red button stays (supersedes C35's "button only"). **Q4** — the mail car is removed; the crew
start in the staff room.

Everything this section and §10 describe is now in the task pack; decisions made by the executors will be
merged here as C40 and up, in the ranges `Docs/TASKS/README.md` assigns.

## 12. Task pack progress and executor decisions

| Task | State | Merged |
|---|---|---|
| T01 — six parcel shapes, 10 cm grid | ✅ merged, not yet played | 52b8b13 |
| T06 — camera as a head, metric 1.8 / 1.70 | ✅ merged, not yet played | c3b415b, a5625f2 |
| T02 — box states as independent flags | ✅ merged, not yet played | 92a9a66, d97e5ad |
| T13 — the prototype scene, the mail car removed | ✅ merged, not yet played | cf9cbd3 |
| T03 — night rules v2.4 | ✅ merged, not yet played | 8122b9f |
| T04 — the recipient's name instead of codes and zones | ✅ merged, not yet played | cdd6b54 |
| T05 — placement v2 | ✅ merged, not yet played | 4e51dd7 |
| T12 — the parcel's look | ✅ merged, not yet played | 8c12f7c |
| T07 — held items and inspect | ✅ merged, not yet played | 01a61d2 |
| T14 — queue of two and the waiting chairs | ✅ merged, not yet played | 3fb0fa3 |
| T08 — pallet v2, the skip, the vehicle leaving by itself | ✅ merged, not yet played; fixed in review | 160dc39 + review fix |
| T11 — scanner conveyor, one box per station | ✅ merged, not yet played | f61d567 |
| T09 — driving the jack | ✅ merged, not yet played | 68814ab |
| T10 — scales and rubbish bin on pallets | ✅ accepted, merging | 13e0697 |
| T15 — stamp polish | ✅ merged | d0e7c46 |
| F1 — surfaces the aim could not find, the scales' dial | ✅ merged | e272a47 |
| F2 — camera at the head's limit, the hand, the held box | ✅ merged | 1a77c3d, c83276b |
| F3 — outdoor ground, gate, prints, jack, customers, F2 debug view | ✅ merged | c543607…0d9eb68 |
| F4 — the stamp as a triggerless pistol, a visible smudge | ✅ merged | 25b7858 |
| F5 — the stamp's drum in a housing with one window, aimed at the eye | superseded by F6 | b197063 |
| F6 — the stamp's card: the selected drawing and "N/M" on its back | ✅ done by the orchestrator on master | 9c09e82 |
| F7 — names and prints on boxes no longer mirrored | ✅ done by the orchestrator on master | — |

### T01 (C40–C44)

- **C40. Re-expressing the depot in 10 cm cells.** Every authored cell count ×2.5, halves rounded up so
  nothing shrinks: truck bed 30×25 / headroom 25; counter depth 10 / headroom 13; fridge 20×8; bench 15×10 /
  headroom 15; scanner and scales 8 / headroom 10; shelf 20×8 / headroom 8; pallet 15 wide / 23 high;
  free-standing stack 15; fitting-cabin shelf 8×8 / headroom 10 (still a constant in `FittingRoom.cs`). The
  top shelf's headroom rises from 2 to 7 cells so the 70 cm box fits wherever a box can go — the rack's
  geometry already had the space. Shelves are now 0.8 m deep instead of 0.75 m.
- **C41. Shape weights.** The old class weights 4/4/2 split evenly inside each class: cube, small, standard
  and long 2 each; wide and tall 1 each.
- **C42. The pallet is dealt, not rolled.** Each shape gets the whole part of its share of the day's
  manifest; only the leftover fractions are drawn at random (ten boxes are exactly 2/2/2/2/1/1). Bringers
  and senders still roll one shape at a time. No penalty depends on any of it.
- **C43. A box's top grid lives in the box's own frame**, so whatever stands on it turns with it and a tower
  keeps its layout however it is put down (§10 «взаимное положение сохраняется»). Replaces the old top that
  turned back against the box, which only worked for cubes.
- **C44. Packing the pallet.** Largest footprint first, then tallest, then by shape. Each tower top takes one
  box, centred, square first then turned; otherwise the first free spot on the base. Modelled offline:
  manifests of 6–60 boxes fit in at most 8 towers. Towers reach up to 2.3 m; the 1.70 m rule is T05's.

Side effects worth knowing: night furniture moves now snap to 10 cm; the scanner hood clips the 70 cm box
visually until T11 rebuilds the scanner; `PlayerInteractor.UpdateGhost` now asks the surface for the origin
cell with the turn the box would land at.

### T02 (C50–C52)

- **C50. Opened together with damage.** The view keeps the opened flaps, the wet tint and the crushed shape
  at once; §02.2 gives no separate look for the combination.
- **C51. One buyout per box.** A box that is already spoiled is not charged again when it gains a second
  damage flag.
- **C52. Damaging an opened box costs the buyout.** Opening is not damage, but an opened box still belongs
  to the aggregator, and wetting or crushing it is ours.
- Found in review: the truck bed's "intact only" refused **opened** boxes, so a box a client declined after
  the fitting room could never leave on the vehicle (a bug since M7.1). The bed now refuses spoiled cargo
  only — `StorageSurface.NotSpoiledOnly`, «Испорченное не грузят».

### T03 (C60–C63)

Audit of the night against §03: rules 1 and 4 already held; 2, 3 and 5 were wrong (only the original cold box
spread, walking past wet boxes to the first dry one, so moving it froze the old stack); 6, 7 and 8 held in
part. Now a snapshot of the boxes wet at the start of the night is the set of sources, each wets the box
directly under it, and the heavy press counts layers by position.

- **C60. Blame in a cascade.** With every wet box a source, the host keeps who started each wet box
  (`_wetBlame`, host-only, rebuilt nightly) and passes it down, so the svodka names whoever left the cold box.
- **C61. The crush count** belongs to the heavy box and the id of the box it rests on: put back on the same
  box it keeps counting, on a different box it starts again, on a surface it stops.
- **C62. A wet box on a surface leaves a puddle every night** no puddle covers it — even after mopping — as
  §03 reads («уже мокрая коробка находится на поверхности без коробок под ней»). Watch in play whether it
  feels like punishment; if so it is a designer question.
- **C63. A puddle wets any box not yet wet**, crushed ones included (§03 says «целые»; after T02 the states
  are independent).
- Debt: `Parcel.IsDampSource` and `Parcel.CrushDepth` are now unused — removed in T05.

### T04 (C70–C72)

- **C70. Q1 applied.** The client says the recipient's name; a box shows it only after the scanner prints it
  (until then the card reads «Имя неизвестно — через сканер»); codes, zones, zone signs and colour chips are
  gone, and racks are capped only by `maxOwned`.
- **C71. Names are data:** 160 in `CustomerLinesConfig.recipientNames` against at most 150 live parcels; the
  factory picks a free one and refuses to spawn if none is left. The default list groups first names with
  initials («Ольга К.», «Ольга М.»…), which makes boxes harder to tell apart than codes were — the
  designer's list to rewrite.
- **C72. The scanner** (until T11) prints on the host when its sweep completes and records the face toward its
  screen (`Parcel.NameFace`) for T12 to draw.

### T05 (C80–C86)

- **C80. Tap and hold.** Under `dropTapSeconds` (0.25) nothing is drawn; the wind-up starts only once the tap
  threshold has passed, and `throwChargeSeconds` counts from there. ЛКМ during a wind-up only cancels it.
- **C81. Rubbish and tools on Q.** A film heap drops 0.7 m in front of the player on the press of Q; holding is
  ignored for it. Tools ignore Q and go home with ЛКМ.
- **C82. What is a placement surface.** One that is switched off, locked (pallet base, fitting-cabin shelf, the
  truck bed while a pallet is on it), the top of a held or tipped box, or the top of any box standing on a
  pallet (`StorageSurface.OffersPlacement`, via `Parcel.PalletLayer`) offers nothing: no ghost, ЛКМ does
  nothing, so no refusal feedback either. T08 must open box tops on an unwrapped pallet.
- **C83. Geometry in the way.** Any solid collider in the stack's volume refuses, except the surface's own
  board, the carrier's body and puddles; the volume is inset 5 cm sideways and 2 cm vertically so rack
  uprights (~4 cm into the edge cells) do not refuse the edge cells. The likeliest source of surprises in play.
- **C84. Rotation.** `ParcelOrientation.Rank` orders the four quarter turns nearest-first from the box side
  facing the player (ties to the lower index); `StorageSurface.FindPlacement` takes the first that fits, or
  shows the nearest and refuses on click. The host checks the very turn the client sent.
- **C85. Height.** `maxSupportHeight` (1.70) against the surface's world height, floor at y = 0.
- **C86. No refusal text.** `CanPlace` returns a bool; host refusals go through `TargetPlacementRefused`
  (snap back + red shake + `placeRefused` sound). Pickup refusals keep their notices. The floor placement
  path (`ServerRequestPlaceAt`, `RequestPlaceAt`, `PlacePoint`) is deleted.

### T12 (C150–C152)

- **C150. The printed name** is drawn in capitals with a procedural raster alphabet (`ParcelPrintKit`), so no
  font is looked up at runtime.
- **C151. The QR** is a pattern seeded from the parcel's network id — an explanation of scanning, never read.
- **C152. Streaks and crushed shapes** are deterministic per parcel, so every machine shows the same box.
- Debt: QR materials are cached per network id, which grows for the whole session (a few KB per box that ever
  existed). Key them by `id % N` once it matters.

### T07 (C100–C107)

- **C100. Poses are data:** `DepotGreyboxConfig.heldPoses`, one row per kind (box, stamp, rag, knife, mop,
  film) — screen position, depth, largest-side cap, carry tilt, close-look size and tilt; transition 0.2 s;
  remote arm and head poses alongside. All angles are first guesses to tune in play.
- **C101. Size is distance, not scale:** an item is pushed back until its largest side is the wanted share of
  the screen, so nothing is left scaled in the world after release.
- **C102. The overlay view.** Layer 30 (by number, TagManager untouched), drawn by an overlay camera built in
  code as a child of the player's camera and added to its URP stack (depth cleared); the base camera culls
  the layer and the interaction ray masks it out. Risk: the project renderer is Deferred — overlay cameras
  render Forward in a stack, which should work; if the held item is invisible, look here first. Held items
  get no post-processing or SSAO.
- **C103. HeldTurn** (the player's turn of the item) is separate from the pose; `RankOrientations` reads it,
  so the turn left in the close look is the turn a box lands at.
- **C104. Mouse turn:** the face toward the camera follows the mouse.
- **C105. Replication:** `_inspecting` (bool) and `_heldTurn` (smallest-three quaternion in 32 bits), owner-sent
  at most every `headAimSendInterval`; observers smooth over 0.2 s.
- **C106. A released box leaves the hand upright** — its tilt dropped, its turn about the vertical kept.
- **C107. The jack is not a held item:** no pose, no close look, no arm, but it still fills the hands through
  `ToolBelt` until T09 makes it a vehicle.
- Debt: `Parcel.SetHandRotation` is unused. A box released next to a wall can appear inside it.

### T14 (C170–C171)

- **C170. Waiting chairs:** a visitor beyond the two-person queue takes the first free chair; when a queue place
  frees, whoever has waited longest stands up. Only a chair index replicates.
- **C171.** Every visitor enters by the street door, including those heading for a chair.

### T08 (C110–C117)

- **C110. The vehicle leaves by itself (Q3).** Decided once, at the moment the evening's pallet is fully out of
  the vehicle: if no outbound box is waiting anywhere but on the bed, it dispatches itself; otherwise the red
  button stays (its prompt counts the boxes not yet loaded). Supersedes C35's "button only".
- **C111. The garage door** also opens when a player is within 3.5 m of it and no vehicle is in its run, and
  shuts when nobody is near — the way out to the skip.
- **C112. The film can be cut wherever the pallet is** — floor, vehicle or jack — since a loaded pallet on the
  jack can never be set down (Q2) and must be opened where it is.
- **C113. Boxes come off a pallet riding the jack** like any other; only the film stops them. Host rules T09
  calls: `JackBusy`, `CanExtract()`, `CanLower(number)`, `OutboundWaiting`, `RequestDisposePallet`.
- **C114. The pallet's surface** is a thin plate a hair above the base board, so a ray resolves to the surface
  when it has something to offer (a box in hand, film cut) and falls through to the board — the jack's target —
  otherwise.
- **C115. Pallet surface ids:** 190 rotating slots (1200–1389), since pallets now persist.
- **C116** (refuse to hang the jack up while its pallet has boxes) — **withdrawn in review**: with the jack still a
  held tool it stranded a solo player (hands full, pallet cannot be lowered, boxes cannot be taken).
- **C117. Temporary until T09.** Letting go of the jack with a loaded pallet sets the pallet down where it is,
  boxes and all; ЛКМ with a loaded pallet on the forks does exactly that («Отпустить рохлю — паллет с
  коробками встанет здесь»). Let go of over the vehicle's bed, the pallet goes back onto the bed. T09 replaces
  this with §10.2's "the jack stays standing with the pallet raised".
- Review fix: "fully out of the vehicle" (`PalletInVehicle`) now also counts a pallet on the forks while it is
  still over the bed — before, the vehicle left the instant the pallet was lifted, with the jack still inside.
  Both the automatic departure and the red button use it.
- Pallets persist, so the floor fills up unless the crew throws empties in the skip — by design (§10.1), but
  it will show in play.

### T11 (C140–C142)

- **C140. Belt speed** 0.65 m/s (`BalanceConfig`).
- **C141. One box at a time:** a box holds the scanner's single surface until it is taken off the output, so the
  next one is refused with the usual ghost shake. `StorageSurface.SingleItemOnly` (data on the surface)
  centres the box and refuses towers on scanner and scales. Taking a box while the belt runs is refused
  («Сканер ещё работает»).
- **C142.** The belt runs along the north wall so the longer machine does not cut into it — check the fit in
  the scene. Host events live in `Scanner` (`Parcel.ServerStartScan/ServerFinishScan`, entry tick replicated);
  `GameSession` untouched.

### T09 (C120–C129)

The jack is a world object; its state is one `JackRecord` on the session (caster pose, frame heading, handle
angle, fork stage, lowering, driver, load). ЛКМ anywhere on it takes the handle; a kinematic bicycle model (steered
axle at the caster, fixed axle at the fork rollers) moves it on the driver's machine; the mouse wheel pumps and
lowers, decided by the host. Anything the jack lifts is a `JackLoad` with a `JackLoadKind`. C117 is gone: letting
go — or leaving the session — leaves the jack standing with its forks and load as they were (§10.2).

- **C120. Network.** The driver simulates motion and collisions and sends the pose at most once per tick; the host
  refuses a pose that moved more than `fastest speed × (jackPoseSlack × elapsed + 2 ticks)` or a handle past its
  stop; the driver snaps back once the gap passes 0.75 m; observers smooth over 0.1 s.
- **C121. Placeholders** for everything §10.2 leaves out: push 1.3 / pull 1.0 m/s, acceleration, handle stop 60°
  and swing rate, fork step 0.03 m, lowering 1.2 s, seating tolerances (3°, 5 cm, 6 cm), assist reach and gain,
  the jack's dimensions — all in `BalanceConfig`.
- **C122.** A pallet on the jack is recorded only in `JackRecord` (`LoadKind`, `Load`); `PalletRecord.Carrier` is gone.
- **C123. Ground** under the jack is a raycast at mid-wheelbase; the truck bed's board is not an obstacle, so the jack
  steps up onto the bed once half inside (an instant 0.25 m step, not a ramp).
- **C124.** Lowering inside the truck puts the pallet back on the bed, centred.
- **C125. The skip is used on foot:** let go of the jack beside it, aim at the skip; the host checks the player and the
  pallet are near; the forks then lower.
- **C126. Refused lowering** (boxes aboard): the down arrow flickers, `placeRefused` plays, and the T08 notice shows —
  this is not a placement, so no red ghost.
- **C127.** `PalletInVehicle` also counts the jack itself (loaded or not) over the bed.
- **C128. Taking the handle:** reach is `interactReach + 0.3` to the nearest jack collider; the driver-body collision
  check starts only once the body has stood clear, so a jack parked against a wall can still be driven out.
- **C129. Seating:** "properly under" is stricter than the assist; any side of a load can be taken; half-raised forks
  may back out of a pallet but not go in.

Expected in play, to tune or to put to the designer:
- **The handle and its arrows are probably off screen.** With §10.2's starting numbers the camera sits 0.36 m behind
  and ~0.95 m above the grip, so the grip is ~69° below the view while the frame's bottom edge at the 10° work pitch
  is ~40° down. The arrows are the forks' only indicator. §10.2 lists these coefficients as "проверить"; tune
  `jackCameraRaise`, `jackCameraBack` and the work pitch in play, and tell the designer what worked.
- **No first-person hands on the handle** — the project has no first-person arm model; §10.2 asks for both hands
  visible. Debt for a later task.
- The tallest stack on a raised pallet in the vehicle clips the roof by about 1 cm (the film; collision passes).
- Debt: `DepotGreyboxConfig.jackHandOffset` / `jackForkOffset` unused; a stale jack comment in `ParcelCarrier.cs`.

### T10 (C130–C133)

- **C130.** The rubbish bin's pose and fill live in their own `RubbishBinRecord` (one bin, not shop equipment); the
  scales stay an `EquipmentRecord`, riding the jack's seat while carried. Both are `JackLoad`s
  (`JackLoadKind.Scales`, `RubbishBin`), attached and set down in the same two host steps as pallets.
- **C131.** The bin is emptied by acting on the outdoor skip while it is raised on the jack beside it, the player on
  foot (the C125 pattern).
- **C132. The scales exist from the start and are no longer sold** (prototype scene §5.3 item 20); the night
  furniture mover refuses them — «Весы переставляют рохлей».
- **C133.** `binCapacity` = 5; the fill shows on the model in steps of that.

### T15 (C180–C183)

Found in review of M8.5: **stamp drawings were never saved.** The tablet opened only while nobody held the stamp,
and the host accepts a drawing only from whoever holds it. Now a desk holder takes the stamp (ЛКМ), the tablet works
only with it inserted, every changed slot is sent on «Готово» (unchanged ones are not), the strip shows current
drawings, the pencil really turns over onto its rubber, and the «Готово» tab no longer creeps 3 cm per use.

- **C180. One home, one stand.** The stamp's home is the pegboard; the desk holder is a stand its holder puts it in
  to draw. "Inserted" is local to the drawing player's machine (a copy shows in the holder, the real stamp is hidden
  in the hand); to the host and everyone else the stamp is still in that player's hands, so it stays the one shared
  stamp and the host accepts the drawings. Visible after taking it out, hanging it up, inspecting, or walking more
  than `2 × interactReach` from the desk. Debt: others see it in the drawer's hand, and the drawer's hands count as
  full while it stands in the holder.
- **C181.** The «Готово» tab slides 3 cm toward the player on hover.
- **C182.** The editor draws in the print's black (`StampSlots.Ink`); `stampInkColor` stays for the stamp's model.
- **C183.** Both mouse buttons together erase.

### First playtest, 23 October 2026 — fixes F1–F3

Found in play (briefs `Docs/TASKS/F1-…`, `F2-…`, `F3-…`): no collision outdoors; surfaces the aim could not find;
a released stack starting below the floor; the jack blocked by the cut film; prints facing inward; the camera
stopping dead at its limit; and smaller items. Two compile errors from T06+T07 meeting were fixed first
(2790486).

**F1 (C190–C193)**
- **C190. How the aim finds a surface:** through a collider under the surface's anchor, or through a solid marked
  with `SurfaceProxy` (never a root that boxes stand under). The proxy answers first, but only when the surface has
  something to offer; otherwise the object's own prompt answers (the pallet's jack hint, the scales'). New stations
  that break the rule get a `[BOXCO]` warning at start in the editor and dev builds. This was the cause of the bench,
  the scanner, the scales and the pallet base taking no box — hidden until T05 removed placing on the floor.
- **C191.** The bench's top board moved under its anchor, as racks and the counter have it.
- **C192. The scales' dial** stands on a post beside the pan (−X), centre at 1.25 m, tilted 20° up toward the person
  weighing, clear of the widest box. The post makes the scales' measured footprint ~13 cm wider.
- **C193. The top-shelf case is §06's rule, not a bug.** The top shelf's surface is at 1.47 m; any box 30 cm or taller
  there has its top above 1.70 m and takes nothing. Proposed ways to make it legible without refusal text: a load
  line painted on rack uprights at 1.70 m, and/or box tops above 1.70 m drawn slightly darker — **user to choose**.

**F2 (C200–C204)**
- **C200. At the head's yaw limit the body turns with it** (the user's decision): the view never stops turning on the
  spot; the head still leads by up to the limit. A deviation from §10's literal «корпус не следует за направлением
  головы» — **for the designer**. The jack's driving camera keeps its hard limits.
- **C201.** The local arm is hidden under a box (the fit-to-screen distance put it inside the box); tools keep it;
  other players still see the avatar's arm.
- **C202. A released or thrown stack starts clear:** the host places the whole stack at `releaseHeight` (1.2 m)
  `releaseReach` (0.7 m) in front of the player, pulls it toward the player in 5 cm steps until nothing overlaps, and
  keeps its bottom above the floor; the client sends only its facing. Risk: pressed against a wall the stack can end
  inside the player's capsule and be pushed out by physics.
- **C203.** The box's carry angles equal its close-look angles (0): ПКМ only brings it closer.
- **C204.** The stamp's close look turns it to (−140, 0, 0) and the drum sits slightly forward, so the drawings show.
  The drawings may read rotated 90° — tune `inspectAngles.z` if so.

**F3 (C210–C213)**
- **C210. The garage door:** opens within 3.5 m, closes only after every player has been beyond 5 m for 5 s without a
  break, and never sooner than 5 s after it finished opening (`BalanceConfig`). Presentation, not a phase timer.
- **C211.** The cut film heap no longer blocks the jack; walls and separate boxes still do — this was the playtest's
  "the jack will not move with an opened pallet".
- **C212. The F2 debug view** is available in every build; parcel data and the jack's last blocker. While it is on,
  a jack refusal is logged once per attempt.
- **C213.** After the film is cut, the load volume's height follows the remaining stacks; width and depth stay.
- Also: ground colliders outdoors (lawn, road, paths, kerbs, yard approach); prints and smudges face outward on all
  six faces; a client with returns or a shipment unloads only once at the counter, and a box that fails to spawn or
  park stays pending, so the client waits for all of them.

**F4 (C220–C221)** — second round, 25 October 2026. The drum was hidden inside the stamp's body in every pose, so
the stamp was redesigned by the user's decision: a pistol with no hammer and no trigger, the print pad at the muzzle,
the drum of drawings at the rear top where a hammer would be, axis across the gun, the selected drawing facing back
and up toward the holder's eye (`ToolKit.Stamp`, `StampDrumRestAngle`); held like a pistol; the close look turns the
rear toward the camera. The wiped-print smudge (alpha peaked at 0.12) is now clearly visible.
- **C220.** Drawings on the stamp and on its copy in the desk holder refresh when a slot is redrawn; prints already on
  boxes keep their revision.
- **C221.** The smudge's colour and strength live in `VisualTheme`, with a separate lighter colour on wet cardboard.

**F5 (C230–C232)** — third round, 25 October 2026, done directly on master. After F4 the selected drawing faced the
ceiling in the close look and the slot opposite it showed underneath.
- **C230. One window.** The drum sits in a closed housing with a single window on the rear (`ToolKit.BuildDrumHousing`);
  only the face in the window shows, and rolling carries drawings past it. The window looks back and 30° up in the
  stamp's frame (`ToolKit.StampWindowNormal` (0, 0.5, −0.866), drawing up `StampWindowUp` (0, 0.866, 0.5)); the drum's
  rest angle is −60° so slot 0 faces it (`StampDrumRestAngle`), which `ShowSlot` and the desk holder already use.
- **C231. The stamp is aimed, not angled.** `HeldItemView.FaceEye` turns the window's normal straight at the camera
  from wherever the item sits, drawing upright, for the carry pose and the close look alike; the Stamp row's
  `carryAngles`/`inspectAngles` no longer apply to the owner's view (other players still use them for the avatar).
  Checked numerically (70° FOV, 16:9): the window's normal points at the eye in both poses (0.0° off); in the carry pose
  the muzzle points forward-right and a little up, in the close look 30° up.
- **C232.** The mouse never turns the stamp in the close look (it rolls the drum), so the aim holds.

**F6 (C233–C236)** — fourth round, 25 October 2026, on master. Even through a window the selected drawing could not be
told apart; the user asked for no drum at all.
- **C233. No drum.** The stamp is the pistol body only (pad at the muzzle). On its back a light card shows the selected
  drawing and under it `slot/slots` («2/4»), so which drawing will print is read, not guessed. The card stands 1 cm
  behind the rear face (`ToolKit.StampRearZ`, `StampFaceGap`), the drawing 1.15 cm, so nothing of the body covers it;
  the card is light because the ink is dark. `Visual/StampFace` draws it; whoever owns the stamp says which slot.
- **C234. Which slot the card shows.** The session's selected slot on every machine; while its holder rolls in the
  close look, the slot being rolled to (`SharedTool.ShowSlot`, one frame at a time). The desk holder's copy shows the
  session's slot. Redrawn when a drawing changes (`StampSlots.DrawingVersion`).
- **C235. The held stamp is aimed** with F5's `HeldItemView.FaceEye`, now at the card's normal (straight back): the
  card faces the eye in the carry pose and the close look, and the muzzle points straight away from the eye.
- **C236. `MeshKit.Decal` is visible from its −Z side**, not +Z as its comment says (its winding is Unity's Quad's,
  and decals cull back faces). The card's quads are turned 180° so the visible side faces the viewer and the count is
  not mirrored. This is also why the old drum showed "a second drawing": the near plate was culled and the far
  plate's inner side showed through. `MeshKit.Decal`'s comment is wrong; its other users (the stamp editor's strip)
  were verified in play as they are, so the mesh itself is left alone. Digits and «/» added to `ParcelPrintKit`'s
  raster alphabet.

**F7 (C237)** — 25 October 2026, on master. Recipient names on boxes read backwards.
- **C237. Outward ink patches mirror U.** F3 made parcel ink visible from outside by flipping the winding of
  `MeshKit.FacePatch`'s copy but kept its UVs; seen from outside, `u` grows to the viewer's left (`across` =
  `Cross(up, normal)`), so the name and every user print were mirrored. `ParcelPrintKit.FacePatch` now mirrors `u` on
  the same copy. Positions on the face are unchanged; only the image inside each patch turns. QR, streaks and shading
  are unaffected to the eye.

### T13 (C160–C169)

- **C160. Scale.** The scheme's proportions at about the old hall's scale: warehouse 16×18 m, client zone
  12.5×12.5, staff room 16×10.5, yard 11×13, the road 11 m north of the warehouse. Every position is a config
  field (`FloorSpot` = position + yaw).
- **C161. The street door** sits above the queue column, not in the corner the scheme draws: customers still
  walk in on a straight line from the north.
- **C162. The truck** backs into the east gates along a lane past the yard (`TruckRig` only moves straight);
  the scheme's right-hand path is a footpath from the yard to the road.
- **C163. No mail car.** `ShiftPhase.TrainArriving` is gone; the lobby (`Waiting`) is the staff room; every
  arrival, late joiners included, spawns there; «Начать смену» goes straight to the morning.
- **C164. The utiliser** stays in the warehouse beside the repair table.
- **C165. The counter runs north–south** as drawn; clients stand west of it but still face south — side-on
  until T14 turns them. `DepotGreyboxBuilder.WaitingSeat(config, i)` gives each chair's pose.
- **C166. The gates are 5 m wide** against a 2.74 m truck (about a metre either side). The roll-up door still
  opens only with the truck.
- **C167. Zone floor strips are gone**; racks are equipment at `rackSpots`. Hazard paint remains at the gates,
  the utiliser and the yard edge.
- **C168. Invisible walls** ring the playable ground now that the scene is open to the street.
- **C169. Buttons.** Dispatch inside the warehouse by the gates; «Открыться» on the client side of the
  warehouse wall behind the counter; invite and start on the staff room's north wall.

Known leftovers: `Depot.unity` still carries the old ambience points (one now sits in the client zone); a
comment in `Sfx.cs` still mentions the train.

### T06 (C90–C91)

- **C90. Head and body.** Body turn 540°/s, mouse smoothing 0.035 s, remote head smoothing 0.10 s. While
  moving, the body turns toward the camera's horizontal heading (not toward the movement vector), the camera
  keeps its world direction, and head yaw returns to zero; standing still, the head turns within ±80° /
  +60° / −70° and stops at the limits. Turning toward the movement vector made strafing drag the camera into
  a circle — that was the brief's wording, fixed in review.
- **C91. Head aim on the wire.** Yaw and pitch packed as two signed bytes in one `ushort` SyncVar, sent by the
  owner at most every `headAimSendInterval` (0.05 s), with the final pose sent once the head stops; the host
  clamps to the limits.
