# T15 — Stamp polish: the editor's details

**Depends on:** T07 (drum on inspect), T12 (ink look). **Runs alongside:** T10. **Size:** S.

## Why

GDD §02.1 «Физический штамп», «Редактор печатей», «Исправление печати» against what M8.4/M8.5 built
(`Gameplay/StampEditor.cs`, `BaseDesk`, `Visual/StampSlots.cs`, `ToolRackBuilder.BuildEditorRig`). Most of
it exists; this task closes the gaps. Read `Docs/GDD/02.1-parcel-properties-marking.md` from «Физический
штамп» to the end.

## What T12 left for you

`StampSlots` now draws black ink with gaps, blurs prints on wet boxes and leaves a smudge after wiping
(tech plan C150–C152). Do not redo the look; item 5 below is just a check.

T07 made the drum selection part of the general close look: ПКМ-hold with the stamp, vertical mouse rolls the
drum (tech plan C100–C105). Item 4 below is a check, not a build. Its pose rows (`heldPoses`) assume the
stamp's pad is +Y and the drum is on +Z — if the pencil/stamp models change, keep those consistent.

## Check and fix

1. **Inserting the stamp**: «Игрок приносит штамп к держателю, ЛКМ вставляет штамп в держатель и фиксирует
   барабан», then ЛКМ on the tablet. Today the tablet only checks the stamp is home — make inserting it an
   explicit ЛКМ on the holder if it is not already (with the stamp's new home on the wall panel after T13, the
   holder on the desk is where it goes to be edited; record how the two homes relate).
2. **The pencil** replaces the crosshair; ЛКМ held draws; **ПКМ held flips the pencil to its eraser** (the
   model turns over) and erases; release flips it back.
3. **The «Готово» tab** slides out a little when hovered; ЛКМ on it saves, rolls the drum up and returns the
   camera; Esc does the same. After leaving, the stamp stays assembled in the holder.
4. **Drum selection in the hands** is T07's inspect (ПКМ + vertical mouse) — verify it reads the slot on the
   tool itself with no screen menu.
5. **Wiping** with the rag leaves the smudge (look from T12).
6. One shared stamp for the whole crew (§02.1) — confirm nothing assumes more, even though the scene text says
   «штампы» on the panel.

## Files you own

`Gameplay/StampEditor.cs`, `SharedTool.cs` (editor rig / holder only), `Visual/ToolKit.cs` (pencil flip),
`Visual/StampSlots.cs` (only if T12 left something).

## Tell the user to test

Bring the stamp to the desk, insert it, open the tablet; draw, hold ПКМ to erase (the pencil turns over), hover
«Готово» (it slides out), click it; take the stamp, hold ПКМ and roll the drum to the new drawing; stamp a box.
