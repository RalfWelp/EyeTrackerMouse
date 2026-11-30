# Beam gaze mouse prototype

This Windows prototype moves the cursor using Beam gaze coordinates. It does not
click. It is an experiment, not a replacement for an emergency or accessibility
input device: keep a regular mouse available.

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
4. Press the shortcut again to pause. Use your normal mouse or keyboard for clicks.

If the pause shortcut cannot be registered, the prototype refuses to enable
control. It pauses when gaze is lost or samples stop arriving for the configured
timeout (500 ms by default); after tracking returns, press the shortcut to
enable it again. The displayed confidence describes tracking
conditions, not measured gaze accuracy. Coordinates are used as supplied by
Beam; this initial prototype is intended for a single monitor.

## Configuration

Open **Configuration** to choose a pause key (F1-F12 except F9, A-Z, or 0-9),
optionally combined with Ctrl, Alt, and/or Shift. F9 remains the hold-to-move
key. You can also set the default movement mode, smoothing, and tracking timeout.
The pause shortcut is global, so a plain letter or digit will be intercepted
while the app is running; a function key or modified shortcut is recommended.
Choose a light or dark theme; dark is the default, including for older profiles.
Smoothing is a per-sample factor: lower values smooth more but respond more
slowly; 1.00 disables smoothing. Applying settings pauses control and saves
them to `%LOCALAPPDATA%\EyeTrackerMouse\settings.json` for the next launch.
Changing the movement mode on the main window is temporary.

Use **Save As** to export the currently displayed settings to a JSON profile and
**Load** to edit a saved profile. Loading or saving a profile does not apply it;
select **Apply** to activate it and save it for startup. Close without applying
to discard edits. Invalid files and unavailable shortcuts are reported without
silently replacing the active settings. If startup settings cannot be read,
the app reports the error and uses defaults without changing the saved file.

The app does not record or transmit gaze data. Its SDK client connects locally
to Beam, which has its own behavior and privacy settings.

## Code structure

- `Program.cs` starts the application.
- `MainForm.cs` provides the interface and coordinates tracking and control.
- `BeamTrackingClient.cs` connects to Beam and retrieves tracking data.
- `CursorController.cs` smooths gaze coordinates for cursor movement.
- `WindowsInput.cs` handles the Windows hotkey, key state, and cursor APIs.
- `AppSettings.cs`, `SettingsStore.cs`, and `SettingsForm.cs` define, persist,
  and edit configuration profiles.
- `ThemeManager.cs` applies the selected theme to application windows.

Run the configuration checks with `dotnet run --project tests\SettingsTests.csproj`.

## Next steps

Measure target-selection accuracy and comfort in both modes. Fine adjustment,
clickable-element detection, custom input hardware, multi-monitor behavior, and
the separate-PC/USB device architecture are not implemented.
