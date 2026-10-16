# T12 — The parcel's look (§02.2)

**Depends on:** T02 (flags), T04 (QR and printed name). **Runs alongside:** T05 — do not touch
`BalanceConfig`, `PlayerInteractor`, `StorageSurface`, `Parcel.cs` gameplay code. **Size:** L.

## Why

GDD §02.2 «Визуал посылок» (ready for prototype, new chapter) is the single source of how a parcel looks.
Today `Visual/ParcelVisualKit.cs` + `Gameplay/ParcelView.cs` build a cardboard box with tape, flaps for the
opened state, a squash for damp/crushed, and stamp decals (`StampSlots`, `MaterialKit.Decal`).

Read `Docs/GDD/02.2-parcel-visuals.md` in full. Everything stays procedural (meshes from `MeshKit`, materials
cloned from `Resources/GreyboxBase.mat` through `MaterialKit` — never `Shader.Find`).

## What T04 left for you

`Parcel.NamePrinted`, `Parcel.NameFace` (0–5, the face toward the scanner screen, in the `StampPrint.NormalOf`
numbering) and `Parcel.RecipientName` (text from `CustomerLinesConfig.recipientNames`). Nothing draws the name
yet; the waybill and zone tab are already removed from `ParcelVisualKit`.

## What to build

1. **Cardboard.** Three warm tints — two light beige-brown, one darker beige — picked at random per box
   (deterministic from the parcel's object id so every machine agrees; no replication needed), unrelated to
   shape or properties. Matte, no fibre texture. **Noticeably rounded edges** (`MeshKit.Box` bevel). Volume
   from geometry, light and soft darkening near corners and folds (a baked vertex-colour AO along edges is
   enough); no drawn outline. Colours live in `VisualTheme`.
2. **Tape.** One strip of light, opaque, warm cream tape of medium width over the central top seam, running a
   little down two opposite sides; slightly smoother than the cardboard, not glossy. No other orientation
   marks.
3. **QR code** on the top face (a small generated texture or decal — any QR-looking pattern). **Printed name**
   on the side face recorded by T04 once `NamePrinted` is set: black or dark print directly on the cardboard
   (render the name into a texture once per box; a font asset is allowed only if it is referenced from a
   config — no runtime font lookup by name).
4. **Wet.** Shape unchanged. Every tint replaced by one shared much darker, cold grey-brown; darker random
   streaks over ~20–30% of the surface showing no direction; still matte; the tape darkens a little but stays
   lighter than the cardboard.
5. **Crushed.** Base and overall size kept; walls lose stiffness and bow inward, the top sags, the top outline
   goes uneven; not folded flat, not torn. **One deformed mesh per shape** (six): generate them procedurally
   once (deterministic) and cache. The tape deforms with the cardboard.
6. **Wet and crushed**: crushed shape, wet material.
7. **Opened** (look only): four top flaps up, the tape torn with a piece still stuck on one side and sticking
   out a little, crumpled paper inside hiding the contents.
8. **Stamps.** Black ink, readable with small gaps and rough edges. On a crushed box the print follows the
   surface. On a **wet** box the player's drawing **blurs** — thin marks stay recognisable, bold or complex
   ones become a dark blot (a blur of the stamp texture driven by wet). A wiped print leaves an uneven, dirty
   smudge slightly darker than the cardboard and much lighter than wet.
9. Remove anything left of labels, waybills, zone tabs, storage stripes.

## Out of scope

Placement, ghost (T05); stamp editor (T15).

## Files you own

`Visual/ParcelVisualKit.cs`, `Visual/MeshKit.cs`, `Visual/MaterialKit.cs`, `Visual/StampSlots.cs` (ink),
`Data/VisualTheme.cs` + `Content/Config/VisualTheme.asset`, `Gameplay/ParcelView.cs`, new visual helpers under
`Scripts/Visual/`.

## Tell the user to test

A pallet of boxes in three cardboard tints with one tape strip and a QR on top; scan one — its name appears on
the side; let one get wet (dark, streaky), one crushed (bowed walls, sagging top), one both; stamp a wet box —
the mark smears; wipe a print — a smudge remains; open one in the fitting room — flaps up, paper inside.
