# 5-Point Test - Quick Start

## In 60 Seconds

1. **Build the app**
   ```powershell
   cd C:\Users\RalfW\dev\eyetracker_mouse
   dotnet build -c Release
   ```

2. **Run it**
   ```powershell
   .\bin\Release\net11.0-windows\EyeTrackerMouse.exe
   ```

3. **Connect to Beam**
   - Click "Connect to Beam"
   - Make sure Beam application is tracking

4. **Click "5-Point Calibration Test..."**

5. **Configure filters** (checkboxes)
   - Leave defaults or customize

6. **Click "Start Calibration Test"**

7. **Follow the red dots**
   - Look at each red point
   - Hold gaze for ~2 seconds
   - App auto-advances
   - Total: ~30 seconds

8. **Review results**
   - See accuracy per point
   - Export JSON if you want detailed data

## Three-Test Comparison Workflow

### Test 1: All Filters
```
✅ Kalman Filter
✅ Adaptive Smoothing
✅ Velocity Dead-Zone
✅ Confidence Filter
⬜ 3D Gaze Vector

→ Start → Export as "all_filters.json"
```

### Test 2: Minimal Filters
```
✅ Kalman Filter
⬜ Adaptive Smoothing
⬜ Velocity Dead-Zone
✅ Confidence Filter
⬜ 3D Gaze Vector

→ Start → Export as "minimal.json"
```

### Test 3: Custom Setup
```
Choose your best combination
→ Start → Export as "custom.json"
```

## Interpreting Results

```
Mean Error: 25px   = Good accuracy ✅
Std Dev:    8px    = Stable cursor ✅
Samples:    900    = Solid tracking ✅
```

If Mean Error > 70px: Try recalibrating Beam

## Export & Analysis

Each exported JSON contains detailed data for scripting:

```json
{
  "configuration": "Kalman+Adaptive+DeadZone+Confidence",
  "totalSamples": 847,
  "results": [
    {
      "point": "Top-Left",
      "meanError": 23.45,
      "stdDevError": 8.12,
      "sampleCount": 56
    },
    ...
  ]
}
```

Parse with your favorite JSON tool to compare configs.

## Troubleshooting

| Problem | Solution |
|---------|----------|
| "Not receiving tracking data" | Start Beam tracking first |
| Low sample counts | Better lighting needed |
| High error (> 70px) | Recalibrate Beam |
| Test runs too fast/slow | Edit dwell time in code (currently 2s) |

## Files Reference

- **Main Code**: `CalibrationPointTest.cs`
- **Full Guide**: `5POINT_TEST_GUIDE.md`
- **Implementation Details**: `accuracytest/IMPLEMENTATION.md`

---

**Ready to test!** 🚀
