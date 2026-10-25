# F4 — A new stamp model; smudges that can be seen

**Second playtest round, 25 October 2026.** Runs alone. Reserved: C220–C229, script GUIDs b0c00190–b0c0019f, asset
GUIDs b0c10150–b0c1015f.

Read `Docs/TASKS/README.md` (executor rules, report template), `Docs/TECH_PLAN.md` §12 (T07 C100–C105, T12
C150–C152, T15 C180–C183, F2 C204), and `Docs/GDD/02.1-parcel-properties-marking.md` («Физический штамп», «Выбор
слота», «Исправление печати») and `Docs/GDD/02.2-parcel-visuals.md` («Пользовательские печати»).

## 1. The stamp is redesigned — the user's decision

In play the drawings on the drum cannot be seen: the drum sits inside the stamp's body, and no close-look angle shows
it (F2 tried, C204). **The new shape, decided by the user:** the stamp looks like **a pistol with no hammer and no
trigger**. The **drawings are on the rear end of the pistol — where a real pistol's hammer is**, facing the person
holding it. Concretely:

- A grip angled down and back, a slide/body forward of it; no trigger, no trigger guard, no hammer. A price-label
  applicator is a fair reference.
- **The printing pad is at the muzzle end** (the front, where the barrel would be): that is the face that meets a box.
- **The drum sits at the rear top**, its axis across the gun (left–right), so one slot at a time faces backward and up,
  toward the eye of the person holding it. The selected drawing is on that face, clearly visible, nothing in front of
  it. Rolling the drum turns it about that axis.
- Keep it procedural: `Visual/ToolKit.Stamp(parent, theme, ink, slots, out drum)` — same signature if you can, so
  `SharedTool` (the pegboard home, `ConfigureDrum`, `ShowSlot`) and the desk holder copy (`ToolRackBuilder`
  `BuildStampHolder`, `StampHolder`) keep working; update them where the geometry needs it (the drum's axis,
  `ShowSlot`'s rotation axis, the holder's seat).
- **The drawings on the drum** come from `StampSlots` (the same textures the prints use). Make sure each drum face
  carries its slot's drawing, readable the right way up when that face is selected.

## 2. Held and close-look poses follow the new shape

`DepotGreyboxConfig.heldPoses`, Stamp row (T07 C100; F2 C204 set `inspectAngles` (−140, 0, 0) for the old model —
redo it): in the carry pose the stamp is held like a pistol, pointing forward and slightly down, and the selected
drawing on the rear is visible; in the close look (ПКМ) the rear face with the drum turns toward the camera, large,
while vertical mouse rolls the drum (T07). Remote players see it held like a pistol in the avatar's hand.

Applying a print (ЛКМ on a box face) is unchanged: the print lands where the aim is; the pad being at the muzzle is
visual.

## 3. Smudges must be visible

The user: «разводы нужно чтобы были более яркие». `Visual/StampSlots.Smudge()` builds the wiped-print stain with an
alpha that peaks at 0.12 — barely visible on cardboard. GDD §02.2: «неровный грязноватый развод, немного темнее
текущего цвета картона, но значительно светлее мокрого состояния». Make it clearly visible — a dirty, uneven stain,
noticeably darker than the cardboard, still much lighter than a wet box — and put its strength (and colour, if you
separate it from the ink) in `VisualTheme` so it can be tuned in the inspector without code. Check it on all three
cardboard tints and on a wet box.

## Files you own

`Visual/ToolKit.cs` (the stamp only), `Visual/StampSlots.cs`, `Data/VisualTheme.cs` +
`Content/Config/VisualTheme.asset`, `Gameplay/SharedTool.cs` (stamp home, drum, desk holder only),
`Gameplay/StampEditor.cs` (`StampHolder` only, if the seat changes), `Data/DepotGreyboxConfig.cs` + `.asset`
(the Stamp `heldPoses` row only), `Gameplay/ParcelView.cs` (only if the smudge needs it).

## Tell the user to test

Take the stamp from the pegboard: it looks like a pistol, the current drawing visible on its rear. Hold ПКМ and roll:
each drawing shows clearly, the right way up. Stamp a box from the front. Seat it in the desk holder and open the
tablet: it still works. Wipe a print with the rag: a visible dirty smudge remains, on every cardboard tint.
