# Project setup

Unity **6000.3.19f1**. Open the project, then complete the manual steps below — they need the Unity account
and the Package Manager UI, so they cannot be scripted.

## 1. Networking stack (milestone M0, risk R7)

Install in this order. All three are free.

Verified installed on 2026-08-09, Unity 6000.3.19f1:

| Package | Where from | Installed version |
|---|---|---|
| Multiplayer Play Mode | Package Manager → Unity Registry → "Multiplayer Play Mode" | **2.0.2** (UPM registry) |
| Steamworks.NET | Package Manager → Add package from git URL: `https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net` | **git, commit `ba71581f1ed7349e8d0f17ddc6f135dd3bc8a6a3`** (latest release line 2025.164.x, wrapping Steamworks SDK 1.64) |
| FishNet: Networking Evolved | Asset Store (free, publisher FirstGearGames, asset id 207815) → Package Manager → My Assets. Alternative: `.unitypackage` from https://github.com/FirstGearGames/FishNet/releases | **4.7.2**, in `Assets/FishNet` |
| FishySteamworks | https://github.com/FirstGearGames/FishySteamworks | **4.1.1**, in `Assets/FishNet/Plugins/FishySteamworks` |

Scripting define symbols the installers added for Standalone: `STEAMWORKS_NET;FISHNET;FISHNET_V4`. If these
ever disappear the whole stack stops compiling, and the cause is never obvious — check here first.

**The Steamworks.NET git URL carries no version tag.** That is acceptable only because
`Packages/packages-lock.json` records the resolved commit hash and is committed: the exact revision is
reproducible as long as that file survives. If the lock file is ever deleted, or someone hits "Update" in the
Package Manager, the project silently jumps to whatever `main` is that day. To harden it, append a release tag
to the URL (`...steamworks.net#2025.164.1`) — the tags have no `v` prefix.

Two notes on FishNet:

- The store page lists "2021.3.45" as the original Unity version. That is the version the package was authored
  in, not a ceiling — the official compatibility page states Unity 6 LTS is fully supported with no known
  issues: https://fish-networking.gitbook.io/docs/overview/readme/features/unity-compatibility
- **Do not buy FishNet Pro** (a separate paid asset, id 287711). Pro adds client-side prediction and level of
  detail — precisely the two things this project decided not to use. The free package covers everything in
  the plan.

**Fill in the version column with what actually got installed and commit it.** A working combination of
FishNet, FishySteamworks and Steamworks.NET is a load-bearing fact about this project, and finding out three
weeks later which versions worked together is not something anyone should have to do twice.

### The check that matters on day one

After importing all four, the console must be clean. This is risk R7 from the plan: if the stack does not
compile on Unity 6000.3, the fix is to drop the project to Unity 6000.0 LTS, and that costs an hour now
versus a week later. Do not start milestone M1 before the console is green.

### Steam during development

Use Valve's test app id **480** (Spacewar) with friends-only lobbies until the real app id is bought. A
`steam_appid.txt` containing `480` next to the editor executable is the usual way; the file is gitignored on
purpose — nobody's local Steam configuration belongs in the repository.

## 2. Packages already in the project

URP 17.3, Input System 1.19 (with a project-wide `InputSystem_Actions` asset), AI Navigation 2.0.13,
Test Framework, TextMeshPro. Nothing in `Packages/manifest.json` was changed while scaffolding — the entries
above are added through the Package Manager so the resolved versions are the ones Unity actually picked.

## 3. Verifying the scaffold

Press Play in `Assets/BoxCo/Scenes/Boot.unity`. Expected:

- console line `[BOXCO] Content loaded: 3 parcel types, 4 destinations, 2 defects. Catalog <hash>.`
- the depot greybox: floor, four walls, a dock gate in the west wall, a serving window in the north wall,
  four coloured sorting pads and a red isolator pad
- three boxes of different sizes and tints resting on the floor
- WASD to walk, mouse to look, Shift to sprint, Space to jump, Escape to release the cursor

Changing a parcel's tint or size in `Assets/BoxCo/Content/Parcels/` and pressing Play again must change what
spawns, with no code touched. That is the content engine working.

**Then build it and run the build.** File → Build And Run, Windows standalone. The build must look the same as
play mode. It is worth the five minutes at the end of every milestone: play mode has access to assets a
player build does not ship, so a scene can look perfect in the editor and render magenta once built.
