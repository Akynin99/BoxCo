# F1 — Surfaces the aim cannot find, the scales' dial, the top shelf

**First playtest, 23 October 2026.** Runs alongside F2 and F3 on its own branch. Reserved: C190–C199, script GUIDs
b0c00160–b0c0016f, asset GUIDs b0c10120–b0c1012f.

Read `Docs/TASKS/README.md` (executor rules, report template) and `Docs/TECH_PLAN.md` §12 (T05 C82–C86, T08 C114,
T11 C141, T13) first.

## The common cause of #9, #10, #15 (found by the orchestrator — verify it)

`PlayerInteractor.TryResolve` turns the collider under the aim into a target: first
`collider.GetComponentInParent<IInteractable>()`, and only if that has nothing to say,
`collider.GetComponentInParent<StorageSurface>()`. A surface is found **only if the collider hit is inside the
surface's own hierarchy**. Racks work because their shelf board is a child of the surface anchor. Elsewhere the
visible, solid part is a *sibling* of the anchor:

- **Packing bench** (`DepotGreyboxBuilder.BuildPackingBench`): the `Top` board is a child of the bench root; the
  `Surface` anchor is another child. The ray hits `Top`, finds no surface → no ghost, ЛКМ does nothing.
- **Scanner** (`IntakeBuilder.BuildScanner`, T11): `Body`/`Belt` are children of the station root, the anchor is a
  sibling. Same failure.
- **Scales** (`IntakeBuilder.BuildScales`): check the pan the same way.
- **Pallet** (`PalletBuilder`, T08 C114): the thin `Base_Plate` *is* under the anchor, but `Pallet` (the root) is an
  `IInteractable` and is asked first. `Pallet.TryGetPrompt` returns false only when `IsCut && IsCarrying`; check it
  is really reached and what wins when the aim hits the base board instead of the plate. The user reports: opened
  pallet + box in hand → no ghost, ЛКМ does nothing.

Before T05 the floor fallback (ЛКМ placed at the aimed point) hid all of this.

**Fix generically**, not per object: e.g. a tiny component (`SurfaceProxy { StorageSurface Target }`) on every
collider that stands for a surface, read by `TryResolve` before falling back to `GetComponentInParent`; or parent the
visible top of each station under its anchor. Whatever you choose, every station surface must resolve, and the rule
must be written down so new stations do not repeat this. Grep every `AddComponent<StorageSurface>()` and check each
(service counter, truck bed, fridge, fitting-cabin shelf, bench, scanner, scales, pallet, parcel tops, racks).

## Playtest items

- **#9** — cannot put a box back on an opened pallet: no ghost, ЛКМ does nothing (§10.1: an opened pallet is a
  placement surface, on the floor and on the jack).
- **#10** — a box cannot be put on the scanner's input.
- **#15** — the packing bench (the table with three kits on a shelf) does nothing on ЛКМ with a damaged box. It mends
  a box *placed on its surface*; the player must be able to place it there.
- **#2** — the scales' dial faces the floor, not the player, and a large box on the pan covers it. Tilt the dial toward
  a player standing at the scales and move it to the side of the pan (off-centre, on a post), clear of the tallest
  box the pan accepts. `IntakeBuilder.BuildScales`, `Visual/StationKit.Dial`. After T10 the scales stand on a pallet
  base — keep the dial on the moving station.
- **#8** — on the **top** shelf of a rack: box A has box B on it, there is room for box C beside B on A's top, but the
  ghost goes red. Lower shelves work. Likely the §06 rule (C85): the top shelf's surface is at about 1.47 m, so any box
  30 cm or taller standing there has its top above 1.70 m and nothing may be put on it — B could only have arrived as
  part of a carried stack. **Verify with the numbers.** If that is the cause, it is correct behaviour: say so in the
  report and propose to the user how to make it legible (the GDD forbids refusal text). If it is not, find and fix the
  real cause.

## Files you own

`Gameplay/PlayerInteractor.cs` (target resolution only), `StorageSurface.cs`, `Pallet.cs`, `PalletBuilder.cs`,
`IntakeStations.cs`, `Visual/StationKit.cs`, `DepotGreyboxBuilder.cs` (the packing bench only), new small files if
your fix needs them. F2 edits `PlayerController`, `ParcelCarrier`, `HeldItemView`, `HandKit`, `ToolKit`,
`DepotGreyboxConfig` (`heldPoses`); F3 edits `TruckRig`, `DepotGreyboxBuilder` (outdoor ground), `ParcelView`,
`ParcelPrintKit`, `Customer`, `GameSession`, `JackDriver`, the HUD — do not touch those.

## Tell the user to test

Each item above, plus: every other surface still takes a box (rack, fridge, counter, truck bed, box tops, cabin shelf
stays locked).
