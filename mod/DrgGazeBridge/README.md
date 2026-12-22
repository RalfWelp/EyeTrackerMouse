# DrgGazeBridge

Deep Rock Galactic mod for Project Heimdall's second game profile, built as an
[RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) C++ mod. The stages and the
technical design are in section 3 of [docs/ROADMAP.md](../../docs/ROADMAP.md).

## Status

Stage D0: the mod only sends a heartbeat to Heimdall every 500 ms over UDP
localhost (port 47322):

```json
{"k":"drg_heartbeat","v":1,"seq":42,"mod":"0.1.0","unreal":true}
```

`unreal` turns `true` once UE4SS reports that Unreal is initialized.

Planned next: `drg_frame` / `drg_event` (camera, session, enemies on screen)
and the return channel `lock` / `release` / `heartbeat` on port 47323. The
verified DRG class names are in section 3.7 of the roadmap.

## Layout

| Path | Content |
|---|---|
| `CMakeLists.txt` | Workspace: RE-UE4SS plus the mod |
| `src/` | Mod source (`dllmain.cpp`) |
| `build.ps1` | Build and optional install into the game |
| `tools/listen-heartbeat.ps1` | Test receiver for the heartbeat |
| `RE-UE4SS/` | UE4SS source clone, **not in git** |
| `build/` | Build output, **not in git** |

## Build

Requirements:

- Visual Studio 2022 Build Tools with the C++ workload (brings CMake and Ninja)
- Rust, MSVC toolchain (`rustup`), needed by UE4SS itself
- GitHub access to the Unreal source: link your GitHub account to an Epic Games
  account and accept the invitation to the EpicGames organization. Without it
  the UE4SS submodule `deps/first/Unreal` (UEPseudo) cannot be cloned.

Clone RE-UE4SS at the **same version as the UE4SS installed in the game**
(currently v4.0.0). The submodules use SSH URLs; without an SSH key, redirect
them to HTTPS:

```powershell
cd mod\DrgGazeBridge
git clone --branch v4.0.0 https://github.com/UE4SS-RE/RE-UE4SS.git
cd RE-UE4SS
git -c url."https://github.com/".insteadOf="git@github.com:" submodule update --init --recursive
```

Build, then install (DRG must be closed):

```powershell
.\build.ps1
.\build.ps1 -Install
```

`-Install` copies the DLL to
`FSD\Binaries\Win64\ue4ss\Mods\DrgGazeBridge\dlls\main.dll` and adds
`DrgGazeBridge : 1` to `mods.txt`.

## Test

1. Start `tools\listen-heartbeat.ps1` (Heimdall's Game Bridge must not be
   listening on port 47322 at the same time).
2. Start DRG. The UE4SS console shows `[DrgGazeBridge] loaded`, and the
   listener prints one heartbeat every 500 ms.

## Usage rules

The aim lock changes gameplay. Use it solo or in multiplayer lobbies with
friends (as host or client), never in public lobbies with strangers. The mod
will refuse a lock where it can detect a public lobby and releases at once if
Heimdall's heartbeat stops. See section 3.8 of the roadmap.
