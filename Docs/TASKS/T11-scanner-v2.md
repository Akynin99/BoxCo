# T11 — Scanner v2: the conveyor tunnel; one box on the scales

**Depends on:** T04 (names), T05 (placement and refusal), T13 (where it stands). **Runs alongside:** T08.
**Size:** L.

## Why

GDD §02.1 «Рентгеновский сканер» and «Механические весы» were rewritten. Today the scanner
(`Gameplay/IntakeStations.cs`, `Scanner`) is a 3×3 surface under an arch with a screen; a sweep plays and the
snowflake/glass symbols show while the box sits there; it is local presentation only. T04 added a host-side
"print the name" hook.

Read `Docs/GDD/02.1-parcel-properties-marking.md` («Рентгеновский сканер», «Механические весы»,
«Пайплайн изучения и маркировки») and `Docs/GDD/02.2-parcel-visuals.md` («QR-код и имя получателя»).

## What T04 and T13 left for you

- The scanner stands at `DepotGreyboxConfig.scannerSpot` by the warehouse's north wall (T13).
- `Scanner.Update` currently calls `Parcel.ServerPrintName(face)` on the host when its sweep completes, with the
  face toward the screen worked out in `ScreenFacingFace` (T04). Move that into the conveyor's host-side exit or
  mid-tunnel event; keep the face logic.

## What to build

**Scanner.**
1. **The machine.** Like an airport scanner: a closed rectangular tunnel on a table, a belt with an **input**
   section and an **output** section, a screen on one long side. Built procedurally (`Visual/StationKit.cs`).
2. **One box.** The input section is a placement zone for exactly one box: no stacks, nothing on top of it,
   nothing else while the machine is busy (input, tunnel or output occupied). Refusals use T05's ghost
   feedback. The placed box is centred on the belt.
3. **Run.** As soon as a box lands on the input the belt starts by itself and carries it through the tunnel to
   the output, then stops. Per `CLAUDE.md` rule 5, **a conveyor is not physics**: the host records the entry
   timestamp and the exit event; every machine interpolates the box along the belt from that timestamp. The
   box is a parked parcel on a moving anchor, not a rigidbody.
4. **The screen.** During the pass it shows the fragile icon and the snowflake for what the box has (both if
   both), and below them the **recipient's name** (T04). It stays for `scannerResultSeconds` (new config, 5 s)
   after the box leaves the tunnel, then clears. This is presentation and may stay local, driven by the
   replicated timestamps.
5. **The print.** During the pass the host prints the recipient's name on the box's side **facing the
   screen** (T04's `ServerPrintName(face)`): work out which local face of the box points at the screen given
   its orientation on the belt. The name faces the player standing at the screen side when the box comes out.
   Only the name is printed — never the properties.
6. **Taking the box** off the output section is ordinary pickup. A box can be scanned again (name already
   printed: print nothing new).

**Scales.**
7. One box only, no stack, nothing on top, auto-centred on the pan; busy while occupied. The dial (white /
   red zone), the quiet click for an ordinary box and the bell + spring rattle for a heavy one exist
   (`Scales`, `AudioConfig.scalesLight/Heavy`) — keep them, make the one-box rule real.

## Files you own

`Gameplay/IntakeStations.cs`, `Visual/StationKit.cs`, `StorageSurface.cs` (a "single item, no stacking"
option if needed — keep it data on the surface, per `CLAUDE.md` rule 7), `GameSession.cs` (scanner entry/exit
host events only), `Parcel.cs` (only if parking on a moving anchor needs it), `Data/DepotGreyboxConfig.cs` +
`.asset` (scanner dimensions/belt), `Data/BalanceConfig.cs` + `.asset` (`scannerResultSeconds`, belt speed),
`Data/AudioConfig.cs` + `.asset` (belt loop, beep — empty clips allowed), `Docs/AUDIO.md`.

## Tell the user to test

Put a box on the scanner's input: the belt runs, the box goes in, the screen shows its icons and a name, the
box comes out with the name printed on the side facing you, the screen clears ~5 s later. Try a second box
while it runs: refused with the ghost shake. Try to stack on the scales: refused.
