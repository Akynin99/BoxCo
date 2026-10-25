# F5 — The stamp shows one drawing, facing the eye, by construction

**Third playtest round, 25 October 2026. Done by the orchestrator directly on master, then superseded by F6 (no drum; a card on the back) — see TECH_PLAN §12.** Runs alone. Reserved: C230–C239, script GUIDs b0c001a0–b0c001af, asset
GUIDs b0c10160–b0c1016f.

Read `Docs/TASKS/README.md`, `Docs/TECH_PLAN.md` §12 (T07 C100–C105, F2 C204, F4 C220–C221) and
`Docs/TASKS/F4-stamp-model.md` first.

## What the user sees after F4

1. In the close look (ПКМ) **the selected drawing faces the ceiling**, not the camera.
2. **A second drawing is visible underneath**, facing the floor.

## Why (found by the orchestrator — verify)

- **Two drawings:** the drum (`Visual/ToolKit.Stamp`) is an open polygon with one drawing per slot (`stampSlots` = 4),
  all exposed. The selected face points back-and-up (`StampDrumRestAngle` −45°); the slot opposite it points
  forward-and-down, so it shows from below. Every other face is visible too, from the right angle.
- **Facing the ceiling:** the close-look pose is tuned by hand-picked Euler angles (`heldPoses` Stamp
  `inspectAngles` (−45, 0, 0)) stacked on the drum's rest angle, composed by `HeldItemView`'s pose code. Two attempts
  on paper (F2, F4) have missed. Stop tuning angles.

## What to build

1. **A housing with one window.** Enclose the drum in a shell (part of the stamp's body) with a single opening on the
   rear, where the selected face sits. Only the face in the window is visible; the others are behind the housing.
   Rolling the drum carries drawings past the window. Same on the copy in the desk holder (`BuildStampHolder`) and on
   the stamp hanging on the pegboard.
2. **The close look aims the window at the camera by construction.** For the stamp, compute the close-look rotation
   from the actual geometry: the rotation that makes the window's outward normal (the selected face's normal) point at
   the camera, with the drawing's "up" matching the camera's up. Do it in code (`HeldItemView` / `ParcelCarrier`, where
   the pose is applied), not with `inspectAngles` — a stamp-specific rule, or a general "face this local direction to
   the camera" option on a pose row that the stamp uses. Rolling the drum turns the drum inside the housing; the
   window, and therefore the stamp, does not move.
3. **The carry pose** keeps the stamp held like a pistol, pointing forward and slightly down, with the window toward
   the eye so the current drawing can be glanced at without ПКМ. Verify the window is not facing away or up.
4. **Check numerically** before reporting: write down, for the carry pose and the close look, the window's normal in
   camera space (it must point toward the camera, i.e. roughly −forward of the camera) and the drawing's up (roughly
   camera up). Put the numbers in the report.

## Files you own

`Visual/ToolKit.cs` (the stamp only), `Gameplay/HeldItemView.cs`, `Gameplay/ParcelCarrier.cs` (pose application for
the stamp only), `Gameplay/SharedTool.cs` (stamp drum, `ShowSlot`, desk holder only), `Gameplay/StampEditor.cs`
(`StampHolder` only), `Data/DepotGreyboxConfig.cs` + `.asset` (Stamp `heldPoses` row only, and a new pose option if
you add one).

## Tell the user to test

Take the stamp: one drawing visible in the window on its rear, none elsewhere. Hold ПКМ: the window faces you, the
drawing upright and large; roll the mouse: drawings pass through the window one by one. The desk holder shows one
drawing too.
