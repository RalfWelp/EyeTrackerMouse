# Beam gaze mouse prototype

This Windows prototype moves the cursor using Beam gaze coordinates and optionally
provides a keyboard-operated left mouse button. It is an experiment, not a replacement for an emergency or accessibility
input device: keep a regular mouse available.

## Gaze processing

The cursor pipeline supports a Kalman filter, confidence-dependent Kalman noise,
and a velocity-based dead-zone. Before these filters, use either a 25-point
calibration or independent manual X and Y correction curves.

## Requirements

- Windows x64, a webcam, and Beam Eye Tracker 2.6.3 or later installed,
  configured, calibrated, and running with tracking enabled.
- .NET 11 SDK for building and the .NET 11 Windows Desktop runtime to run.
- Beam Eye Tracker SDK 2.3.0. By default the project looks for it in the sibling
  folder `..\beam_eye_tracker_sdk-2.3.0`. Override this with the MSBuild property
  `BeamSdkDir` if needed.
- The default Beam native client may require the Visual C++ Redistributable.

From this directory:

```powershell
dotnet run
```

For another SDK location:

```powershell
dotnet run -p:BeamSdkDir="C:\path\to\beam_eye_tracker_sdk-2.3.0"
```

## Using the prototype

1. Start and calibrate Beam, then start the prototype. It starts paused.
2. Select continuous movement or movement only while F9 is held.
3. Press the pause/enable shortcut (F8 by default). In hold mode, hold F9 to move.
4. Press the shortcut again to pause. Keyboard clicking is disabled by default;
   enable it in General Settings to click and drag with the selected key.

The main window has five tabs: **Status** shows live gaze, tracking status and
active settings; **Gaze Correction** edits correction; **Gaze Recorder** records
raw gaze and head-pose samples; **Game Bridge** displays incoming game UI
snapshots and clicks; **General Settings** contains the remaining
options. Cursor control pauses while configuring and while the recorder tab is
selected.

Only one instance can run on the computer at a time. A second launch reports
that the application is already running and exits after the message is dismissed.

If the pause shortcut cannot be registered, the prototype refuses to enable
control. When gaze is lost or samples stop arriving for the configured timeout
(500 ms by default), movement and any simulated drag stop immediately.
By default, movement automatically resumes if a fresh sample arrives within
5 seconds of detecting the interruption. Press the pause shortcut while waiting
to cancel, or change or disable automatic resume in General Settings. Longer
interruptions require manually enabling control again. The displayed confidence describes tracking
conditions, not measured gaze accuracy.

## Gaze calibration

On **Gaze Correction**, select **Calibrate correction** and, with Beam tracking
active, select **Start calibration**. Cursor control is paused;
use a physical mouse to click each of the 25 blue points while looking at it.
Green points have already been recorded. Each click requires at least five fresh
SDK samples from the preceding 100 ms; if fewer are available, the point stays
blue and must be clicked again. Escape cancels without changing the existing
calibration.

The app fits separate quadratic two-dimensional regressions for the horizontal
and vertical offsets between the mean raw SDK gaze coordinates and the actual
mouse click. It saves the coefficients locally in
`%LOCALAPPDATA%\EyeTrackerMouse\calibration.json`. The calibration is applied
immediately if calibrated correction is already active. Otherwise select it
and press **Apply**. The reported RMS is the error on the same points used to fit
the model, not an independent accuracy measurement. Cursor control remains
paused until manually enabled.

After calibration, the optional **Gaze calibration overlay test** shows the same
5×5 grid with the raw SDK gaze (orange cross) and corrected gaze (green ring),
before cursor smoothing. Click a point to highlight it; press Escape to close.
Open **Overlay test** from Gaze Correction to see the currently applied mode,
not unapplied edits. It requires a Beam connection and, for calibrated mode, a
valid calibration. Cursor control stays paused, and markers are hidden if gaze
tracking is lost or stale.

The correction applies only to gaze coordinates on the calibrated screen.
Calibration is disabled if the display or virtual screen geometry changes;
reconnect Beam and recalibrate for the new layout. An invalid or unsavable
calibration is reported and does not replace the previous one.

## Correction controls

The calibrated preview shows the corrected screen grid and arrows from raw to
corrected positions. The X and Y strength sliders independently scale the
calibrated offset from 0% to 100%.

**Manual curves** replace the calibrated correction. Each graph shows SDK gaze
position (0–100%) on X and an outward gain multiplier (1.0–2.0×) on Y. The
multiplier scales distance from the fixed screen centre:
`output = 50% + (input - 50%) × multiplier`. The centre therefore stays fixed at 50%, and an output
may exceed 0–100% before being clamped to the active screen.

Drag the orange left/right endpoints vertically to set the gain at each screen
edge. The gain is 1.0× at the centre and transitions toward the selected edge
gain. The X and Y expo sliders control that transition: 0% gives a linear gain
change with distance from centre; higher expo makes the gain rise more sharply
near the edges. At 1.0× on both ends the curve is identity, regardless of expo.
The dashed line is 1.0× (no correction); the blue curve is the gain function.

Old manual settings and version-1 curve profiles are migrated to the closest
supported outward-gain curve; unsupported inward compression is reset to 1.0×.

**Load**, **Save** and **Clear** operate on the selected correction mode;
switching modes retains the other mode's edits. Load and Clear edit a draft;
**Apply** activates the selected mode and saves the edits without restarting.
Save exports the selected correction to a separate JSON file without applying
it. The overlay displays the applied correction.

## Configuration

Open **General Settings** to choose a pause key (F1-F12 except F9, A-Z, or 0-9),
optionally combined with Ctrl, Alt, and/or Shift. F9 remains the hold-to-move
key. You can also set the default movement mode, smoothing, and tracking timeout.
Configure automatic resume and its maximum interruption duration. For keyboard
clicking, enable the option and choose a different key from the pause and F9 keys
(default F6). While control is active and tracking is fresh, press and release
it for a left click, or hold it while moving to drag. Release it and press again
after a tracking interruption; a drag never resumes automatically.
The click key is intercepted globally while in use and cannot type normally.
When control is paused the key behaves normally. Modifier combinations are not
used for clicking. Windows may block simulated input to elevated applications
when the prototype runs without elevation.
The pause shortcut is global, so a plain letter or digit will be intercepted
while the app is running; a function key or modified shortcut is recommended.
Choose a light or dark theme; dark is the default, including for older profiles.
The dark theme uses a VS Code-inspired palette and a dark title bar on supported
Windows versions. System dialogs and some native control details follow Windows.
Smoothing is a per-sample factor: lower values smooth more but respond more
slowly; 1.00 disables smoothing. Applying settings pauses control and saves
them to `%LOCALAPPDATA%\EyeTrackerMouse\settings.json` for the next launch.
Changing the movement mode on the main window is temporary.

Use **Save As** to export the currently displayed settings to a JSON profile and
**Load** to edit a saved profile. Save dialogs suggest a local-time filename in
`YYYY_MM_DD_HH_MM_SS` format. Loading or saving a profile does not apply it;
select **Apply** to activate it and save it for startup. General Settings profile
loading does not change the correction controls. Invalid files and unavailable shortcuts are reported without
silently replacing the active settings. If startup settings cannot be read,
the app reports the error and uses defaults without changing the saved file.

The active Kalman filter, its confidence-based adaptation, and the velocity
dead-zone can be enabled independently in General Settings. When adaptation is
off, the fixed Kalman process and measurement noise values are used; when it is
on, the corresponding low, medium, and high confidence values are used instead.
The dead-zone has a stationary threshold (pixels per millisecond) and a freeze
strength from 0 to 1. Smoothing applies only when Kalman is off. Apply activates
the selected values immediately, resets the filters, pauses cursor control for
safety, and saves the values for startup.
The applied correction affects both cursor movement and the corrected marker
in the overlay test.

Gaze Recorder writes one JSONL session file in the selected folder (by default
`Documents\EyeTrackerMouse\GazeRecordings`). Each file starts with the settings,
screen bounds, and calibration snapshot, then records callback-timestamped gaze,
head pose, and tracking reception status changes. It writes to a `.partial` file
while recording and finalizes it as `.jsonl` when stopped; the recorder drains
its queue on stop and application exit. Queue drops and writer errors are shown
in the recorder tab. Recording is local, may include sensitive gaze/head-pose
data, and does not capture video or transmit samples. Beam's own SDK behavior
and privacy settings are separate.

## Game Bridge

The Game Bridge tab listens only when **Start listening** is selected, on UDP
`127.0.0.1:47321`. It displays the latest screen, window, element rectangles,
last click, message counts and stale snapshots. This is passive: it does not
move the cursor, click, or yet record game events. A preliminary game-side
sender is in [`mod\Sts2GazeBridge`](mod/Sts2GazeBridge); it must be built and
installed before the game can send data.

### Build and install the mod

The mod targets .NET 9 and references the installed game's DLLs. It was built
against Slay the Spire 2 `v0.111.1`; other versions may differ.

```powershell
dotnet build .\mod\Sts2GazeBridge\Sts2GazeBridge.csproj -c Release
```

For a non-default Steam library, pass `-p:GameDir="C:\path\to\Slay the Spire 2"`.
With the game closed, copy **only** `Sts2GazeBridge.dll` and
`Sts2GazeBridge.json` from `mod\Sts2GazeBridge\bin\Release\net9.0` into a new
`mods\Sts2GazeBridge` folder under the game installation. Enable or approve the
mod in the game if prompted. To remove it, close the game and remove that mod
folder. Use it in single-player only; mod use may affect saves or achievements.

Start the app's listener and then the game. The mod currently sends visible
`NClickableControl` elements, including card holder hitboxes, and mouse release
events handled by those controls. It does not yet cover every target (such as
creature targeting), determine card playability, or validate screen coordinates
against a calibration image. It uses session-local Godot instance IDs, which
may change when an element is recreated. The integration and coordinates still
need further live testing: a main-menu snapshot and an End Turn click were
received from `v0.111.1`, but other click labels, DPI, window scaling and
coordinate accuracy remain unverified.

The protocol sends one UTF-8 JSON object per datagram. The sender should report
window and rectangle coordinates in screen pixels and send snapshots at least
10 times per second. Example messages:

```json
{"k":"ui","screen":"combat","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1.0},"nodes":[{"id":"card_3","cls":"Card","rect":[640,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":true}}]}
{"k":"click","screen":"combat","btn":"left","cursor":[705,801],"node_id":"card_3"}
```

`flags` is an optional object; `node_id` may be null or omitted for clicks
without a known target. Invalid
messages are counted and do not replace the last valid snapshot. UDP has no
delivery guarantee or sender authentication; the display is diagnostic and
the screen-coordinate conversion still needs verification against the game.
To try the display without the mod, select **Start listening** and run in
PowerShell:

```powershell
$udp = [System.Net.Sockets.UdpClient]::new()
$json = '{"k":"ui","screen":"test","win":{"x":0,"y":0,"w":1920,"h":1080,"scale":1},"nodes":[{"id":"card_3","cls":"Card","rect":[640,720,180,260],"z":12,"enabled":true,"hovered":false,"flags":{"playable":true}}]}'
$bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
$udp.Send($bytes, $bytes.Length, '127.0.0.1', 47321)
$udp.Dispose()
```

The test snapshot will become stale after two seconds because it is sent only
once.

## Code structure

- `Program.cs` starts the application.
- `SingleInstance.cs` prevents simultaneous application instances.
- `MainForm.cs` provides the interface and coordinates tracking and control.
- `BeamTrackingClient.cs` connects to Beam and retrieves tracking data.
- `GazeRecorder.cs` writes bounded-queue JSONL gaze recordings.
- `CalibrationForm.cs` collects gaze and click pairs; `CalibrationModel.cs`
  fits, applies, and saves the correction.
- `GazeCorrectionView.cs` displays the calibration grid and edits manual curves.
- `CursorController.cs` integrates advanced filtering pipeline.
  - `KalmanFilter.cs` - Kalman filter implementation (1D and 2D)
  - `AdaptiveFilterConfig.cs` - Adaptive smoothing by confidence
  - `VelocityDeadZone.cs` - Stationary gaze detection and drift reduction
- `WindowsInput.cs` handles the Windows hotkey, key state, and cursor APIs.
- `AppSettings.cs`, `SettingsStore.cs`, and `SettingsForm.cs` define, persist,
  and edit configuration profiles.
- `ThemeManager.cs` applies the selected theme to application windows.
- `TrackingRecovery.cs` tracks the automatic-resume window; `KeyboardClick.cs`
  manages the keyboard hook and simulated left mouse button.

Run the configuration checks with `dotnet run --project tests\SettingsTests.csproj`.

## Next steps

Measure target-selection accuracy and comfort in both modes. Fine adjustment,
clickable-element detection, custom input hardware, multi-monitor behavior, and
the separate-PC/USB device architecture are not implemented.
