# T09 — Driving the jack

**Depends on:** T06 (head/camera), T08 (pallet rules). **Runs alone.** **Size:** XL.

## Why

GDD §10.2 «Управление рохлей и камера» (ready for prototype, new chapter) turns the jack from a hand tool
into a vehicle the player drives in a mode of its own. Today the jack is a `ToolKind.Jack` taken into the
hands (`SharedTool.ConfigureGrounded` makes it follow the player's root), a pallet is lifted by clicking it
(`GameSession.RequestLiftPallet`) and lowered where it rides (`RequestDropPallet`).

Read `Docs/GDD/10.2-jack-control-camera.md` **in full, twice** — every number there is a starting value to put
in `BalanceConfig`. Also `Docs/GDD/10.1-jack-and-pallet.md` («Состояния рохли», «Перемещение паллета»).

## What T05 and T07 left for you

- The jack is still a `ToolKind.Jack` held through `ToolBelt`, but T07 made it a non-item: no pose, no close
  look, no arm (tech plan C107). Removing it from the tool flow is item 1 below — grep `ToolKind.Jack`,
  `HoldingTool`, `HeldTool == ToolKind.Jack` and `KindHeldBy` in `ParcelCarrier`/`PlayerInteractor`.
- The mouse wheel is free while driving: inspect is ПКМ-hold (T07) and does nothing for the jack.
- Pallet and box placement refusals are the ghost's red shake, never text (T05, C86).
- **Replace C117 (temporary, from T08's review):** today letting go of the jack with a loaded pallet sets the
  pallet down where it is (`GameSession.ServerRequestDropTool` → `ServerSetToolHolder` → `ServerDropPalletOf`,
  and the ЛКМ branch in `PlayerInteractor.Activate`). §10.2 wants the jack left standing with the pallet raised
  when the player stops driving. Remove the interim path when the jack becomes a world object.
- T08's host rules to call: `JackBusy`, `CanExtract()`, `CanLower(number)`, `PalletInVehicle`,
  `RequestDisposePallet`; the skip is `SkipBin` in `Rubbish.cs`; the garage door opens for people (C111).

## What to build

1. **The jack is a world object, not a tool.** Remove `ToolKind.Jack` from the hand-tool flow (holder ids,
   bracket, `ConfigureGrounded`). One jack in the prototype. Its state is a replicated record on the session:
   position, yaw, handle angle, fork stage (0 = down … 3 = transport; plus "lowering"), driver client id or −1,
   carried pallet number or −1. Late joiners get it for free from the record.
2. **Enter / exit.** With free hands, within normal reach, ЛКМ on **any** part of the jack's collider enters
   the mode (only one driver at a time; the host decides). The player moves to the handle end, takes it in
   both hands, the body faces along the handle toward its pivot; position and camera blend over ~0.2 s. ЛКМ
   again leaves; Q does nothing here. Shift does nothing while driving. Leaving with a lifted pallet leaves it
   on the lifted forks.
3. **The work camera.** First person, raised by `0.14 × playerHeight` above the normal eye, moved
   `0.20 × playerHeight` back from the handle, pitched ~10° down; recomputed from the metric. Look is free but
   limited to ±45° yaw around "along the handle toward the pivot" and +30° / −45° pitch from the work pitch;
   the mouse never steers. No bob, no roll, no tilt on turns, no auto-recentre. The far edge of a loaded
   pallet and the fork tips must be visible with the tallest allowed stack. This raise is local only.
4. **Steering (the pivot model).** The player moves the handle; the handle turns a caster unit under its base;
   the jack follows along an arc, the fork tips and pallet sweep a wider arc than the handle. W pushes, S pulls;
   W/S + A/D also shift the player and handle sideways, turning the caster; A or D alone does nothing; no
   turning on the spot; releasing W/S stops. A kinematic bicycle model (steered axle at the handle base, fixed
   axle at the fork rollers) fits exactly. Speeds and steer rate are config.
5. **Collisions** use the whole geometry — jack, pallet and its load. On contact the motion stops; no camera
   shake. The player's capsule moves with the handle and must not end up inside walls.
6. **Forks.** Mouse wheel up one notch = one pump: the lever kicks, the forks rise one step; **three** steps to
   the transport height. Wheel down one notch = the lever goes to "lower" and the forks sink smoothly to the
   bottom. Lowering is refused while T08's `CanLower` says no (boxes on the pallet). Only the manual jack
   exists; no upgrade levels (§99).
7. **The lever and two arrows on the handle** are part of the jack's model (no UI): up arrow lit while the
   forks are below transport height, a short flash on each pump; after the third pump the up arrow goes dark
   and the down arrow lights — the confirmation the pallet can be moved; the unavailable arrow keeps a dimmed
   outline. When the lowered jack is correctly under a pallet the up arrow gives a soft pulse and then glows
   steadily.
8. **Getting under a pallet.** Only with forks fully down. A hidden assist on the last stretch, moving forward
   only, when within ~10° of the pallet's axis and lateral error ≤ 10% of the pallet's width: it eases the angle
   and the offset (no snap, no teleport, the pivot motion still reads). On full insertion: a quiet click, a
   barely felt lock, the up arrow glows. Crooked or shallow: no glow, no pick-up.
9. **Lift and carry.** Forks down: the pallet is not attached; backing out leaves it. Reaching transport height
   while properly inserted lifts the pallet a little and attaches it (boxes ride along). Lowering sets it down
   and detaches it. Extraction from the truck goes through T08's `CanExtract`.
10. **Networking.** The driver's machine runs the motion and collisions for responsiveness and sends the pose
   at tick rate; the host validates (is the sender the driver, speed and steer within limits, pallet attach
   allowed) and writes the record; observers interpolate. Pumps and lowering are host-validated requests.
11. **What others see.** The driver's avatar holds the handle with both hands at its end, moves with it
    sideways on turns, and its head follows the driver's look within the limits; normal height (the camera
    raise is not visible).
12. **Sounds** (new `AudioConfig` slots, empty clips allowed): pump, lowering, insertion click, wheels rolling
    loop.

## Out of scope

Scales and the rubbish bin on pallets (T10 — but make "something the jack can lift" a component or record kind,
not "a cargo pallet", so T10 can reuse it). Jack upgrades.

## Files you own

New `Gameplay/Jack.cs`, `Gameplay/JackDriver.cs` (or similar); `GameSession.cs` (jack record and RPCs,
removing the old lift/drop), `PalletKeeper.cs`, `Pallet.cs` (jack prompts), `SharedTool.cs` (remove the jack),
`Visual/ToolKit.cs` (jack model with lever, arrows, caster), `PlayerController.cs`, `PlayerInteractor.cs`
(entering the mode; the old jack paths), `Net/NetworkPlayer.cs`, `Visual/CharacterKit.cs` (two-hand pose),
`Data/BalanceConfig.cs` + `.asset`, `Data/AudioConfig.cs` + `.asset`, `Docs/AUDIO.md`, `UI/PauseMenu.cs`
(help rows), `DepotGreyboxBuilder.cs` (jack spawn only).

## Tell the user to test

ЛКМ anywhere on the jack: you take the handle, the view rises and looks down the forks. W/S move; W+A arcs; A
alone does nothing. Drive under a pallet slightly crooked: it straightens, clicks, the up arrow glows. Three
wheel notches: the arrow swaps, the pallet lifts. Drive it through the door: the far corner hits the frame and
stops. Wheel down with boxes aboard: refused. With a second player: they see you holding the handle.
