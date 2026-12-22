# DrgGazeBridge

Deep Rock Galactic mod for Project Heimdall's second game profile, built as an
[RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) C++ mod. The stages and the
technical design are in section 3 of [docs/ROADMAP.md](../../docs/ROADMAP.md).

## Status

Stage D0 (version 0.2.0). The mod sends to Heimdall over UDP localhost
(port 47322):

```jsonc
// every 500 ms; unreal: Unreal initialized, pc: local PlayerController found
{"k":"drg_heartbeat","v":1,"seq":42,"mod":"0.2.0","unreal":true,"pc":true}
// every frame while a local PlayerController exists (aim-path spike)
{"k":"drg_rot","v":1,"seq":43,"t_us":600869677962,"dt":0.00694,"pitch":-3.1,"yaw":83.68}
// on F7 / F8 (spike rotations)
{"k":"drg_spike","v":1,"seq":44,"t_us":600869677962,"event":"step","from_yaw":83.68,"to_yaw":93.68}
```

`t_us` is QueryPerformanceCounter time in microseconds, the same clock the
test tools use.

Spike hotkeys (in game): **F7** turns the view 10° right in one step, **F8**
turns it 45° right at most 180°/s, easing out near the target.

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
| `tools/aim-spike.ps1` | Aim-path spike: SendInput vs. mod rotation, measured on `drg_rot` |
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
