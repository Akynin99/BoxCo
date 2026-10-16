# T07 — Held items and inspect

**Depends on:** T05, T06. **Runs alongside:** T14. **Size:** L.

## Why

GDD §10 «Предмет в руках», «Осмотр и контекстное действие», «Отображение для других игроков». Today the
carried box hangs off a hand transform with an arm (`Visual/HandKit.cs`, `ParcelCarrier`), the box spins
while `Inspect` is held (`ParcelCarrier.Inspect`), the stamp's drum rolls on ПКМ (`PlayerInteractor.UpdateDrum`),
and tools have a `ConfigureFocus` pose (`SharedTool`). The contract is now general and per item.

Read `Docs/GDD/10-world-interaction.md` in full — this task is most of it.

## What T05 left for you

- Q: under `dropTapSeconds` it releases, past it the wind-up starts (`ParcelCarrier`, tech plan C80). The throw
  gauge is drawn on the box when the wind-up begins.
- The placement turn is chosen by `ParcelCarrier.RankOrientations` from the side of the box facing the player —
  i.e. from the box's rotation in the hands. Your inspect rotation must be that rotation, so turning the box in
  inspect is what changes how it lands. Keep `RankOrientations` reading the actual held rotation.
- `ParcelCarrier.Inspect / IsInspecting / StopInspecting` exist and spin the box today; replace them with the
  full inspect mode rather than adding a second one.

## What to build

1. **Carry pose, per item.** Locally the item and a hand sit at the lower right, centred around ~80% of
   screen width and ~85% of height, characteristic part always in frame when looking up or down (box: the
   near top corner and part of the top and a side; stamp: grip and drum; rag: cloth and fingers; knife:
   handle and blade pointing away). Each item type has its own carry position/scale and inspect
   position/scale — data, not code (a small per-item pose table in `DepotGreyboxConfig` or a new
   `HeldItemPoses` asset; your call, record it). ~0.2 s eased transition into the carry pose. No sway, no lag.
2. **No clipping.** The local held item and hand render separately from the world so they never sink into
   walls or furniture and never block the interaction ray (an overlay camera on its own layer, or render
   order + layer; URP camera stacking is available). The ray must ignore that layer.
3. **Inspect = hold ПКМ, for every item.** In ~0.2 s the item moves to screen centre and scales so its largest
   side fills ~55–65% of screen height; the crosshair hides; the mouse stops turning the camera and acts on
   the item: **box** — free rotation, kept after exit (and this yaw is what T05's rotation choice reads);
   **stamp** — vertical mouse rolls the drum and selects the centred slot, the stamp itself does not turn;
   **rag, knife, other** — free rotation. Release ПКМ → ~0.2 s back, camera and crosshair restored.
4. **Moving while inspecting.** WASD keeps moving relative to the camera direction frozen at entry; Shift
   runs; jump and interacting with other objects are unavailable; the item cannot be swapped. A Q tap first
   ends inspect, then releases; a Q hold ends inspect and starts the throw wind-up. If the item is forcibly
   lost (removed, taken by the host), inspect ends.
5. **What others see.** The world model of the item in the avatar's hand in a carry pose; during inspect, at
   chest height with the arm a little forward and raised, the head tilted to look at it and following it a
   little; legs keep walking. Replicate: carrying, inspecting (bool), the box's in-hand rotation (when it
   changes, throttled), the stamp's selected slot (already replicated as the session stamp slot), release and
   throw. The local and world poses need not match in position.

## Out of scope

The jack (it is not a held item — T09); the stamp editor (T15).

## Files you own

`Gameplay/ParcelCarrier.cs`, `PlayerInteractor.cs` (inspect/drum/input only), `SharedTool.cs` (poses),
`Visual/HandKit.cs`, `Visual/ToolKit.cs` (only if a tool needs a pivot), `Net/NetworkPlayer.cs`
(inspect state + head-to-item), `Visual/CharacterKit.cs` (arm/hand pose on the avatar),
`Data/DepotGreyboxConfig.cs` + `.asset` or a new pose asset, `Prefabs/Player.prefab` (overlay camera).

## Tell the user to test

Pick up each item and look up and down: it stays readable bottom right and never sinks into a wall. Hold ПКМ
on a box, turn it, release, place it: it lands turned the way you left it. Hold ПКМ with the stamp and move the
mouse vertically: the drum rolls. Walk while inspecting. With a second player: they see you hold the box at
chest height and look at it.
