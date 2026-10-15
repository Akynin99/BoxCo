# T02 — Box states as independent flags

**Depends on:** T01. **Runs alongside:** T13. **Size:** M.

## Why

GDD §02 «Состояния»: «Мокрая», «мятая» и «вскрытая» — независимые признаки. A box can be wet and crushed
at once; «целая» is not a stored state but the absence of all three. §02.2 gives "wet and crushed" its own
look (crushed shape, wet material). Today `Parcel` replicates one `ParcelCondition` byte
(`Intact, Damp, Crushed, Opened`, `Data/ParcelEnums.cs`), so a crushed box that gets wet stops being crushed.

Read: `Docs/GDD/02-parcel.md` («Состояния»), `Docs/GDD/03-consequences-spoilage.md`,
`Docs/GDD/02.2-parcel-visuals.md` («Состояния коробки» — for what the view must be able to express later).

## What to build

1. Replace the single condition with three replicated flags on `Parcel`: `Wet`, `Crushed`, `Opened`
   (a bit mask in one `SyncVar<byte>` is fine and keeps the wire small). Derived properties:
   `IsSpoiled => Wet || Crushed`, `IsIntact => !Wet && !Crushed && !Opened`.
2. Every writer sets or clears one flag instead of assigning a condition: the night pass
   (`GameSession.ServerRunTheNight` — wetting sets `Wet`, crushing sets `Crushed`, neither clears the
   other), throwing a fragile box (crushed — keep today's mapping), the fitting room (`ServerOpen` sets
   `Opened`), restoration (`ServerRestore` clears `Wet` and `Crushed`; §02 draft: opened is not mended by a
   kit), puddles soaking boxes.
3. Every reader asks for the flag it means: `StorageSurface` intact-only checks (truck bed), the utiliser
   (accepts spoiled), `PackingBench`, the customer hand-over (spoiled → reputation), the HUD status line,
   `ShowcaseBootstrap`.
4. `ParcelView`: keep today's look per flag, combined — crushed deformation with the wet tint when both are
   set. The proper look is T12; this task only must not lose information.
5. HUD `Status()` names all applicable flags («промокла и помята — …»).

## Out of scope

New visuals (T12); cascade rule changes (T03); restoration redesign (§02/§03 say do not develop).

## Files you own

`Data/ParcelEnums.cs`, `Gameplay/Parcel.cs`, `ParcelView.cs`, `GameSession.cs` (condition writes/reads only),
`StorageSurface.cs` (intact check only), `PackingBench.cs`, `Puddle*.cs` if it writes a condition,
`ShowcaseBootstrap.cs`, `UI/InteractionHud.cs` (status only).

## Acceptance

`grep ParcelCondition` returns nothing (or only an obsolete-free helper you justify); `Tools/check.py` clean.

## Tell the user to test

Leave a cold box on a heavy-crushed stack overnight: the next morning a box can be crushed and wet at once,
the HUD says both, the kit on the bench mends both, the truck bed refuses it until mended, the utiliser
takes it.
