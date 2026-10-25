# BOXCO — working agreements

Co-op parcel-pickup-point (ПВЗ) simulator. Unity 6000.3.19f1, URP. Design source: the GDD chapter set in
`Docs/GDD/` (v2.4 as of 15 October 2026; owned by the game designer). Engineering
plan: `Docs/TECH_PLAN.md`. Current work order: `Docs/TASKS/README.md`. What is left, in order, with enough of the code's shape to start each
item: `Docs/HANDOFF.md` — read it before choosing work. Static checks: `python Tools/check.py`.

Two design laws worth repeating because code keeps wanting to violate them: **no timers anywhere**
(phases end by event or button, never by countdown) and **no randomness that leads to a penalty**.

## Ground rules

- **Never commit.** Propose the commit message itself — just the one-line message, not a `git commit`
  command to run. The user commits. Format below.
- **All code comments and identifiers in English.** Conversation with the user is in Russian.
- A comment states a constraint the code cannot show. Not what the next line does.
- The GDD is a draft. Where it is silent, do not invent a rule — flag it and pick a documented placeholder.
  Open questions live in `Docs/TECH_PLAN.md` under "GDD ambiguities".

## Commits

`type(scope): what changed`, in English, lower case after the colon, imperative or plain descriptive.

Types: `feat`, `fix`, `chore`, `docs`, `refactor`, `perf`, `test`. `chore` and `docs` may drop the scope;
everything else should carry one.

**A scope is a system, not a folder.** Folders get renamed, systems outlive them. If no single scope fits, the
commit is doing two things — split it. That check is the main reason the scope is here at all, since a solo
project has no reviewer to catch a commit that quietly bundles two fixes.

| Scope | Covers |
|---|---|
| `data` | registry, configs, balance |
| `parcel` | parcel runtime state, factory, view, the label |
| `pallet` | the pallet, its layers, unwrapping |
| `carry` | interaction, carrying, throwing |
| `slots` | storage surfaces, cell grids, racks, snapping, stacking |
| `depot` | greybox, layout, scene assembly |
| `shift` | day phases, the vehicle, arrival and departure |
| `customers` | the day's client plan, queue, pickup window, fitting rooms |
| `damage` | box conditions, puddles, restoration (was `defects`) |
| `economy` | money, progress and reputation, the svodka |
| `shop` | purchases, equipment |
| `layout` | between-shift warehouse rebuilding (not CI builds) |
| `save` | persistence |
| `net` | networking, lobby, replication |
| `ai` | employee AI |
| `player` | the player's body, camera and head, movement, the avatar others see |
| `audio`, `ui`, `perf` | sound, interface, performance |

Say what actually broke or changed, not the area it happened in. `fix(net): scene reload registered the
listener twice, so purchases paid out twice` is worth writing down; `fix(net): fix bug` is not.

## Architecture rules that must not erode

1. **The host is the only writer of game state.** Clients send a request, the host validates and mutates,
   the change replicates. Never mutate shared state on a client.
2. **Content is data.** New parcel types, destinations, defects, prices and reveal lines are assets, never
   code. Anything a designer should be able to add must not need a programmer.
3. **No balance value is hardcoded.** Numbers live in `BalanceConfig`.
4. **A carried item has no networked physics.** Kinematic and parented to the hand; free physics only while
   falling, and that may stay local.
5. **A conveyor is not physics.** Parcels interpolate along a spline from an entry timestamp; the host owns
   the enter and exit events only.
6. **Warehouse state is a serialisable set of records.** "Which parcel occupies which cells" — the same
   records feed replication, late join and the save file.
7. **Storage is one concept, not several.** Every place a parcel can sit is a `StorageSurface` with a cell
   grid, including the top face of another parcel. Racks, the fridge, the pallet truck bed and the pickup
   counter differ by cell counts, never by code.
8. No DI containers, no ECS, no event bus, no host migration, no framework built for a hypothetical future.
   Every abstraction must earn its place by shortening the path to a networked playtest.

## Layout

```
Assets/BoxCo/
  Scripts/Core/       process wide services, scene flow
  Scripts/Data/       ScriptableObject definitions and the registry
  Scripts/Gameplay/   world behaviour
  Scripts/Net/        session control and ownership
  Scripts/Visual/     the VisualPrototypeKit: procedural meshes, materials, characters, vehicles,
                      environment - pure look, never colliders or game state
  Scripts/UI/         menus and hud, all UI Toolkit
  Prefabs/            networked prefabs (player, session, customer, parcel); everything else is data
  Content/            authored content assets (configs)
  Art/                authored art — the sky shader and its material; Art/Models: generated models that
                      replace procedural pieces, one folder per piece id (Docs/MODELS.md)
  UI/                 UXML screens, one USS, the theme — text files, edited like code
  Resources/          DefinitionRegistry, UiCatalog and GreyboxBase.mat — loaded by name at startup
  Scenes/             Boot (services and the main menu) and Depot (the mail car and the depot floor)
```

No assembly definitions on purpose: the project is small and a solo build, and `Editor/` folders already
keep editor code out of player builds. Add asmdefs only when compile times actually hurt.

## Conventions

- Namespaces mirror folders: `BoxCo.Core`, `BoxCo.Data`, `BoxCo.Gameplay`.
- Content definitions expose `[SerializeField] private` fields through read-only properties — they are a
  contract. Config assets (`BalanceConfig`, `DepotGreyboxConfig`) use plain public camelCase fields — they
  are a designer-facing blob of numbers.
- Every content asset has a stable lowercase `id`. Ids are for saves and designers; the network sends the
  registry index instead, which is derived from ordinally sorted ids so it never depends on inspector order.
- Log with the `[BOXCO]` prefix.
- **`AddComponent` runs `Awake` immediately.** When assembling an object from code, attach a component that
  reads its own siblings or children only after those exist. This has already caused two silent bugs: a
  parcel that found no rigidbody, and racks that reported no free space forever because the storage surface
  read its shelf before the shelf had been built.

## Editor vs build

Play mode is not proof. The editor has every shader, every asset and every reference loaded; a player build
only contains what something in the build actually points at.

- **Never `Shader.Find` or `Resources.Load` a shader at runtime.** Reference a material asset instead —
  `Assets/BoxCo/Resources/GreyboxBase.mat` is what pulls URP Lit into builds. A shader lookup that works in
  play mode and returns null in a player is the difference between a grey warehouse and a magenta one.
- Anything reached only by name at runtime must live under `Resources/`, and there should be very little of
  it: today just the definition registry and that one material.
- Make an actual build at the end of every milestone. The magenta greybox survived a full M0 review because
  nobody built it.

## Entering play mode

There are two doors and both must keep working.

**Press Play in `Depot`** to iterate. `GameContext` builds itself before the first scene loads, so the scene
runs on its own, and the launcher finds no session intent and falls back to "host if you can, join if you
cannot": the first instance hosts, every instance after it finds the port taken and joins. That needs no
per-instance setup, which matters because Multiplayer Play Mode virtual players read the same scene asset as
the editor — there is no such thing as a different inspector value for one of them, and none of them can
click through a menu. **This path must never require the main menu**, or two-player testing stops working.

**Press Play in `Boot`** to exercise what a player sees: main menu → create or join → waiting room → shift.

To iterate on carrying offline, disable the NetworkManager object — the depot then spawns its sample parcels
again. In a session it does not, because the shift decides what cargo exists: sample boxes would be scored as
if a truck had brought them.

## Interface

All of it is UI Toolkit; `OnGUI` appears nowhere and must not come back. Layout is UXML, style is USS, and
C# only decides what the text says.

- **Every colour lives in the `:root` block at the top of `BoxCo.uss`** and nowhere else. Adding one anywhere
  else quietly breaks the promise that the whole interface restyles from a dozen lines.
- Interactive rules carry `:enabled` alongside `:hover` or `:active`. Unity's default theme uses
  `.unity-button:hover:enabled`, and a weaker selector loses to it — that is how hover once turned buttons
  near-white and swallowed their labels.
- `PanelSettings` and `UiCatalog` are generated by `UiAssetBootstrap`, never hand-authored. If menus are
  missing, run **BOXCO > Rebuild UI Catalog**.
- Player-visible text is Russian (open question A31 decided the visible interface; real localisation is an
  M11 question). Any `.cs` carrying Cyrillic **must be saved with a UTF-8 BOM**, or the compiler may read it
  in the system codepage.
