# F3 — The ground outside, the gate, prints, the jack, customers, a debug view

**First playtest, 23 October 2026.** Runs alongside F1 and F2 on its own branch. Reserved: C210–C219, script GUIDs
b0c00180–b0c0018f, asset GUIDs b0c10140–b0c1014f.

Read `Docs/TASKS/README.md` (executor rules, report template) and `Docs/TECH_PLAN.md` §12 (T08 C111, T09
C120–C129, T12 C150–C152, T13, T14) first.

## Playtest items

- **#3 — the player falls through the ground outside.** Found by the orchestrator: `DepotGreyboxBuilder` builds the
  lawn, road, kerbs and paths with `PartKit.Box`, which by design never adds a collider (`Scripts/Visual` is pure
  look). Give the outdoor ground real colliders — the lawn, the road, the paths, the yard if needed — the way the room
  floors get theirs (`BuildFloor`). Check every place a player can walk to inside the invisible boundary (C168).
- **#7 — the garage door closes too soon** (T08 C111 opens it for people within 3.5 m). New rule, decided by the user:
  separate **open** and **close** distances (close > open), and the door closes only after **every** player has been
  farther than the close distance for **5 s** without a break; it also never closes sooner than 5 s after it opened.
  Numbers in `BalanceConfig` (presentation, not a phase timer — the no-timers law is about phases). `TruckRig`.
- **#14 — stamp prints and wipe smudges face inward**: invisible from outside the box, as if the decal quad faced the
  box's centre. T12 reworked prints in `ParcelView`/`ParcelPrintKit` (M8.4 had verified `MeshKit.Decal` faces +Z).
  Find the flipped normal/rotation and fix prints and smudges on every face.
- **#12 — the jack will not move with a lifted pallet that has been opened or emptied**; a sealed loaded pallet moves;
  after a restart the bug was gone. The orchestrator suspects `JackDriver.Fits`/`Blocked`: the load's volume
  (`JackLoad.Size`, likely the sealed film's full height and width) overlapping something that is not ignored — the
  film heap dropped beside the pallet when it was cut (`Rubbish`), a loose parcel, the pallet's own surface plate.
  Reproduce it on paper from the code, find what blocks, fix it. Log the blocking collider's name once per refusal
  under a debug flag so the next case is diagnosable, and show it in the debug view below.
- **#16 — customers.** (a) A client with returns or a shipment puts boxes on the counter before reaching it — serve
  them only once they are standing at the counter (`Customer.HasArrived`/`AtStandPoint`; `GameSession.ServeBringer`).
  (b) The user believes such a client sometimes leaves before all their boxes were taken in; they must wait until every
  box they brought has been taken off the counter. Check `ServeBringer`'s `Dropped`/`Undropped` bookkeeping, a box that
  did not fit on the counter, and T14's queue/chairs flow.
- **#11 — a debug view on F2.** Toggles a panel at the bottom left, to the right of the parcel card, never overlapping
  it. For the parcel under the aim (or in the hands): shape and real size, internal size class, mass, cold/fragile/heavy,
  wet/crushed/opened, recipient (even if not printed), printed face, outbound, surface and cell, orientation, stack
  height, network id. Also the jack's last movement refusal (the blocking collider, from #12). Built so more sections can
  be added later. UI Toolkit (`UI/HudScreen.uxml`, `BoxCo.uss` — colours only in `:root`), C# in `UI/`. Add an `F2`
  row to the help screen. Development builds and the editor only, or always — your call, record it.

## Files you own

`Gameplay/TruckRig.cs`, `DepotGreyboxBuilder.cs` (outdoor ground only), `Gameplay/ParcelView.cs`,
`Visual/ParcelPrintKit.cs`, `Visual/StampSlots.cs` (if the fix is there), `Gameplay/JackDriver.cs`, `Jack.cs`
(only if the load's volume is wrong there), `Customer.cs`, `GameSession.cs` (customers only), `Rubbish.cs` (only if the
heap is the blocker), `UI/*` (new debug view, `InteractionHud`, `PauseMenu` help row), `UI/HudScreen.uxml`,
`UI/BoxCo.uss`, `Data/BalanceConfig.cs` + `.asset` (gate fields). F1 edits `PlayerInteractor`, `StorageSurface`,
`Pallet`, `PalletBuilder`, `IntakeStations`, the bench in `DepotGreyboxBuilder`; F2 edits `PlayerController`,
`ParcelCarrier`, `HeldItemView`, `HandKit`, `ToolKit`, `DepotGreyboxConfig` (`heldPoses`), `Parcel.cs` — do not touch
those.

## Tell the user to test

Walk out to the road and the yard. Stand at the gate, step back: it stays open until everyone has been far for 5 s. Stamp
a box and wipe a print: both visible from outside. Cut a pallet, lift it, drive it; empty it, lift it, drive it. A client
with three returns: nothing appears before they reach the counter, they leave only after all three are taken. F2: the
debug panel appears beside the parcel card.
