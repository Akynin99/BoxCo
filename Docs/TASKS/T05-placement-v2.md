# T05 — Placement v2: the floor, the Q tap, the ghost, rotation, 1.70 m

**Depends on:** T04 (both touch `Parcel.cs`). **Runs alongside:** T12. **Size:** L.

## Why

GDD §10 «Взаимодействие с миром» (ready for prototype) redefines putting things down, and §06 adds a height
limit. Read `Docs/GDD/10-world-interaction.md` sections «Общая схема ввода», «Положить предмет через ЛКМ»,
«Невидимая сетка», «Призрак предмета», «Отпустить предмет», «Бросить предмет», «Размещение коробок друг на
друге», «Размещение стопки», and `Docs/GDD/06-spatial-metric.md`.

Today: ЛКМ with a box and no surface under the aim places it **on the floor** at `PlayerInteractor.PlacePoint`
(`ParcelCarrier.RequestPlaceAt`); refusals are **prompt text** from `StorageSurface.TryGetPrompt` and host
`Notice`s; the ghost (`Gameplay/PlacementGhost.cs`) previews; Q hold charges a throw, Q tap drops at the feet.

## What to build

1. **The floor is not a placement surface.** ЛКМ places only on a `StorageSurface` (shelves, tables, the
   top of a box, an open pallet, station beds). With nothing placeable under the aim, ЛКМ does nothing for a
   box. Rubbish follows the same rule (it is dropped with Q); a tool in the hands is still put back on its
   home with ЛКМ (its home is its surface).
2. **Q is two verbs.** Pressed for less than `dropTapSeconds` (new `BalanceConfig` field, 0.25): **release** —
   the item leaves the hands where it is and falls under physics (the existing loose/falling path); a
   released stack is released whole; a fragile box is **not** spoiled by a release. Held longer: the existing
   throw wind-up. Items that cannot be thrown ignore the hold.
3. **The ghost (§10 «Призрак предмета»).** Shown only while aiming at a placement surface with an item in
   the hands. One milky-white material with a cold tint at ~40% opacity and a thin light outline; no textures,
   no shadow, no collider. It shows the **whole stack** being carried, each box where it will end up. It says
   **nothing** in advance — no green/red, no text, before ЛКМ.
4. **Refusal.** On a ЛКМ the client predicts with the same check the host runs. If refused (by prediction or
   by the host): the item stays in the hands; the ghost turns red for 0.5 s and shakes sideways ~2 cm — two
   quick swings and back; the camera and the real item do not move; one short dull sound plays (new
   `AudioConfig` slot `placeRefused`, volume, distances — an empty clip is allowed); **no text**. Remove the
   refusal reasons from placement prompts and replace host placement `Notice`s with a targeted
   "placement refused" message that plays the same feedback on the owner.
5. **Rotation (§06, §10).** A box goes down at 0/90/180/270° relative to the surface. The game picks the
   allowed quarter turn **nearest to how the box is turned in the hands**; if that one does not fit, the next
   nearest, and so on. The carried box's yaw relative to the player is the input (T07 will let the player turn
   it during inspect; until then use its current carry yaw).
6. **Height limit (§06).** No placement on a surface whose top is higher than `maxSupportHeight` (new
   `BalanceConfig` field, 1.70 m) above the floor — measured to the surface, not to the box's top. A box whose
   top ends above 1.70 m can therefore take nothing on top of it.
7. **All §10 checks on the whole stack:** inside the zone, no overhang, no intersection with items, furniture
   or geometry, enough headroom, height limit, cells free, the surface allows the item and the count.

8. **Clean-up left by T03:** `Parcel.IsDampSource` and `Parcel.CrushDepth` are no longer used (the night pass
   keeps its own host-side state now). Remove them and every write to them.

## Out of scope

Inspect and held-item presentation (T07); station capacity of one box (T11); the pallet as a surface (T08);
camera (T06).

## Files you own

`Gameplay/PlayerInteractor.cs`, `ParcelCarrier.cs`, `PlacementGhost.cs`, `StorageSurface.cs`,
`Parcel.cs` (placement/release RPCs and the refusal TargetRpc only), `Rubbish.cs` (drop path only),
`Data/BalanceConfig.cs` + `.asset` (two fields), `Data/AudioConfig.cs` + `.asset` (one slot),
`Docs/AUDIO.md` (add the slot), `UI/PauseMenu.cs` (help rows).

## Tell the user to test

ЛКМ at the floor with a box: nothing. Tap Q: the box drops and rolls/settles; a fragile box survives it. Hold
Q: throw as before. Aim at a shelf: a white ghost of the whole stack; aim at a full spot and click: red shake
and a thud, no text. Turn toward a long box differently: it lands rotated. A shelf above 1.70 m refuses.
