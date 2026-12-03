# Complete 5-Point Calibration Test System - Summary

## What Was Implemented

A complete end-to-end testing and analysis system for evaluating eye-tracking accuracy with different filter configurations.

### Three Key Components

#### 1. **CalibrationPointTest.cs** - Interactive Test UI
- 5 calibration points (corners + center)
- 3 repetitions per point (15 total collections)
- 2-second dwell time per point
- Automatic point advancement
- Real-time accuracy calculation
- Configurable filter settings:
  - Kalman Filter
  - Adaptive Smoothing
  - Velocity Dead-Zone
  - 3D Gaze Vector
  - Confidence Filtering

**Features:**
- Visual feedback (blue dot = ready, red dot = current point)
- Progress bar showing test progress (0-15)
- Results displayed after completion
- **Auto-saves to CalibrationTests directory**

#### 2. **CalibrationTestAnalyzer.cs** - Programmatic Analysis
- Load test JSON files
- Generate comparison reports
- Calculate improvement statistics
- Export to CSV for spreadsheet work
- Per-point accuracy breakdown
- Configuration ranking

#### 3. **analyze_tests.ps1** - PowerShell Quick Analysis
- One-command test analysis: `.\analyze_tests.ps1`
- Lists all test results with metrics
- Ranks configurations by accuracy
- Shows improvement percentages
- Auto-generates CSV comparison file
- Provides accuracy recommendations

## Workflow

### 1. Run First Test
```
App → Click "5-Point Calibration Test..."
→ Configuration: Kalman + Confidence (minimal)
→ Click "Start Calibration Test"
→ Look at each red point for 2 seconds
→ Test auto-completes after ~30 seconds
→ Auto-saved: test_..._Kalman_Confidence.json
```

### 2. Run Second Test (Different Config)
```
Configuration: Kalman + Adaptive + DeadZone + Confidence
→ Repeat test process
→ Auto-saved: test_..._Kalman_Adaptive_DeadZone_Confidence.json
```

### 3. Run Third Test (Variation)
```
Configuration: Add 3D Gaze Vector
→ Repeat test process
→ Auto-saved: test_..._[config].json
```

### 4. Analyze Results
```powershell
cd C:\Users\RalfW\dev\eyetracker_mouse
.\analyze_tests.ps1
```

**Output shows:**
```
1. Config 1: 20.12px ✓ (Best)
2. Config 2: 23.45px
3. Config 3: 31.22px (Baseline)

Improvement: 35.5%
```

## Directory Structure

```
eyetracker_mouse/
├── CalibrationPointTest.cs
├── CalibrationTestAnalyzer.cs
├── analyze_tests.ps1
├── TEST_ANALYSIS.md              (How to analyze results)
├── 5POINT_TEST_GUIDE.md          (User guide)
├── BEAM_SDK_FIX.md               (Technical details)
│
└── CalibrationTests/             (Auto-created on first test)
    ├── test_20261203_202815_Kalman_Confidence.json
    ├── test_20261203_202845_Kalman_Adaptive_DeadZone_Confidence.json
    ├── test_20261203_202910_AllFilters_3DVector.json
    └── comparison_20261203_203000.csv
```

## Test Result Format

**Automatic filename:** `test_[TIMESTAMP]_[CONFIG_NAME].json`

**Example:**
```
test_20261203_202815_Kalman_Adaptive_DeadZone_Confidence.json
```

**File contents:**
```json
{
  "testType": "5-Point Calibration",
  "timestamp": "2026-12-03T20:28:15",
  "configuration": "Kalman+Adaptive+DeadZone+Confidence",
  "totalSamples": 847,
  "results": [
    {
      "point": "Top-Left",
      "pointIndex": 0,
      "repetition": 1,
      "meanError": 23.45,
      "stdDevError": 8.12,
      "sampleCount": 56
    },
    // 14 more point results...
  ]
}
```

## Key Metrics Explained

- **Mean Error (px)**: Average distance from gaze to target point
  - < 25px = Excellent ✓
  - 25-50px = Good ⚠
  - > 50px = Poor ✗

- **Std Dev (px)**: Consistency/stability of errors
  - Lower = more stable cursor movement
  - Measure of jitter reduction

- **Sample Count**: Number of gaze measurements collected
  - Ideally 50-150+ per point
  - Low count = tracking issues

- **Overall Accuracy**: Average mean error across all 5 points

## Quick Start

### 1. Build
```powershell
cd C:\Users\RalfW\dev\eyetracker_mouse
dotnet build -c Release
```

### 2. Run App
```powershell
.\bin\Release\net11.0-windows\EyeTrackerMouse.exe
```

### 3. Connect & Test
1. Click "Connect to Beam"
2. Click "5-Point Calibration Test..."
3. Click "Start Calibration Test"
4. Look at red points (auto-advances)
5. Results auto-saved to CalibrationTests/ directory

### 4. Analyze
```powershell
.\analyze_tests.ps1
```

## Real-World Testing Scenario

```
Session 1: Baseline Measurements
├── Test 1: Kalman + Confidence
│   Result: 31.22px mean error
│   Saved: test_...Kalman_Confidence.json
│
├── Test 2: Kalman + Adaptive
│   Result: 27.18px mean error (13% improvement)
│   Saved: test_...Kalman_Adaptive.json
│
└── Test 3: Kalman + Adaptive + DeadZone
    Result: 23.45px mean error (13% further improvement)
    Saved: test_...Kalman_Adaptive_DeadZone.json

Analysis: .\analyze_tests.ps1
Output: Shows ranking and improvement metrics

Decision: 23.45px is good enough, use this config
```

## Technical Implementation Details

### Auto-Save to Directory
- **Location**: `CalibrationTests/` subdirectory
- **Trigger**: Automatically when test completes
- **Filename**: `test_[YYYYMMDD_HHMMSS]_[CONFIG].json`
- **No user action required**

### Configuration Name Generation
```
Kalman Filter → Kalman
Adaptive Smoothing → Adaptive
Velocity Dead-Zone → DeadZone
3D Gaze Vector → 3DVector
Confidence Filter → Confidence

Combined: Kalman_Adaptive_DeadZone_Confidence
```

### Sample Collection
- **Per-point**: 2000ms window
- **Sampling**: Every gaze update (20ms interval = ~100 samples/point)
- **Total samples**: 500-1000+ per test run
- **Recorded data**:
  - Raw gaze point
  - Filtered gaze point
  - Confidence level
  - Error distance
  - Timestamp

### Analysis
- **Mean Error**: Average Euclidean distance
- **Std Dev**: Statistical standard deviation
- **Improvement**: (baseline_error - improved_error) / baseline_error × 100%
- **Ranking**: Sorted by mean error (lowest = best)

## Files Reference

| File | Purpose | Type |
|------|---------|------|
| CalibrationPointTest.cs | Test UI & collection | C# |
| CalibrationTestAnalyzer.cs | Analysis tool | C# |
| analyze_tests.ps1 | Quick analysis script | PowerShell |
| TEST_ANALYSIS.md | How to analyze | Documentation |
| 5POINT_TEST_GUIDE.md | User guide | Documentation |
| BEAM_SDK_FIX.md | Technical notes | Documentation |

## Expected Improvements Over Baselines

Baseline (No filters):
- Mean Error: ~40-50px
- Std Dev: 15-20px

With Kalman Filter:
- Mean Error: ~25-35px (30-40% improvement)
- Std Dev: 10-15px

With Full Stack:
- Mean Error: ~15-25px (50-70% improvement)
- Std Dev: 5-10px

## Next Steps

1. **Run initial tests** with default configurations
2. **Analyze results** using `.\analyze_tests.ps1`
3. **Identify best performer** from initial tests
4. **Fine-tune** that configuration if needed
5. **Test under different conditions**:
   - Poor lighting
   - Head movement
   - Different viewing distances
6. **Document findings** in test results

## Troubleshooting

### Test files not saving
- Check if `CalibrationTests/` directory exists
- Check folder write permissions
- Verify app has write access to project directory

### Low sample counts
- Improve lighting conditions
- Recalibrate Beam tracker
- Check camera positioning
- Increase dwell time (modify code if needed)

### High error (> 70px)
- Recalibrate Beam
- Ensure good lighting (> 300 lux)
- Check if 3D Gaze Vector helps
- Try stabilizing head position

### analyze_tests.ps1 won't run
- Set execution policy: `Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser`
- Run from project root directory
- Check if test files exist: `Get-ChildItem CalibrationTests/`

---

**Complete testing system ready!** ✅
- UI for running tests
- Automatic result logging
- Analysis tools included
- PowerShell automation

**Start testing:** Run app → 5-Point Calibration Test → analyze_tests.ps1

