# DrgGazeBridge (planned)

Deep Rock Galactic mod for Project Heimdall's second game profile. Nothing is
implemented yet; this folder reserves the location and records the intended
scope. The stages and the technical design are in section 3 of
[docs/ROADMAP.md](../../docs/ROADMAP.md).

## Purpose

- Send the camera state, the session mode and the enemies on screen (with their
  projected aim points and bounding boxes) to Heimdall over UDP localhost
  (port 47322, `drg_frame` / `drg_event`).
- Receive `lock`, `release` and `heartbeat` commands from Heimdall (port 47323).
  For a lock, rotate the camera in-engine by the remaining angle to the gazed-at
  enemy, at a limited angular speed.

## Planned technology

- An [RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) C++ mod (a DLL in the
  UE4SS mods folder), built with MSVC against the UE4SS headers. It has its own
  build and is not part of `dotnet build`; `EyeTrackerMouse.csproj` already
  excludes `mod\**`.
- The class and hook names for enemies, health, the camera and the session
  mode have not been verified yet. Stage D0 checks them against a UE4SS dump.

## Usage rules

The aim lock changes gameplay. Use it only in solo or private sessions with a
modded save, never on vanilla servers or in public lobbies. The mod refuses a
lock outside these conditions and releases it at once if Heimdall's heartbeat
stops.
