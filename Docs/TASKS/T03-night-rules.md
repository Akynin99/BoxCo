# T03 — Night rules v2.4: the cascade and the crush count

**Depends on:** T02. **Runs alone** (it lives in `GameSession.cs`). **Size:** M.

## Why

GDD §03 sharpened the night. Audit `GameSession.ServerRunTheNight` (four passes: puddles, cold → wet
source, seep one layer per night, puddle spawn) and the heavy-crush pass against the chapter, and fix what
differs. Read `Docs/GDD/03-consequences-spoilage.md` in full first; the rules below are a summary.

## The rules to hold (§03)

**Wet.**
1. A cold box outside the fridge becomes wet in the night it spoils, and **the same night** the layer it
   rests on directly gets wet.
2. **Any wet box is a source**, whatever made it wet.
3. At the start of each night, every box that was **already wet before this night's pass** wets the box
   directly under it. A box first wetted during this pass spreads only from next night. So at most one new
   layer per night, with the exception in rule 1.
4. Wetting never goes sideways between dry boxes. No depth limit.
5. Moving the original cold box does **not** stop the old stack: its wet boxes keep being sources; the cold
   box starts a separate cascade where it now stands.
6. When the wet bottom layer reaches a surface (floor, shelf, table, any support), a **1 m diameter puddle**
   appears on that surface the same night, and everything intact it touches gets wet that same night. Also
   when a cold box spoils standing directly on a surface, or a wet box stands on a surface with nothing under
   it.

**Crush.**
7. The first night a heavy box crushes every box it rests on directly; if it stays where it is, the second
   night one more layer down. Maximum two layers (`heavyCrushLayers`).
8. **Moving a heavy box onto fresh intact boxes restarts its two-layer count.** Taking it off stops further
   crushing in the old stack; already crushed boxes stay crushed.

With T01's shapes a box may rest on a box larger than itself and several boxes may rest on one: "the layer
under" is the one support, "the layer above" can be many.

## What to build

- Make each rule above true, with the minimum of new state. Rule 3 needs "was wet before tonight" — a
  snapshot taken at the start of the pass is enough; no extra replicated state. Rule 8 needs the crush count
  to belong to the heavy box *and its current support*: store the support's object id with the count on the
  host (it does not need to replicate) and reset when the support changes.
- Keep the night deterministic and host-only, as it is.

## Out of scope

Equipment damage from puddles (undefined in §03), puddle growth, fridge overload, shelf collapse (all listed
as "not approved").

## Files you own

`Gameplay/GameSession.cs` (night pass and helpers only), `Gameplay/Parcel.cs` (only if a crush field must
move; prefer host-side dictionaries in the session).

## Tell the user to test

Stack four boxes, put a cold one on top, leave it out: night 1 — cold + layer 2 wet; night 2 — layer 3;
night 3 — layer 4 and a puddle on the floor. Move the cold box to a fresh stack on night 2: the old stack
keeps going, a new cascade starts. Heavy box on a fresh stack two nights: two layers crushed; move it to
another fresh stack: the count starts again.
