# BOXCO — task pack for GDD v2.4 (15 October 2026)

This folder is the work order that turns the designer's v2.4 chapter set into code. Each `Txx-*.md` is a
self-contained brief for one executor chat. The orchestrator (the chat that wrote this pack) reviews every
report, merges decisions into `Docs/TECH_PLAN.md`, and decides what goes next.

## For the executor — read this first, every time

1. Read `CLAUDE.md` (working agreements), then your task file, then the GDD chapters it cites. Read
   `Docs/HANDOFF.md` §0 for working habits. Skim the code your task names before changing anything.
2. **Do not commit.** Propose a one-line commit message in the format from `CLAUDE.md`.
3. **Do not launch Unity, batchmode, builds or the game.** The user builds and playtests. Verify
   statically: `python Tools/check.py` must print `clean`.
4. **Stay inside your task's file list.** If you must touch a file outside it, say so in the report and why.
   Other tasks may be running on the files that are not yours.
5. **Do not edit `Docs/TECH_PLAN.md`, `Docs/HANDOFF.md` or other task files.** Write your decisions in the
   report instead; the orchestrator merges them. This is what lets tasks run without stepping on each other.
6. **Do not invent design rules.** Where the GDD is silent, pick the smallest placeholder that keeps the game
   playable, number it from your reserved C-range, and list it in the report.
7. Use only the IDs reserved for your task (below) for new `.meta` GUIDs and C-numbers.
8. Code, comments and identifiers in English; player-visible text in Russian; any `.cs` containing
   Cyrillic must be saved with a UTF-8 BOM. Hand-written `.asset` YAML must keep field parity with its
   C# class — `Tools/check.py` checks `BalanceConfig`, `DepotGreyboxConfig`, `AudioConfig`,
   `CustomerLinesConfig`.
9. Keep the two doors working: Play in `Depot` without the menu, Play in `Boot` through the menu.

### Report format (paste this back to the orchestrator chat)

```
## Report — Txx
Status: done | partial | blocked
Summary: 3-6 lines, what the player now sees and does differently.
Files changed: list (mark new files).
Decisions (C-numbers from my range): Cnn — the question, the placeholder, why.
Deviations from the brief: anything done differently and why.
Risks / what I could not verify statically: list.
What the user should test in Play mode: numbered steps with the expected result.
Commit message: type(scope): ...
```

## ID allocation

| Task | C-numbers | Script GUIDs (`.cs.meta`) | Asset GUIDs | Folder GUIDs |
|---|---|---|---|---|
| T01 | C40–C49 | b0c00070–b0c0007f | b0c10030–b0c1003f | b0c30020–b0c30021 |
| T02 | C50–C59 | b0c00080–b0c0008f | b0c10040–b0c1004f | b0c30022–b0c30023 |
| T03 | C60–C69 | b0c00090–b0c0009f | b0c10050–b0c1005f | b0c30024–b0c30025 |
| T04 | C70–C79 | b0c000a0–b0c000af | b0c10060–b0c1006f | b0c30026–b0c30027 |
| T05 | C80–C89 | b0c000b0–b0c000bf | b0c10070–b0c1007f | b0c30028–b0c30029 |
| T06 | C90–C99 | b0c000c0–b0c000cf | b0c10080–b0c1008f | b0c3002a–b0c3002b |
| T07 | C100–C109 | b0c000d0–b0c000df | b0c10090–b0c1009f | b0c3002c–b0c3002d |
| T08 | C110–C119 | b0c000e0–b0c000ef | b0c100a0–b0c100af | b0c3002e–b0c3002f |
| T09 | C120–C129 | b0c000f0–b0c000ff | b0c100b0–b0c100bf | b0c30030–b0c30031 |
| T10 | C130–C139 | b0c00100–b0c0010f | b0c100c0–b0c100cf | b0c30032–b0c30033 |
| T11 | C140–C149 | b0c00110–b0c0011f | b0c100d0–b0c100df | b0c30034–b0c30035 |
| T12 | C150–C159 | b0c00120–b0c0012f | b0c100e0–b0c100ef | b0c30036–b0c30037 |
| T13 | C160–C169 | b0c00130–b0c0013f | b0c100f0–b0c100ff | b0c30038–b0c30039 |
| T14 | C170–C179 | b0c00140–b0c0014f | b0c10100–b0c1010f | b0c3003a–b0c3003b |
| T15 | C180–C189 | b0c00150–b0c0015f | b0c10110–b0c1011f | b0c3003c–b0c3003d |

GUIDs are 32 hex digits: the 8 above followed by 24 zeros.

## Status — 17 October 2026

All fifteen briefs are done and merged or merging (see `Docs/TECH_PLAN.md` §12 for every decision, C40–C183).
**None of it has been played yet.** The next work is the first play-through and the fixes it produces, then the
debts listed at the end of this file.

## The tasks

| # | Task | GDD | Depends on | Size |
|---|---|---|---|---|
| T01 | [The parcel is a shape: six forms, 10 cm grid](T01-parcel-shapes.md) | §02, §06 | — | XL |
| T02 | [Box states as independent flags](T02-state-flags.md) | §02 | T01 | M |
| T03 | [Night rules v2.4](T03-night-rules.md) | §03 | T02 | M |
| T04 | [Recipient name instead of code and zones](T04-recipient-identity.md) | §02.1, §02.2 | T02 | L |
| T05 | [Placement v2: floor, Q tap, ghost, rotation, 1.70 m](T05-placement-v2.md) | §10, §06 | T04 | L |
| T06 | [Camera as a head; player metric 1.8 / 1.70](T06-camera-head.md) | §10, §06 | — | M |
| T07 | [Held items and inspect](T07-held-items-inspect.md) | §10 | T05, T06 | L |
| T08 | [Pallet v2: surface, persistence, skip, truck](T08-pallet-v2.md) | §10.1, §04 | T05, T13 | L |
| T09 | [Driving the jack](T09-jack-driving.md) | §10.2, §10.1 | T06, T08 | XL |
| T10 | [Pallet-mounted scales and rubbish bin](T10-pallet-equipment.md) | prototype scene §5.3, §6 | T09 | M |
| T11 | [Scanner v2 conveyor; one box on the scales](T11-scanner-v2.md) | §02.1, §02.2 | T04, T05, T13 | L |
| T12 | [The parcel's look](T12-parcel-visuals.md) | §02.2 | T02, T04 | L |
| T13 | [Prototype scene layout](T13-scene-layout.md) | prototype scene | T01 | XL |
| T14 | [Client zone: queue of two and waiting chairs](T14-client-zone.md) | prototype scene §5.2 | T13, T03 | M |
| T15 | [Stamp polish: ink, editor tab, pencil, drum](T15-stamp-polish.md) | §02.1, §02.2 | T07, T12 | S |

### Recommended order

Two tasks may run at the same time only if their file lists do not overlap. `GameSession.cs`,
`Parcel.cs`, `BalanceConfig` and `DepotGreyboxConfig` are the hot spots; everything touching them is
sequential. The safe plan:

```
Wave 1   T01  ║ T06
Wave 2   T02  ║ T13
Wave 3   T03
Wave 4   T04
Wave 5   T05  ║ T12
Wave 6   T07  ║ T14
Wave 7   T08  ║ T11
Wave 8   T09
Wave 9   T10  ║ T15
```

**Parallel tasks run in separate git worktrees** (one branch each, e.g. `git worktree add ../boxco-t06 -b
t06`), and are merged into `master` in table order once both reports are in. Two tasks in one wave may still
touch the same file in different places (`GameSession.cs`, the config assets); a branch per task turns that
into an ordinary merge instead of two chats overwriting each other's edits. Sequential tasks just work on
`master`.

After every wave the user plays a day before the next wave starts: the pack changes the game's
foundations, and a bug found after one wave costs a fraction of one found after three.

## Questions for the designer — answered 15 October 2026

The answers below are decisions, not placeholders. Executors follow them as written.

- **Q1 → T04 — ANSWERED: yes.** **How does a client say which box is theirs?** §02.2 removes codes and labels from the box;
  §02.1 makes the scanner print the recipient's name; §02's search features are still «не брать в
  разработку». Placeholder in T04: the client says their name, the name appears on the box only after
  scanning, and zones/codes go away (the scene starts with one shelf). **Decided as proposed.**
- **Q2 → T08/T09 — ANSWERED: no.** **Can a pallet with boxes on it be set down?** §10.1 says the jack cannot be freed while
  a box remains on the pallet, yet also lets a pallet be "left closed or half-unpacked". Placeholder: the
  forks cannot be lowered with boxes on the pallet, so an unfinished pallet stays on the jack, and the
  next evening's pallet waits in the truck until the jack is free (which §10.1 also says). **Decided.**
- **Q3 → T08 — ANSWERED: as proposed.** **When does outbound get loaded if the truck leaves as soon as the pallet is out?** §10.1/§04
  say it leaves by itself; §99 still asks the order of unloading and loading. Placeholder: the truck
  leaves by itself only when there is no outbound waiting; otherwise the red button stays (today's C35).
  **Decided.**
- **Q4 → T13 — ANSWERED: the car goes.** **Does the mail car stay?** The crew currently arrive on day one aboard a mail car docked at
  the hall's east wall (M4.5); the prototype scene has no car and no east door. Placeholder: drop the car,
  the crew spawn in the staff room, the waiting-room lobby stays a lobby. **Decided.**
- **Q5 (no task blocked).** Restoration is «не брать в разработку» in §02/§03, but the packing bench
  and kits work today. Kept as is; the scene's «стол для починки» is that bench.

## First playtest

Fixes from the first playtest are `F1-surfaces.md`, `F2-hands-and-camera.md`, `F3-world-and-tools.md`
(reserved C190–C219). Decisions in `Docs/TECH_PLAN.md` §12. Next fix batches take C220 onward, scripts b0c00190
onward, assets b0c10150 onward.

## Debts left by the pack (candidates for the next round)

- **Jack view (T09):** with §10.2's starting coefficients the handle and its arrows are probably below the frame;
  tune `jackCameraRaise`, `jackCameraBack` and the work pitch, and report the numbers to the designer.
- **First-person hands** on the jack's handle (§10.2) — no first-person arm model exists.
- **Stamp in the desk holder is local (T15, C180):** others see it in the drawer's hand; the drawer's hands count as full.
- **QR material cache keyed by network id** grows for the whole session (T12).
- Small leftovers: unused `Parcel.SetHandRotation`, `DepotGreyboxConfig.jackHandOffset` / `jackForkOffset`; a stale jack
  comment in `ParcelCarrier`; old ambience points in `Depot.unity` (one in the client zone); a train comment in `Sfx.cs`;
  a box released next to a wall can appear inside it (T07); the jack steps onto the truck bed instantly (T09).

## Not in this pack, and why

- Restoration redesign, client archetypes and replies, the garage sale, world events beyond the news board,
  jack upgrades (§99 says the prototype has only the manual jack), the economy numbers — each is either
  marked «не брать в разработку» or not written yet.
- Equipment damage from puddles (§03) — "получает последствие" with no consequence defined.
