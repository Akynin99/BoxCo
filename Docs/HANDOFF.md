# BOXCO — handoff for the next pass

Written 17 September 2026 at the end of M9.2, for whoever (or whatever) picks the project up next.
`Docs/TECH_PLAN.md` is still the plan of record — its milestone table (§4) and the ambiguity list
(§6, B1–B14, C1–C28) are the truth about what was decided and why. This file is the shorter thing:
**what is left, in what order, and enough of the code's shape to start each item without a day of
reading.** Where the two disagree, TECH_PLAN wins and this file is stale.

> **15 October 2026: the current work order is `Docs/TASKS/`** (GDD v2.4, tasks T01–T15 with order,
> dependencies and designer questions). The sections below describe the state before it and stay useful as
> background; where they disagree with a task brief, the brief wins.

Read `CLAUDE.md` first. The rules that bite most often, restated in one line each:

- Never commit. Propose the one-line message (`type(scope): what changed`, scopes in CLAUDE.md).
- Code, comments and identifiers in English; talk to the user in Russian; player-visible text in
  Russian; any `.cs` with Cyrillic **must** start with a UTF-8 BOM.
- The GDD is a draft: do not invent rules. Pick a placeholder, write it down as the next
  C-number in TECH_PLAN §6, move on.
- The host is the only writer. Client → `Request…` → `[ServerRpc(RequireOwnership = false)]`
  → host validates → SyncVar/SyncList mutation → every machine derives presentation. Refusals go
  back as `NetworkPlayer.Notice(text)` (`Notify(clientId, text)` inside the session).
- No timers that end a phase. No randomness that produces a penalty.
- Balance numbers live in `BalanceConfig`, layout numbers in `DepotGreyboxConfig`, sounds in
  `AudioConfig` — and every public field there must also exist as a key in the matching
  `Assets/BoxCo/Content/Config/*.asset` (the YAML is hand-edited; `Tools/check.py` checks parity).

## 0. How the last nine stages were made (and why that matters now)

**Update, 17 Sep (end of M9.2 session).** A batchmode compile found two errors, both fixed: a
missing `using BoxCo.Net;` in `PlayerInteractor` (master had not compiled since M6.6a) and an ambiguous
`Cursor` in `ShopScreen`. After that the project compiled, FishNet codegen passed, `UiCatalog.asset` was
regenerated with `shopScreen`, and one development player build succeeded. Nothing has been *played*.
**Do not launch Unity or builds yourself** — the user builds and playtests; edit files and run
`python Tools/check.py` only.

Everything from M6.5 through M9.2 — nine stages, ~30 files — was written and checked **only
statically**: bracket balance, BOM, `.meta` coverage, GUID uniqueness, config field parity,
numeric checks of geometry, then compiled once (above). **Nothing since M6.5 has been played.**
The user does that pass (§1); fix what they report.

Working habits that carried the work, worth keeping:

- Edits were done with small Python scripts (read → assert anchor present → replace → write,
  adding the BOM when the file has Cyrillic; normalise CRLF→LF on read because git autocrlf
  rewrites files). `Tools/check.py` is the verification pass; run it after every change.
- Hand-authored assets use fixed GUIDs: scripts `b0c000NN…`, assets `b0c100NN…`, folders
  `b0c300NN…`. Next free: script `b0c0006b`, asset `b0c1002c`, folder `b0c30016`.
- New scene objects are never authored in the scene: `DepotGreyboxBuilder.Build` assembles the
  depot from config at load, and anything that depends on replicated state is a **keeper** —
  `PalletKeeper`, `PuddleKeeper`, `RubbishKeeper`, `EquipmentKeeper` — that reconciles local
  objects to a replicated record list every frame. That is also how late join works for free.
- Content the designer might add is data (`ShopEntry[]` in the balance config, `AudioConfig`
  slots). Content lists as assets (`DefinitionRegistry` used to carry them) were slimmed away in
  M5 and come back only when a list is actually needed (M10 events are the first candidate).

## 1. FIRST: the verification pass (done by the user)

**Goal.** Depot scene runs; two instances play a full day; a player build boots and runs the same.
Fix what breaks; nothing new until this is green.

**Order.**

1. Open the project. Expect a compile pass over the new files (`Equipment.cs`, `FurnitureMover.cs`,
   `ShopLedger.cs`, `ShopScreen.cs`, `ShopEntry.cs`, `Rubbish.cs`, `IntakeStations.cs`,
   `StampEditor.cs`, `StampSlots.cs`, `StampPrint.cs`, `HandKit.cs`, `ThrowGauge.cs`,
   `FittingRoom.cs`, `SharedTool.cs`, `ToolKit.cs`). FishNet's codegen must accept the new
   SyncList structs (`PalletRecord`, `RubbishRecord`, `PuddleRecord`, `EquipmentRecord`,
   `StampPrint`) — plain fields of byte/ushort/int/float only, no properties with setters.
2. `UiCatalog.asset` already carries `shopScreen`; if menus are ever missing,
   **BOXCO > Rebuild UI Catalog**.
3. **Press Play in `Depot`** (host-if-you-can path; must never need the main menu). Watch the
   console for `[BOXCO]` errors. Then Multiplayer Play Mode with a second virtual player.
4. **Press Play in `Boot`**: main menu → create → waiting room → shift.
5. **Player build.** `Resources/GreyboxBase.mat` is what pulls URP Lit in; anything magenta in the
   build means a material was made without `GreyboxMaterials`/`MaterialKit` (which clone from it).

**What to exercise, by stage, and where it is most likely to be wrong.**

| Stage | Exercise | Likely breakage |
|---|---|---|
| M6.5 night rules | leave a cold box on a shelf, a heavy box on a tower; press «Открыться»; check damp cascade one layer per night, puddle the same night, crush ≤ `heavyCrushLayers` | `GameSession.ServerRunTheNight` four passes; `Parcel.RestsOnParcel`/`CrushDepth` |
| M8.1 metric & throw | walk speeds (2.5 / 2.0 with L), reach 1.8, Q hold charges with a bar on the box, release throws, ЛКМ cancels | `ParcelCarrier.BeginCharge/ReleaseCharge`, `ThrowGauge`, `HandKit` arm only while carrying |
| M8.2 instruments | put a box on the scanner (screen shows snowflake / cracked glass), on the scales (needle) | `Scanner`, `Scales` in `IntakeStations.cs`; scales are now keeper-built (`IntakeBuilder.BuildScales`) |
| M8.3 hand states | take the mop from the bracket, try to pick a box (refused), put the mop back; two players cannot hold one tool | `_toolHolders` SyncList on the session; `ToolBelt`; `SharedTool.ConfigureGrounded` for the jack |
| M8.4/8.5 stamp | tablet on the base desk → editor (own camera, ЛКМ draw, ПКМ erase, tab publishes); take the stamp, ПКМ rolls the drum, ЛКМ prints on the aimed face; rag wipes | `StampEditor.Open/Close` camera swap; `StampSlots` textures; `Parcel._prints`; late joiner replay via `OnSpawnServer` |
| M7.1 fitting | serve a client, they walk into a cabin, door shuts, sound, they come out and keep or leave the box on the counter | `Customer.FitStep`, `FittingRooms` registry (now keyed by `cabin.Index`, filled by the keeper) |
| M6.6a/b pallet & film | evening: pallet rides in on the bed; jack from its bracket; lift, roll, drop where floor is free; knife cuts film; film heap → bin; dispatch refused while pallet on bed | `PalletKeeper.Place` parenting to bed anchor / jack; `RefreshBedLock`; `RubbishKeeper` |
| M9.1 shop | at night, ledger on the base desk → screen; buy a kit (bench shelf gains one), buy a rack (appears at zone spot), fridge/scales gated by progress; no cold cargo before a fridge | `EquipmentKeeper.Update` builds from `_equipment`; `GameSession.CanBuy/ServerRequestBuy`; `ShopScreen.BuildUi` |
| M9.2 rearranging | at night aim at a rack's upright → ghost follows the aim, ПКМ turns, ЛКМ places, boxes ride along; refused into walls | `FurnitureMover.Tick`, `EquipmentKeeper.IsFloorFree`, `PlayerInteractor.Update` early-out |

**Known soft spots to look at first.**

- `EquipmentKeeper` builds racks/fridge/scales/cabins on its first `Update` after the session's
  list arrives; `GameSession.OnStartServer` resolves `_bed` from `SurfaceRegistry` immediately —
  the bed is still greybox-built, so that is fine, but any *new* code that resolves a keeper-built
  surface at start-up will get null. Parcels already retry (`_placementPending`).
- Offline (no NetworkManager): the keeper seeds the starting set itself. Sample parcels use
  `startingRacks` zones.
- `SurfaceRegistry` never forgets a destroyed surface; nothing destroys equipment yet, so it is
  harmless until selling/removing exists.
- `FittingRoomBuilder.CabinSpot` is only a fallback now; customers path to `cabin.Inside`.
- `FurnitureMover` clones meshes via `Matrix4x4.GetPosition()` (Unity ≥ 2021.2 — fine on 6000.3).
- The zone floor paint (`DepotGreyboxBuilder.BuildFloorMarkings`) still paints all four zones
  even when only two racks exist. Cosmetic.
- `ShopScreen` disables `InteractionHud`, so a host refusal (`Notice`) is not visible while the
  ledger is open; the client-side `CanBuy` mirrors the host so buttons are disabled instead.

## 2. M7 — the window, the rest

GDD §05 is "проработано частично": the fork, the fitting room and the refusal exist in code; what
is left is the texture around them. C18 decided странные клиенты do **not** exist (a wrong box
never hands over — the code check is physical). C19: returns and shipments are in the demo.

What exists: `Customer.cs` (queue slot, `WantedCode()`, `RequestRefuse`, bringer returns via
`Undropped`/`Dropped`, `FitStep`), `GameSession.UpdateCustomers / ServerBeginFitting /
ServerFinishFitting / ServerSetOutbound`, prompts in `Customer.TryGetPrompt`, the HUD parcel card
in `InteractionHud`.

Sub-items, each its own stage and commit:

**M7.2 — how the code is spoken (C8). ✅ Done — see C29; `Customer.SpokenLine` + `UI/SpeechBubbles.cs`.** Today the prompt says «Ждёт АД-0123». §02 doubts the code
is needed at all; §05 lists "голосом, текстовой репликой или через интерфейс" as open. Do not
resolve the doubt — keep codes, but make the delivery a *line* rather than a prompt: a speech
bubble/label over the customer (world-space, built by a kit like `StationKit`) that shows the code
while they are at the window, plus a HUD line. Keep the E-refuse prompt. Record the placeholder as
C29.

**M7.3 — replies. ✅ Done — see C30; `CustomerLinesConfig`, `Customer.ServerSay/SpokenLine`.** §05: "Формат, объём и тон реплик — не проработано". Build the *pipe*, not the
content: a `ReplyLine` table as data (start with `string[]` arrays in a new `CustomerLinesConfig`
ScriptableObject in `Content/Config`, wired into `DefinitionRegistry` like the other configs), keyed
by moment — arrived, got the box, kept it, left it on the counter, refused, spoiled handed over.
Chosen by a seeded index on the host and sent as a byte so every machine shows the same line.
Shown in the bubble from M7.2. Two or three placeholder lines per moment, in Russian, flagged as
placeholders (C30). Rule 2 of CLAUDE.md: the designer adds lines without a programmer.

**M7.4 — the pre-handover state check. ⏸ Not built — see C31: §02.1 makes condition visible without instruments and §99 asks whether a tool is needed; the plan below was a guess and contradicts §02.1.** §05's fork has «Целая?» before handing over and lists
the instrument as open: "журнал, сканер или индикатор". Today the crew can see damp/crushed on the
box itself (M6) and hidden properties on the scanner (M8.2). Placeholder: the scanner already
answers — extend its screen to show the box's *condition* (a drop icon for damp, a crack for
crushed) so the check is "put it on the scanner before the counter". No new object. C31. §05 also
says this blocks the returns system — note only.

**M7.5 — a client's own shipment by progression. ✅ Done — see C32. The stamp-before-loading idea below was dropped: «оформить» is not defined, so no step was invented.** §05 third request type: «Отправление —
принять личную посылку клиента, оформить и положить в исходящее — открывается по прогрессии».
Bringers with returns already exist (`plan.Bringer`, `BringCount`, `Undropped` specs with
`Outbound = true`). A shipment is the same flow with one difference: the box is *new* (no owner
day, no zone), and "оформить" is a step — placeholder: it must be stamped once (`StampPrint` count
≥ 1) before the bed accepts it, which gives the stamp a job. Gate it on progress: a new balance
field `shipmentsUnlockProgress`, and `PlanTomorrow` starts rolling shipment bringers past it.
Money for outbound is C3 (blank in §07) — leave `shippedPayPerParcel`. Record as C32.

Not to build: archetypes, memory of clients, скандалящие клиенты, easter-egg storylines (§05 "не
проработано", §09 says post-demo).

## 3. M10 — the world

GDD §09 is a stub; §01 says the morning shows "новости мира, события и изменившиеся условия"; §07
wants a full svodka. Only the parts that have a shape are worth building now.

What exists: `ShiftPhase.Morning` (auto-ends after a beat), `ShiftReport` + `ShiftEvent` log,
the svodka screen (`InteractionHud.BuildReport/BuildBlame`, with «Закуплено» since M9.1), the
daylight rig, the skylight. No news, no events.

**M10.1 — the news board. ✅ Done — see C33; `WorldEventDefinition`, `NewsBoard`, `GameSession.PickNews`.** A world-space board on the hall wall (built by the greybox from config
offsets like the mop bracket) that shows one headline in the morning; also on the HUD banner.
Data: `WorldEventDefinition` ScriptableObjects (`id`, headline, body, one *flag* — §09: "текст и
один системный флаг"), listed in a `WorldEventCatalog` asset in `Resources` or on the registry.
The host picks tomorrow's event at `CloseDay` (seeded; **never** an event that is a penalty by
itself — the second design law), replicates its index in a SyncVar, and the flag is read where it
applies. Two placeholder events from §09's examples: «рядом открылся конкурент» (fewer clients
tomorrow: multiply `ManifestSize`) and a neutral one (a quiet day). No sabotage box — §09 asks
whether a random breakage may break the attentive-player principle; that is the designer's call.

**M10.2 — the svodka, full spec.** Blocked on §07 ("Отображение прогресса — не проработано"). The
screen already lists every money line and both meters; what is missing is only what the designer
has not written. Do nothing until then.

**M10.3 — the garage sale poster.** §04/§09: a world event, every few days, where buyout-owned
spoiled boxes (they are ours after `penaltySpoiled`) can be sold. The mechanic is post-demo; the
*poster* is a morning news item from M10.1 with a flag the utiliser reads (pays more that day).
Build only if M10.1 exists and there is time.

## 4. Blocked on the GDD — do not start

- **M9.3 — expanding the premises** (C27). The hall is one config rectangle; growth is a greybox
  rebuild, not a record. Wait for §09 to say what a bigger point looks like.
- **Economy numbers** (C25, C3). Prices, thresholds and commissions are placeholders in
  `BalanceConfig.shop` / `commissionBySize` / `shippedPayPerParcel`. The designer owns §07.
- **§06 storage space** is blank (C21) — being rewritten. Nothing to do.
- **The code question** (C8) — see M7.2; keep codes until §02 decides.

## 5. M4 (floating) — people

Steam, four players, an audio re-test. Needs the build from §1 and more than one human.
`SessionLauncher` / `SessionIntent` / the invite screen are where Steam transport would attach;
FishNet's Tugboat is the transport today.

## 6. Debts that are not milestones

Small things noticed and left, in rough priority:

- No sounds for a purchase or a furniture set-down (`AudioConfig` slots + `Docs/AUDIO.md`).
- A purchase lands on its default spot even if something stands there (C28) — could refuse.
- `SurfaceRegistry` keeps ids of destroyed surfaces (matters once equipment can be sold).
- Zone floor paint for racks that do not exist.
- `CLAUDE.md` says "Current milestone: M5" — stale; this file is the pointer now.
- The three configs are edited as YAML by hand; a small editor script that re-serialises them
  after a field rename would remove the parity risk entirely.

## 7. The other branch

Branch `gift :D` carries a separate personal feature (and a crouch on C/Ctrl) that is **not** on
`master` and must not be described in commit messages on either branch — the designer has no
repo access, and it stays that way. If it is ever merged, script GUIDs `b0c00055`–`b0c0005e` on
that branch collide with `master`'s `b0c00057`–`b0c00066` and must be renumbered first.
