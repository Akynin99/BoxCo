# T01 — The parcel is a shape: six forms, a 10 cm grid

**Depends on:** nothing. **Runs alongside:** T06 only. **Size:** XL — the foundation every later task
measures against. Take the time to get it right; compile errors here block the whole pack.

## Why

GDD §02 «Посылка» replaces the three cube sizes with six authored shapes with real dimensions, and says
«маленькая / средняя / большая» is an internal word that is never shown, never printed, never scanned and
**never used by placement as a permission**. GDD §06 «Пространственная метрика» sets the placement grid to
**10 cm**. The code today does exactly what the chapter forbids: `ParcelSize { Small, Medium, Large }` is a
cube whose edge is `size + 1` cells of `cellSize = 0.25 m`, and that enum drives the factory, the view, the
stack rules, the pallet packer, the commission and the walking speed.

Read: `Docs/GDD/02-parcel.md` (sections «Рабочая классификация размеров», «Формы для прототипа»),
`Docs/GDD/06-spatial-metric.md` («Сетка размещения»), `Docs/GDD/10-world-interaction.md`
(«Размещение коробок друг на друге»).

## The shapes (§02)

| Internal class | Shape | Size, cm (W × D × H) |
|---|---|---|
| small | compact cube | 20 × 20 × 20 |
| small | small rectangular | 30 × 20 × 20 |
| medium | standard | 40 × 30 × 30 |
| medium | long | 60 × 30 × 20 |
| large | wide | 80 × 60 × 40 |
| large | tall | 60 × 40 × 70 |

Height is the third number — the box has a defined top (§02 «Внешняя форма»). Every dimension is a whole
number of 10 cm cells.

## What to build

1. **Data.** A `ParcelShape` enum (six values) in `Data/ParcelEnums.cs`, and a shape table in
   `BalanceConfig`: per shape — id, size in cells (x, z, y), internal class, spawn weight. Keep the internal
   class (`ParcelSize` can survive as that internal label) for exactly two uses: the commission table
   (§07 still pays by class — tech plan C37) and "carrying a large box walks slower" (§06: «скорость с
   большой коробкой»). Nothing else may branch on it.
2. **`cellSize` → 0.1.** Every surface's cell counts are currently authored for 25 cm cells. Re-express
   each one so the physical size **in metres stays what it is today** (tech plan C36: the room's metric is
   not decided, so the hall keeps its shape while the boxes change). That is: multiply the counts by 2.5 and
   round to a sensible whole number. Affected fields live in `DepotGreyboxConfig` (`truckBedCells`,
   `serviceCounterDepthCells`, `fridgeCells`, `benchCells`, `scannerCells`, `scalesCells`,
   `shelfCellsWide/Deep`, every `*HeadroomCells`) and in `BalanceConfig` (`palletCells`,
   `palletHeightCells`), plus the fitting cabin shelf (`FittingRoom.cs`, hard-coded 3×3) and anything else
   `grep cellSize` finds. Headroom must still fit the tallest shape (70 cm) wherever a box can go.
3. **Parcel.** `Parcel` replicates its shape (SyncVar), derives `Dimensions` and its cell footprint from the
   table, and keeps `Orientation` (0–3 quarter turns, `ParcelOrientation.cs`) as the thing that swaps x and z.
   `FootprintXZ` must account for orientation. Rename or replace `Size` so the compiler finds every caller.
4. **Stacking (§10).** A box rests on exactly one support and its footprint must fit *inside* that support's
   top face; several smaller boxes may stand side by side on one large box. Today's rule is "fits inside",
   which carries over — check it still holds with non-square footprints and rotations. A box's top face is a
   `StorageSurface` sized to the box's footprint (`Parcel` builds `_top`).
5. **Factory & spawning.** `ParcelFactory`/`ParcelSpec` take a shape; `GameSession.RollSize` becomes a shape
   roll by weight; bringers and senders roll shapes too; `DepotBootstrap` and `ShowcaseBootstrap` sample
   parcels cycle through all six.
6. **The pallet packer** (`GameSession.PackTowers`) currently sorts by size and stacks only on something at
   least as wide. With six shapes: sort by footprint area, place a box on a tower only if its footprint fits
   inside the tower top's footprint (try both orientations), otherwise start a new tower; towers must fit the
   pallet base in cells and the pallet's height. Keep it deterministic enough to read; it need not be optimal.
7. **View.** `ParcelView`/`ParcelVisualKit` build a non-cubic box from `Dimensions`. Do **not** restyle the
   box (that is T12) — only make the existing look follow real dimensions.
8. **HUD.** `InteractionHud.Shape()` must not name a class ("маленькая" etc. may not be shown). Show the
   real size, e.g. «40 × 30 × 30 см».
9. **Walking speed.** `PlayerController` slows down for the *internal* large class, as today.

## Out of scope

Rotation choice when placing, the ghost, Q behaviour (T05); box states (T02); visuals (T12); removing
codes/zones (T04); the 1.70 m height rule (T05).

## Files you own

`Data/ParcelEnums.cs`, `Data/BalanceConfig.cs` + `Content/Config/BalanceConfig.asset`,
`Data/DepotGreyboxConfig.cs` + `Content/Config/DepotGreyboxConfig.asset` (cell fields only),
`Gameplay/Parcel.cs`, `ParcelFactory.cs`, `ParcelView.cs`, `ParcelOrientation.cs`, `StorageSurface.cs`,
`RackBuilder.cs`, `Equipment.cs` (fridge cells), `FittingRoom.cs` (shelf cells), `IntakeStations.cs`
(cells), `DepotGreyboxBuilder.cs` (bench/counter cells), `TruckBuilder.cs`, `PalletBuilder.cs`,
`PalletKeeper.cs`, `GameSession.cs` (roll, packer, commission call sites only), `DepotBootstrap.cs`,
`ShowcaseBootstrap.cs`, `PlayerController.cs` (the one speed line only — T06 owns the rest of this file;
keep your change to that line), `Visual/ParcelVisualKit.cs`, `UI/InteractionHud.cs` (shape text only).

## Acceptance

- `python Tools/check.py` clean; no remaining `GetParcelEdgeCells` or cube assumptions (`grep` for
  `Footprint(`, `edge`, `size + 1`).
- A day's manifest contains all six shapes in proportion to their weights.
- In code, nothing but commission and walk speed reads the internal class.

## Tell the user to test

Start a day: the pallet holds visibly different shapes; a long box placed on a shelf turned 90° takes the
right cells; a small box can be stacked on a wide one, a wide one cannot go on a small one; two small boxes
fit side by side on top of a wide box; carrying the wide or tall box walks slower.
