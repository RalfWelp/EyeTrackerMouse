# DrgGazeBridge

Deep Rock Galactic mod for Project Heimdall's second game profile, built as an
[RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) C++ mod. The stages and the
technical design are in section 3 of [docs/ROADMAP.md](../../docs/ROADMAP.md).

## Status

Stages D1 and D2 (version 0.5.0, passive bridge with visibility rays). The mod sends to Heimdall over UDP
localhost (port 47322):

```jsonc
// every 500 ms; unreal: Unreal initialized, pc: local PlayerController found
{"k":"drg_heartbeat","v":1,"seq":42,"mod":"0.5.0","unreal":true,"pc":true}
// about 60 Hz: game window client area, viewport, camera, session and the
// hostile, living pawns in front of the camera (at most 64 nearest, 150 m).
// aim and rect are virtual-screen pixels (window client origin + projection).
// The 8 nearest on-screen enemies also get five visibility rays from the camera
// (centre, top, bottom, left, right of the box; own dwarf and weapons ignored):
// vis is the free share, rays [x, y, free] the target points on screen, block /
// block_m the nearest blocker ("ActorClass:Component") and its distance, los_ue
// the engine's LineOfSightTo for comparison; los is vis > 0 for rayed enemies.
// ray_us: time the rays took in this frame.
{"k":"drg_frame","v":1,"seq":45,"t_us":600869677962,"ray_us":171,
 "win":{"x":0,"y":0,"w":2560,"h":1440,"scale":1.000},"vp":[2560,1440],
 "cam":{"pos":[120.0,-40.5,310.2],"rot":[-3.100,83.680,0.000],"fov":90.00},
 "session":{"mode":"solo","in_mission":true,"private":false,"map":"..."},
 "pawns":31,
 "enemies":[{"id":"e_1f2a3b4c","cls":"ENE_Spider_Grunt_C","alive":true,"los":true,
             "los_ue":false,"dist":812.5,"aim":[1310.2,700.4],"rect":[1270.0,640.0,80.0,120.0],
             "vis":0.60,"rays":[[1310.2,700.4,1],[1310.2,662.0,1],[1310.2,738.8,0],[1286.0,700.4,1],[1334.4,700.4,0]],
             "block":"DeepCSGSection:DeepMesh","block_m":6.10}]}
// damage and death come from polling each pawn's health component;
// mission_start / mission_end from map changes (Space Rig is no mission)
{"k":"drg_event","v":1,"seq":46,"t_us":600869677962,"type":"damage","target_id":"e_1f2a3b4c","amount":12.00,"health":30.00}
{"k":"drg_event","v":1,"seq":47,"t_us":600869677962,"type":"death","target_id":"e_1f2a3b4c"}
{"k":"drg_event","v":1,"seq":48,"t_us":600869677962,"type":"mission_start","map":"..."}
// shot: the clip of one of the local player's weapons dropped since the last
// frame (one event per shot for single-shot weapons, per frame for sprays)
{"k":"drg_event","v":1,"seq":49,"t_us":600869677962,"type":"shot","weapon":"WPN_Pistol_A_C","used":1,"clip":8,"ammo":96}
// every frame while a local PlayerController exists (aim-path spike)
{"k":"drg_rot","v":1,"seq":43,"t_us":600869677962,"dt":0.00694,"pitch":-3.1,"yaw":83.68}
// on F7 / F8 (spike rotations)
{"k":"drg_spike","v":1,"seq":44,"t_us":600869677962,"event":"step","from_yaw":83.68,"to_yaw":93.68}
```

`t_us` is QueryPerformanceCounter time in microseconds, the same clock the
test tools use.

Spike hotkeys (in game): **F7** turns the view 10° right in one step, **F8**
turns it 45° right at most 180°/s, easing out near the target.

Heimdall's Deep Rock Galactic profile receives these messages, shows the
enemies in its debug overlay (green with, gray without line of sight), draws
the ray points of the 3 nearest enemies (green free, red blocked) with a label,
and records frames and events.

Planned next: the return channel `lock` / `release` / `heartbeat` on port
47323. The verified DRG class names are in section 3.7 of the roadmap.

## Layout

| Path | Content |
|---|---|
| `CMakeLists.txt` | Workspace: RE-UE4SS plus the mod |
| `src/` | Mod source: `dllmain.cpp` (heartbeat, hooks, spike), `FrameSource.hpp` (`drg_frame`, `drg_event`), `Reflect.hpp` (UFunction calls by name) |
| `build.ps1` | Build and optional install into the game |
| `tools/listen-heartbeat.ps1` | Test receiver for the heartbeat |
| `tools/aim-spike.ps1` | Aim-path spike: SendInput vs. mod rotation, measured on `drg_rot` |
| `tools/monitor-frames.ps1` | Frame rate, packet size, loss (sequence gaps), enemies and events per second |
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
3. For frames, run `tools\monitor-frames.ps1` instead (same port rule):
   it prints the frame rate, average and maximum packet size, enemies in
   line of sight, events and lost packets once per second. `-Seconds 60`
   stops after a fixed time with a summary; `-Dump frame.json` saves the
   latest frame.

## Usage rules

The aim lock changes gameplay. Use it solo or in multiplayer lobbies with
friends (as host or client), never in public lobbies with strangers. The mod
will refuse a lock where it can detect a public lobby and releases at once if
Heimdall's heartbeat stops. See section 3.8 of the roadmap.
