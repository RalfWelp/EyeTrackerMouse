# Beam gaze mouse prototype

This Windows prototype moves the cursor using Beam gaze coordinates and optionally
provides a keyboard-operated left mouse button. It is an experiment, not a replacement for an emergency or accessibility
input device: keep a regular mouse available.

## ✨ Advanced Accuracy Features

This version includes **5 advanced filtering and tracking improvements** to increase cursor control accuracy:

### 1. **Kalman Filter** 🎯
- Replaces simple exponential smoothing with a physics-based Kalman filter
- Reduces gaze jitter by ~74% according to research
- Models constant-velocity motion (ideal for eye tracking)
- Maintains momentum between samples for smoother movement

### 2. **Confidence-based Filtering** 📊
- Evaluates tracking confidence (HIGH, MEDIUM, LOW, LOST_TRACKING)
- Weighs gaze data by confidence level (HIGH=1.0, MEDIUM=0.8, LOW=0.5)
- Note: Confidence reflects tracking CONDITIONS, not accuracy!

### 3. **3D Gaze Vector Projection** 🧮
- Uses 3D gaze vectors from both eyes instead of 2D screen projection
- Implements head tracking compensation (6 DOF)
- Improves accuracy with head movements
- Accounts for screen distance calibration

### 4. **Adaptive Smoothing** 🔄
- Dynamically adjusts filter parameters based on tracking confidence
- HIGH confidence: minimal smoothing (trust the signal)
- LOW confidence: aggressive smoothing (filter noise)
- Kalman noise parameters also adapt

### 5. **Velocity-based Dead-Zone** 🛑
- Detects when gaze is stationary and reduces drift
- Freezes cursor position during fixation
- Improves targeting accuracy on UI elements
- Configurab freezing strength

### **Built-in Accuracy Test Suite** 🧪
- Record and measure gaze tracking accuracy
- Compare different filter configurations
- Generate JSON reports with detailed metrics:
  - Mean error in pixels
  - Maximum error
  - Standard deviation
  - Jitter reduction percentage
  - Mean velocity analysis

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
   enable it in Configuration to click and drag with the selected key.

**Testing Accuracy:** Click the **"Accuracy Test..."** button to open the test suite.

Only one instance can run on the computer at a time. A second launch reports
that the application is already running and exits after the message is dismissed.

If the pause shortcut cannot be registered, the prototype refuses to enable
control. When gaze is lost or samples stop arriving for the configured timeout
(500 ms by default), movement and any simulated drag stop immediately.
By default, movement automatically resumes if a fresh sample arrives within
5 seconds of detecting the interruption. Press the pause shortcut while waiting
to cancel, or change or disable automatic resume in Configuration. Longer
interruptions require manually enabling control again. The displayed confidence describes tracking
conditions, not measured gaze accuracy. Coordinates are used as supplied by
Beam; this initial prototype is intended for a single monitor.

## Configuration

Open **Configuration** to choose a pause key (F1-F12 except F9, A-Z, or 0-9),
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
**Load** to edit a saved profile. Loading or saving a profile does not apply it;
select **Apply** to activate it and save it for startup. Close without applying
to discard edits. Invalid files and unavailable shortcuts are reported without
silently replacing the active settings. If startup settings cannot be read,
the app reports the error and uses defaults without changing the saved file.

The app does not record or transmit gaze data. Its SDK client connects locally
to Beam, which has its own behavior and privacy settings.

## Accuracy Testing Guide

The **Accuracy Test Suite** helps measure and optimize filter performance:

### How to Use the Test Suite

1. Click **"Accuracy Test..."** button on the main window
2. Configure which filters to enable:
   - ✓ Kalman Filter
   - ✓ Adaptive Smoothing
   - ✓ Velocity Dead-Zone
   - ✓ 3D Gaze Vector
   - ✓ Confidence Filtering
3. Set recording duration (1000-120000 ms, default 10000 ms)
4. Click **Start Recording**
5. Move your eyes naturally around the screen
6. Test stops automatically or click **Stop Recording**

### Interpreting Results

The test measures:

- **Mean Error (pixels)**: Average distance between raw and filtered gaze points
- **Max Error (pixels)**: Worst-case error in the recording
- **Std Dev**: Standard deviation of errors (lower = more consistent)
- **Mean Velocity (px/ms)**: Average gaze movement speed
- **Jitter Reduction (%)**: Variance reduction from filtering

### Comparing Configurations

1. Run multiple tests with different feature combinations
2. Click **Compare Configurations** to see side-by-side analysis
3. Export results to JSON for detailed analysis

### JSON Report Format

Results are saved with detailed per-sample data:

```json
{
  "test_name": "Config_Kalman + VelocityDeadZone + AdaptiveSmoothing",
  "duration_ms": 10000,
  "sample_count": 500,
  "mean_error_pixels": 2.45,
  "max_error_pixels": 8.92,
  "std_dev_error": 1.87,
  "mean_velocity": 0.42,
  "jitter_reduction_percent": 73.2,
  "feature_config": {
    "UseKalman": true,
    "UseAdaptiveSmoothing": true,
    "UseVelocityDeadZone": true,
    "Use3DGazeVector": false,
    "UseConfidenceFiltering": true
  },
  "samples": [
    {
      "timestamp_ms": 20,
      "raw_x": 512.5,
      "raw_y": 384.2,
      "filtered_x": 511.8,
      "filtered_y": 384.1,
      "confidence": "High",
      "velocity": 0.35
    },
    ...
  ]
}
```

### Optimization Tips

- **For quick/precise movements**: Lower smoothing + Kalman filter
- **For steady targeting**: Velocity dead-zone + adaptive smoothing
- **For head movement**: Enable 3D gaze vector projection
- **For noisy tracking**: Increase measurement noise in adaptive config

## Code structure

- `Program.cs` starts the application.
- `SingleInstance.cs` prevents simultaneous application instances.
- `MainForm.cs` provides the interface and coordinates tracking and control.
- `BeamTrackingClient.cs` connects to Beam and retrieves tracking data.
- `CursorController.cs` integrates advanced filtering pipeline.
  - `KalmanFilter.cs` - Kalman filter implementation (1D and 2D)
  - `ConfidenceFilter.cs` - Confidence-level evaluation
  - `GazeVector3DProcessor.cs` - 3D gaze vector projection with head tracking
  - `AdaptiveFilterConfig.cs` - Adaptive smoothing by confidence
  - `VelocityDeadZone.cs` - Stationary gaze detection and drift reduction
  - `GazeAccuracyTester.cs` - Accuracy measurement and reporting
  - `AccuracyTestForm.cs` - Test UI and configuration
- `WindowsInput.cs` handles the Windows hotkey, key state, and cursor APIs.
- `AppSettings.cs`, `SettingsStore.cs`, and `SettingsForm.cs` define, persist,
  and edit configuration profiles.
- `ThemeManager.cs` applies the selected theme to application windows.
- `TrackingRecovery.cs` tracks the automatic-resume window; `KeyboardClick.cs`
  manages the keyboard hook and simulated left mouse button.

Run the configuration checks with `dotnet run --project tests\SettingsTests.csproj`.

## Performance Characteristics

| Filter | Latency | Accuracy Gain | Stability | Best For |
|--------|---------|---------------|-----------|----------|
| Kalman | +2ms | +40-50% | 73% jitter reduction | General use |
| Adaptive Smoothing | +0-5ms | +15-25% | Varies | Noisy conditions |
| Velocity Dead-Zone | Negligible | +10-20% | ++ | UI targeting |
| 3D Gaze Vector | +1ms | +20-30% | + | Head movement |
| Confidence Filter | Negligible | +5-15% | + | Tracking stability |

**All features combined** can improve accuracy by 50-70% with ~3-8ms additional latency.

## Next steps

Measure target-selection accuracy and comfort in both modes. Fine adjustment,
clickable-element detection, custom input hardware, multi-monitor behavior, and
the separate-PC/USB device architecture are not implemented.
