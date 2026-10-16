# T10 — Scales on a pallet and the mobile rubbish bin

**Depends on:** T09. **Runs alongside:** T15. **Size:** M.

## Why

`Docs/GDD/prototype-scene.md` §5.3 item 20 and §6: the **scales stand on a pallet** and can be moved with the
jack at any time, even when ordinary rearranging is not available; a **rubbish bin on a pallet** in the work
area holds **up to 5 units of rubbish**, and when full the player wheels it with the jack to the large outdoor
skip and empties it. Today the scales are equipment moved only at night by the furniture mover
(`Equipment.cs`, `FurnitureMover.cs`), and the bin is a fixed object with unlimited capacity (`Rubbish.cs`,
`RubbishBinBuilder`).

## What T13 left for you

The scales (`scalesSpot`) and the rubbish bin (`rubbishBinSpot`) stand on the warehouse floor at their spots,
without pallets; the skip is in the yard (`skipSpot`). The scales are still equipment from M9.1.

## What T09 left for you

- Anything the jack lifts carries a `JackLoad` component (`Gameplay/Jack.cs`): `Kind` (`JackLoadKind`, today only
  `None` and `Pallet`), `Number`, `Size`. Add `Scales` and `RubbishBin` kinds and give both a liftable base.
- The jack's state is `GameSession.JackState` (`JackRecord`: `LoadKind`, `Load`, `LoadTurn`); the host attaches a
  load on the last pump (`JackGeometry.FindSeated`) and sets it down in `ServerUpdateJack` — today only pallets are
  handled there (`ServerPalletOntoJack`, `ServerSetPalletDown`). Add the same two steps for your kinds, writing the
  pose into whatever record holds them (the scales are an `EquipmentRecord`; the bin needs a record of its own or
  an `EquipmentRecord` kind — your call, record it).
- The skip is used on foot (C125): let go of the jack beside it and aim at the skip. Emptying the bin follows the
  same pattern.

## What to build

1. **Liftable bases.** Using what T09 built for "something the jack can lift", give the scales and the bin
   their own pallet base. Lifting one, driving it, lowering it — the same as a cargo pallet, at any phase.
   Their pose replicates through the same record kind as other liftables (or `EquipmentRecord` if T09 reused
   it — follow T09's report).
2. **The scales keep working wherever they stand** (their surface moves with them).
3. **The bin.** Throwing a carried rubbish heap into it adds one unit; at 5 it refuses («Бак полон — к
   уличному контейнеру», this one may be text: it is not a placement refusal). The fill level is visible on the
   model (heaps inside). Driving the bin to the outdoor skip (T08) and acting on the skip while it is next to
   it — or lowering it there, your call, record it — empties it.
4. **Starting set.** The scene has one scales-pallet and one bin-pallet in the work area (T13 positions). If the
   scales are still a shop item (M9.1 — they were bought), reconcile: the prototype scene lists them as present
   from the start; make that the config default and keep the shop line only if the user asks (record it).

## Files you own

`Gameplay/Equipment.cs` (scales kind), `Rubbish.cs`, `IntakeStations.cs` (scales build), whatever T09 made
liftable, `GameSession.cs` (bin fill, emptying), `Data/BalanceConfig.cs` + `.asset` (`binCapacity` = 5),
`Data/DepotGreyboxConfig.cs` + `.asset` (spawn offsets).

## Tell the user to test

Carry five film heaps to the bin; the sixth is refused. Drive the bin out to the skip and empty it. Move the
scales with the jack in the middle of the day and weigh a box where they now stand.
