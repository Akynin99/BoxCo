# T08 — Pallet v2: a surface again, it outlives its cargo, the skip, the truck

**Depends on:** T05 (placement), T13 (gate and outdoor positions). **Runs alongside:** T11. **Size:** L.
Q2 and Q3 are answered (README) — the rules in items 5 and 6 are decisions, not placeholders.

## Why

GDD §10.1 «Рохля и паллет» (ready for prototype) and §04. Today (M6.6a/b): the pallet arrives on the truck
bed, the jack lifts it whole (`GameSession.RequestLiftPallet/RequestDropPallet`, `PalletRecord.Carrier`),
the film is cut with the knife and becomes rubbish, the base is **placement-locked** («Обратно на паллет не
ставят», `PalletBuilder`), **empty pallets are deleted** (`GameSession.RemoveEmptyPallets`), the bed refuses
outbound while a pallet is on it, and the truck leaves on the **red button** (`DispatchButton`,
`ServerRequestDispatch`).

Read `Docs/GDD/10.1-jack-and-pallet.md` in full and `Docs/GDD/04-flows.md` («Входящее»).

## What T13 left for you

- The skip exists outdoors in the yard: `DepotGreyboxConfig.skipSpot` / `skipSize`, built by
  `DepotGreyboxBuilder` (look only). Make it the interactable described below.
- The garage door (`TruckRig`) opens **only** with the truck (C166). Wheeling an empty pallet to the skip needs
  a way out to the yard: open the door whenever the jack — or anyone — is near it from the inside, or keep it
  open outside the truck's run; pick one and record it.
- `firstPalletSpot` is where day one's pallet stands.

## What T05 left for you

- `StorageSurface.OffersPlacement` refuses the top of **any** box whose stack stands on a pallet
  (`Parcel.PalletLayer != null`), sealed or not (tech plan C82). Once the film is cut, box tops on the pallet
  must offer placement again: test the pallet's `IsSealed`, not the mere presence of the pallet.
- The pallet base is placement-locked through `SetPlacementLocked`, which `OffersPlacement` treats as "not a
  surface" (no ghost). Unlock it when the film is cut.
- Placement refusals are the ghost's red shake (`PlayerInteractor.ShowPlacementRefused`,
  `Parcel.TargetPlacementRefused`), never text — use them for the pallet too.

## What to build

1. **An unwrapped pallet is an ordinary placement surface** — on the floor and on the jack. Remove the
   placement lock once the film is cut (still locked while wrapped: «пока плёнка не снята … на паллет нельзя
   ставить»). Boxes, single or stacked, go back on a partly or fully emptied pallet under the normal rules.
2. **Boxes ride along** keeping their relative positions (already true through parenting — keep it).
3. **Empty pallets persist.** Remove `RemoveEmptyPallets`; an empty pallet stays where it is and can be picked
   up again by a free jack.
4. **The outdoor skip.** A large rubbish skip outdoors near the unloading area (T13 places it; if T13 has not
   landed, add a config offset). Wheeling an **empty** pallet to it and acting on the skip throws the pallet
   away (record removed, jack freed). The skip also takes rubbish heaps carried by hand (it is "the final
   point" for rubbish — T10 adds the mobile bin).
5. **The jack is a commitment (Q2: decided — a loaded pallet cannot be set down).** The forks cannot be lowered while at least one box is on
   the pallet; so the jack stays busy until its pallet is empty. While the jack is busy, **no pallet can be
   taken off the truck**. A new pallet still arrives every evening regardless of unopened ones.
   The one loaded pallet that stands on the floor is **day one's** (C22: it was "delivered" before the game
   starts). A free jack may pick it up like any other; once lifted, the same rule holds — it goes down only
   empty. Unwrapped or not, its boxes can be taken off where it stands.
6. **The truck leaves by itself (Q3: decided as below).** Once its pallet is fully out of the bed: if no outbound
   box is waiting anywhere in the depot, the truck leaves on its own; otherwise the red button stays as today
   and is the way to send it off after loading. Record as a C-number referencing C35.
7. Keep T09 in mind: it replaces how the jack is driven and how forks go up and down. Put the rules above
   (lowering refused with boxes, extraction refused while busy, skip) behind small host methods that T09 can
   call (e.g. `CanLower(palletNumber)`, `CanExtract()`), not inside today's click handlers.

## Out of scope

Driving, pumping, alignment, the jack camera (T09); scales and bin on pallets (T10).

## Files you own

`Gameplay/GameSession.cs` (pallet/jack/dispatch parts), `Pallet.cs`, `PalletBuilder.cs`, `PalletKeeper.cs`,
`Rubbish.cs` (skip), `DispatchButton.cs`, `TruckBuilder.cs`, `DepotGreyboxBuilder.cs` (skip placement only,
if T13 did not add it), `Data/DepotGreyboxConfig.cs` + `.asset` (skip offset only).

## Tell the user to test

Evening: pull the pallet out, the truck drives off by itself if nothing is waiting to ship. Cut the film,
take two boxes off, put one back on the pallet — accepted. Try to lower the forks with boxes aboard — refused.
Empty the pallet, lower it, back the jack out: the pallet stays. Next evening, with the jack busy, the new
pallet cannot be extracted. Wheel an empty pallet to the skip outside and throw it away.
