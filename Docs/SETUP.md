# Project setup

Unity **6000.3.19f1**. Open the project, then complete the manual steps below — they need the Unity account
and the Package Manager UI, so they cannot be scripted.

## 1. Networking stack (milestone M0, risk R7)

Install in this order. All three are free.

| Package | Where from | Installed version |
|---|---|---|
| Multiplayer Play Mode | Package Manager → Unity Registry → "Multiplayer Play Mode" | _fill in_ |
| Steamworks.NET | https://github.com/rlabrecque/Steamworks.NET — `.unitypackage` from Releases, or Package Manager → Add package from git URL: `https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net` | _fill in_ |
| Fish-Networking | Asset Store (free) → Package Manager → My Assets → "Fish-Networking", or the `.unitypackage` from https://github.com/FirstGearGames/FishNet/releases | _fill in_ |
| FishySteamworks | https://github.com/FirstGearGames/FishySteamworks — import after both of the above | _fill in_ |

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
