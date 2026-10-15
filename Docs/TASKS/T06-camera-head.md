# T06 — The camera is a head; player metric 1.8 / 1.70

**Depends on:** nothing. **Runs alongside:** T01 (keep to your files — T01 changes one speed line in
`PlayerController.cs`; do not reformat that file wholesale). **Size:** M.

## Why

GDD §10 «Камера, руки и центральная точка» and §06 «Игрок». Today `PlayerController` turns the whole body
with the mouse (`transform.Rotate` on yaw, pitch on `cameraPivot`), the avatar has no head aim, and the
metric is 1.7 / 1.55.

Read `Docs/GDD/10-world-interaction.md` («Камера, руки и центральная точка», «Поворот камеры и головы»,
«Отображение для других игроков» — the head part) and `Docs/GDD/06-spatial-metric.md` («Игрок»).

## What to build

1. **Metric.** `playerHeight` 1.8, `playerEyeHeight` 1.70 in `Content/Config/BalanceConfig.asset`
   (the C# defaults too). `PlayerController.Awake` already applies them.
2. **Head and body.** The mouse turns the camera (the head), not the body. Horizontal look is limited to
   about **±80°** around the body's facing; vertical to about **+60° up / −70° down**. No roll. The body turns
   only through movement: when the player moves with WASD the body turns toward the movement direction
   (smoothly), and the movement direction is relative to where the camera looks. When the head reaches its
   yaw limit and the mouse keeps going, the head stops — do not drag the body (§10: «Корпус не следует за
   направлением головы»). New `BalanceConfig` fields for the four limits and the body turn rate.
3. **Light smoothing** of small mouse movements that does not hide deliberate gestures (a short critically
   damped filter is enough; add a field for its strength).
4. **The head is replicated.** Other players see the avatar's head turn and tilt to the owner's camera
   within the limits; a quick up-down reads as a nod, left-right as a shake. Replicate yaw/pitch relative to
   the body (two small values, owner-written, interpolated on observers). Apply them to the avatar's head
   node built by `Visual/CharacterKit.cs` (add a named head pivot if there is none).
5. **Free hands are invisible** to their owner: no arms, torso or legs in the local view. Check the local
   avatar is hidden for its owner (or culled by layer) and stays visible to others.
6. **Crosshair**: already a dot that changes on a target (M8.1) — leave it.

## Out of scope

Held-item presentation and inspect (T07); the jack driving camera (T09).

## Files you own

`Gameplay/PlayerController.cs` (except the carried-speed line T01 may touch), `Net/NetworkPlayer.cs`,
`Visual/CharacterKit.cs`, `Prefabs/Player.prefab` (only if a head pivot must be wired),
`Data/BalanceConfig.cs` + `.asset` (new fields in their own `[Header("Camera and head (§10)")]` block placed
after the player metric block — T01 edits other parts of this file).

## Tell the user to test

Look around without moving: the view stops ~80° to either side; walk: the body swings to follow; with a second
player, nodding and shaking the head is visible on your avatar; eye height feels taller (1.70).
