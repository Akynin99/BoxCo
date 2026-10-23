# F2 — The camera, the hand, the held box

**First playtest, 23 October 2026.** Runs alongside F1 and F3 on its own branch. Reserved: C200–C209, script GUIDs
b0c00170–b0c0017f, asset GUIDs b0c10130–b0c1013f.

Read `Docs/TASKS/README.md` (executor rules, report template) and `Docs/TECH_PLAN.md` §12 (T06 C90–C91, T07
C100–C107) first, then `Docs/GDD/10-world-interaction.md` («Камера, руки и центральная точка», «Предмет в руках»,
«Осмотр»).

## Playtest items

- **#1 — the camera stops dead when the player turns on the spot.** T06 implemented §10 literally: the head turns
  ±80° around the body and «корпус не следует за направлением головы … меняется только в связи с перемещением через
  WASD». Standing still, the view hits the limit and cannot go further — in play this feels broken. **Decided by the
  user (orchestrator recommendation): when the head reaches its yaw limit, the body turns with it** so the view never
  stops; the head still leads the body by up to the limit, and walking still swings the body to the camera's heading
  (C90). Applies to normal walking only — the jack's driving camera (T09, ±45° around the handle) keeps its hard
  limits, where they make sense because the hands are on the handle. Record as a C-number noting the deviation from
  §10's literal wording, for the designer.
- **#4 — the player's own arm passes through the carried box** in the first-person view. Hide the arm locally
  (`Visual/HandKit.cs` arm under the held-item view). Other players must still see the avatar's arm holding the item
  (T07's remote pose — `NetworkPlayer`/`CharacterKit` — leave it as is).
- **#5 — a stack released with Q goes through the floor.** The held item is drawn by the overlay camera at a distance
  chosen to fit the screen (T07 C101), so its world position can be low, far or inside geometry; a released stack
  starts from there. On release (tap and throw), put the item at a safe world pose first: in front of the player at
  chest height, pulled back toward the player until clear (cast against the world), never below the floor or inside a
  wall, then let it fall. Whole stack together. T07 listed this as a risk ("can start inside a wall").
- **#6 — the carried box is tilted.** The box must keep the same angle in the carry pose as in the close look (ПКМ):
  ПКМ only moves it toward the centre and scales it, it never changes its angle. `DepotGreyboxConfig.heldPoses` (Box
  row: carry tilt vs inspect tilt) and `Gameplay/HeldItemView.cs`. Tools keep their own poses unless the same issue
  shows; say what you changed.
- **#13 — in the stamp's close look the drum's drawings cannot be seen**: the stamp's own model covers them. Pose the
  stamp (Stamp row of `heldPoses`, and the model in `Visual/ToolKit.Stamp` if needed) so the centred slot faces the
  camera unobstructed while the vertical mouse rolls the drum (T07 C100–C105, T15 notes the pad is +Y, drum on +Z).

## Files you own

`Gameplay/PlayerController.cs`, `ParcelCarrier.cs`, `HeldItemView.cs`, `Parcel.cs` (release path only),
`Visual/HandKit.cs`, `Visual/ToolKit.cs` (the stamp only), `Data/DepotGreyboxConfig.cs` + `.asset` (`heldPoses`
and new fields only), `Data/BalanceConfig.cs` + `.asset` (camera fields only). F1 edits `PlayerInteractor`,
`StorageSurface`, `Pallet`, `IntakeStations`; F3 edits `TruckRig`, `DepotGreyboxBuilder`, `ParcelView`, `Customer`,
`GameSession`, `JackDriver`, the HUD — do not touch those.

## Tell the user to test

Turn on the spot: the view keeps going, the body follows. Carry a box: no arm through it; another player sees the
arm. Carry a box: it is level, and ПКМ only brings it closer. Release a stack of six with Q near a wall and in the open:
it lands on the floor in front. Stamp close look: the drawings on the drum are visible while rolling.
