# Project Heimdall

This Windows prototype moves the cursor using Beam gaze coordinates and optionally
provides a keyboard-operated left mouse button. It is an experiment, not a replacement for an emergency or accessibility
input device: keep a regular mouse available.

The project was previously called EyeTrackerMouse. Its existing project file,
executable name and data directories retain that name for compatibility.

## License

The project's own code is licensed under the [MIT License](LICENSE).
Third-party components, including the Beam SDK and game assemblies, are subject
to their own terms. Rights to the workshop banner remain to be clarified; see
the [license review](docs/LIZENZ_ANALYSE.md).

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

The WPF interface starts by default. To use the legacy WinForms window:

```powershell
dotnet run -- --winforms
```

The WPF shell has status, gaze correction, gaze recorder, game bridge and
grouped settings pages. Its interactive gaze-correction previews are WPF controls;
the existing backend and some dialogs still use WinForms.
The Heimdall logo appears in the WPF navigation, and the application icon is
embedded in the executable and used for both WPF and WinForms windows.
The WPF recorder uses the existing recording logic and safeguards. It has not
yet been validated with a live tracker or game, and the planned language
selection is not implemented. The original window remains available via `--winforms`.
Existing settings and recordings are shared.

For another SDK location:

```powershell
dotnet run -p:BeamSdkDir="C:\path\to\beam_eye_tracker_sdk-2.3.0"
```

## Using the prototype

1. Start and calibrate Beam, then start the prototype. It starts paused.
2. Open **Direct Cursor Control** and select continuous movement or movement
   only while the configured movement key is held (F9 by default).
3. Press the pause/enable shortcut (F8 by default). In hold mode, hold the
   configured movement key to move.
4. Press the shortcut again to pause. Keyboard clicking is disabled by default;
   enable it in General Settings to click and drag with the selected key.

The legacy window has five tabs: **Status** shows live gaze, tracking status and
active settings; **Gaze Correction** edits correction; **Gaze Recorder** records
raw gaze and head-pose samples; **Game Bridge** displays incoming game UI
snapshots and clicks; **General Settings** contains the remaining
options. In the WPF interface, **Direct Cursor Control** has its own page and
keeps cursor movement available; configuration and recorder pages pause it.
General Settings separates configurable **Direct Cursor Control** and
**Game Bridge** key bindings from tracking recovery, filtering and appearance
settings; edits apply only when **Apply** is selected. **Visual Settings**
appears before General Settings in the navigation and manages selection-overlay
profiles.
Overlay colours use a dark picker with a visual palette, RGB sliders and hex
input; cancelling the picker leaves the settings draft unchanged.
The selection-overlay editor includes sliders and an inline schematic preview.
It starts with **Gold**, **Beam**, **Teal**, and **Current**, which preserves the
previous overlay appearance. Choose **New**, enter a name and select **Save
profile** to save a new profile directly. Saving changes to an existing profile
asks whether to overwrite it or save a separately named copy. Profile deletion
requires confirmation; the active profile cannot be deleted. In **Game Bridge**,
choosing a saved overlay profile activates and saves it immediately, pauses cursor
control, and is blocked during game recording or if settings cannot be saved.
Saving a visual profile does not apply unsaved General Settings edits. Overlay
profiles remain included in full configuration exports; if they change after
loading a configuration, reload the configuration before applying it.
The WPF status dashboard distinguishes the SDK connection, fresh gaze and
cursor state. Its live map plots raw and corrected gaze within the virtual
desktop bounds (not individual monitors); points outside those bounds are not
drawn. SDK confidence and the map are not accuracy measurements. Detailed
active settings remain available in the expandable section.

Status, General Settings, Visual Settings, Recorder, Gaze Correction and Game Bridge UI synchronization can be checked
without starting tracking or an actual recording:

```powershell
dotnet run --project tests\WpfRecorderTests\WpfRecorderTests.csproj -c Release
```

For a focused run, pass one or more areas after `--` instead of running all
checks. Available areas are `Branding`, `Recorder`, `Layout`, `Status`,
`DirectCursor`, `Correction`, `Game`, `Settings`, and `Visual`.

```powershell
dotnet run --project tests\WpfRecorderTests\WpfRecorderTests.csproj -c Release -- Recorder Game
```

For repeated runs without source changes, add `--no-build` before `--`.

The separate desktop smoke test starts the Release app and checks the real
window. It runs all areas by default; use `-Section` to select only the affected
areas (the same names as above except `Layout`). Close any running instance first.

```powershell
dotnet build -c Release
.\tests\wpf_shell_smoke.ps1 -Section Recorder,Game
```

The desktop smoke test still checks initialization and shutdown in focused
runs. Run the complete suites for broader changes or before release.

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
Choose **Correction off** and apply to use raw SDK gaze coordinates while
retaining saved calibration and manual curves for later use.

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

Open **General Settings** to configure distinct pause, hold-to-move and optional
keyboard click keys, plus four distinct Game Bridge keys for candidate rotation
and left/right clicks. Keys can be F1-F24, A-Z or 0-9; defaults retain F8 for
pause, F9 for hold-to-move, F6 for keyboard click, and F14/F16/F17/F18 for Game
Bridge rotation and clicks. The pause shortcut can optionally include Ctrl, Alt,
and/or Shift. Each Game Bridge key must differ from the other Game Bridge and
Direct Cursor Control keys; conflicting actions are identified in the error.
You can also set the default movement mode, smoothing and tracking
timeout, plus automatic resume and its maximum interruption duration. For
keyboard clicking, enable the option and choose its key. While control is active
and tracking is fresh, press and release it for a left click, or hold it while
moving to drag. Release it and press again after a tracking interruption; a
drag never resumes automatically.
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
head pose, and tracking reception status changes. With **Include game snapshots
and clicks** selected, it also records validated Game Bridge events on the same
local `Stopwatch` clock. Game timestamps represent UDP receipt time, not the
instant of the in-game event; they are not synchronized to the SDK clock.
It writes to a `.partial` file
while recording and finalizes it as `.jsonl` when stopped; the recorder drains
its queue on stop and application exit. Queue drops and writer errors are shown
in the recorder tab. Recording is local, may include sensitive gaze/head-pose
data, and does not capture video or transmit samples. Beam's own SDK behavior
and privacy settings are separate.

For a passive game run, calibrate gaze, start the Game Bridge listener and wait
for fresh game data and gaze, then start the recorder with game events enabled.
Cursor control is paused for the entire recording, and applying settings or a
new calibration is disabled so the session snapshot remains valid. Stop the
recording after each run; check that game snapshot and click counts are nonzero
and dropped entries are zero. The bridge cannot guarantee delivery over UDP;
missing events, unsupported game controls and drag-like mouse releases can
still affect the results.

The six drift radio buttons label a run; they do not activate a live model or
change the mouse. Every recorded run can be replayed through all six variants.
Install the updated mod with the game closed, then check **Game Bridge** shows
`Gesture: click` for a normal click and `Gesture: drag` for a held/moved
release on a supported control. `unknown` is not a safe training label. One
combat control has been checked in-game for both classifications; other
controls and edge cases are not yet validated.

To compare the historical raw and calibrated baselines:

```powershell
dotnet run --project .\tools\Replay\Replay.csproj -- --output .\report.csv "C:\path\to\run1.jsonl" "C:\path\to\run2.jsonl"
```

The CSV contains one row per session, baseline and prediction horizon
(300/150/0 ms before the received click), with top-1/top-3 hits, rates and
excluded-click counts. Rates use only evaluated clicks; an empty rate means no
eligible clicks. Candidates are enabled nodes from the most recent same-screen
snapshot at the prediction time, at most 500 ms old. Ranking uses distance to
the rectangle, breaking ties by node ID. The most recent fixation available
at that time must end no more than 600 ms earlier; the calibrated baseline
applies the recorded calibration and X/Y strengths before detecting fixations.
No future samples or snapshots are used. Sessions with dropped recorder entries
are rejected, but UDP loss cannot be detected by the current protocol. These
two baselines may have different eligible-click counts. Do not interpret
these initial metrics as ground truth. The report is created only if the
destination does not already exist.

For the experimental passive drift comparison:

```powershell
dotnet run --project .\tools\Replay\Replay.csproj -- --drift --output .\drift-report.csv "C:\path\to\run1.jsonl"
```

Each horizon evaluates raw gaze and all variants on the same eligible clicks.
The raw and calibrated fixations are detected independently; a click is scored
only when both fixations are available. Each adaptive variant is evaluated both
on the calibrated fixation and, with a `Raw` prefix, directly on the raw
fixation. Their model states and training observations are independent. The CSV
also reports paired top-1 outcomes against raw gaze (both hit,
only the variant hit, only raw hit) and raw-fixation exclusions. An observation
can train a model only after its receipt and before the
prediction cutoff; the click being predicted is never used. Drag and unknown
gestures are excluded from both click training and scoring. Older recordings lack
the gesture flag and therefore have no eligible click scores or click-based
updates. The report includes exclusion and update counts; empty rates mean no
eligible clicks. Only clicks whose cursor lies inside the matching fresh target
rectangle can train the click-based models. Click position is a proxy for gaze
intent, not necessarily the visual target centre.

Steady Start is the calibrated baseline; Drift Compass learns an offset, Drift
Pilot uses a filtered offset, Gaze Map learns a position-dependent correction,
and Head Compass additionally uses relative recorded head-pose values. Head
Compass skips training without a valid pose; on prediction it falls back to its
position-only features, counted as `missing_head`. Head-pose scales and model
parameters are exploratory, not validated physical measurements. Silent Align
instead learns weakly from completed fixations near one small enabled node with
no close competitor; it does not use click labels and can still learn an incorrect
pseudo-label. Model states start fresh for each run and horizon. These methods
are prototypes, not proven improvements; snapshots and clicks use local UDP
receipt time and may be delayed or lost.

The standalone fixation detector in `src\Targeting\FixationDetector.cs` is an
offline building block; it does not yet affect cursor control or the recorder
UI. It uses I-DT with a default 100 ms minimum duration and 40 px dispersion
(horizontal range plus vertical range). Low/lost confidence or a gap over
100 ms ends a fixation; the final fixation must be flushed at end of input.
Thresholds are initial values, not yet validated against labeled fixations.

## Game Bridge

In the WPF preview, the game-profile dropdown currently contains only the
built-in Slay the Spire 2 integration. **Add** and **Delete** are clickable
previews; they do not create or remove profiles. Persistent game profiles and
switching between integrations are not implemented yet.

The Game Bridge tab listens only when **Start listening** is selected, on UDP
`127.0.0.1:47321`. It displays the latest screen, window, element rectangles,
last click, message counts and stale snapshots. This is passive: it does not
move the cursor or click. The recorder can optionally save game events.
The element list is hidden by default; select **Show element list** to display
it, and **Hide element list** to hide it again. Its rows update in place.
A preliminary game-side
sender is in [`mod\Sts2GazeBridge`](mod/Sts2GazeBridge); it must be built and
installed before the game can send data.

For a visual coordinate check, select **Start listening**, then **Show test
overlay**, and focus the game. The click-through overlay draws enabled hitboxes
in green, disabled hitboxes in gray, the hovered hitbox in yellow and the last
clicked hitbox in cyan for five seconds. Hovered and clicked nodes show their type and ID. The
overlay hides when the game loses focus or snapshots are more than two seconds
old. Select **Hide test overlay** or stop listening to remove it. Compare the
rectangles with the game's hitboxes (which may differ from the visible artwork)
and verify that a click highlights the intended node. This is a visual aid, not
an automatic subpixel accuracy measurement; exclusive fullscreen can prevent
Windows overlays from appearing, so use windowed or borderless mode.

### Gaze and dial selection overlay

Configure Ulanzi Studio so the D100H dial sends the configured previous/next
candidate keys (F14/F16 by default) when turned left/right. The mapping and
synthetic key delivery must be verified with the actual device; the application
does not configure the dial. Start the Game Bridge listener, connect Beam,
choose **Start Gaze Selection Overlay**, and focus the game. A rounded gradient
frame marks the nearest enabled candidate. The frame's two colours, opacity,
border width and corner radius can be adjusted and saved as an overlay profile under
**Visual Settings**. Select the active overlay profile
in **Game Bridge**. The all-hitbox test overlay is independently optional.
Turn the dial to move left or right by screen position; it stops at either
end. When a combat hand card is selected, the dial traverses only hand cards;
look at another control to select it. The order stays fixed after the first
turn until a new stable fixation points to a different gaze target. Stale data, focus loss, a screen
change or an unavailable selected target clears or resets the selection.

This test uses raw gaze sampled by the UI timer (approximately 20 ms), not the
full-rate recorded samples used for replay; it requires medium/high confidence,
and snapshots at most 500 ms old. Rotation keys are reserved only while the test
is active with a focused game and fresh snapshots. Registration failures are
shown in the Game Bridge tab. Focus and snapshot eligibility are polled about
every 25 ms, and focus is checked again when a shortcut is processed. The mod
targets 30 snapshots per second, subject to the game's frame rate; gaze
selection still requires a stable fixation.
**Stop gaze selection overlay** releases the shortcuts.
By default the test pauses and prevents cursor control and remains passive.

To try clicks, map two D100H buttons in Ulanzi Studio to the configured Game
Bridge left/right click keys (F17/F18 by default), then explicitly select
**Enable target clicks**. With the game focused and a fresh, valid highlighted target, each
press moves the cursor to its rectangle's centre and performs one click, with
the mouse button held for approximately 100 ms before release. During that
interval additional target actions and automatic cursor movement are paused;
disabling click mode or losing game eligibility releases the button early. These
shortcuts do not support dragging. If the target changes, disappears or is
outside the game window or displays, no click is sent. Click keys are registered
only while click mode is enabled, the game is focused and snapshots are fresh;
registration and input errors are reported in the Game Bridge tab. Disable clicks
or stop the selection overlay to release them. Direct Cursor Control keys retain
their separate configured roles.

For combat hand cards, the click point is chosen from the part of the reported
rectangle inside the game window and a display, excluding other card rectangles.
If no such point is available, no click is sent. These rectangles are bounding
boxes, so they cannot precisely describe rotated or otherwise obscured cards.

With the updated game mod, taking a single-enemy combat card switches to enemy
selection. While target clicks are enabled and gaze, game focus and snapshots
are valid, the cursor moves to the currently highlighted enemy; the dial can
change that choice and the configured left-click key confirms it. Cards with no
individual target move the cursor into the game's play zone instead; the same
key confirms. Other target types,
such as individual allies, are not yet supported. Focus loss or stale data
stops automatic movement.

Starting a passive game recording disables target clicks; they must be explicitly
enabled again after recording stops. The mod currently records left-click
events only; manual selection overrides and right-clicks are not yet recorded.
The application does not configure or verify the D100H button mapping.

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

- `src\UI` contains the main window, settings form, and themes.
- `src\Tracking` connects to Beam and handles cursor filtering and recovery.
- `src\Calibration` contains gaze correction and calibration views.
- `src\Input` manages keyboard hooks, hotkeys, and mouse input.
- `src\GameBridge` receives and displays game information and overlays.
- `src\Recording` writes JSONL gaze and optional game recordings.
- `src\Settings` defines and persists application settings.
- `src\Targeting` contains target selection and replay logic.
- `mod\Sts2GazeBridge`, `tools\Replay`, and `tests` contain the mod, replay
  application, and tests.
- `docs` contains the roadmap, architecture diagrams, and historical documents.

Run the configuration checks with `dotnet run --project tests\SettingsTests.csproj`.

## Next steps

Measure target-selection accuracy and comfort in both modes. Fine adjustment,
clickable-element detection, custom input hardware, multi-monitor behavior, and
the separate-PC/USB device architecture are not implemented.
