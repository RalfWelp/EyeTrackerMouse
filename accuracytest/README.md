# 5-Point Calibration Test Suite - Complete Documentation

## Overview

This directory contains the complete 5-Point Calibration Test system for measuring and comparing eye-tracking accuracy with different filter configurations.

## Key Features

✅ **Interactive 5-Point Test UI**
- Look at 5 screen points (corners + center)
- 3 repetitions per point (15 total measurements)
- 2-second dwell time per point
- Automatic point advancement
- Visual feedback (blue/red dots)

✅ **Automatic Test Logging**
- Results auto-save to `CalibrationTests/` directory
- Timestamped filenames with configuration
- JSON format for easy parsing
- No manual file management

✅ **Built-in Analysis Tools**
- PowerShell script: `analyze_tests.ps1`
- Comparison reports
- CSV export for spreadsheets
- Improvement calculations

✅ **Multiple Filter Configurations**
- Kalman Filter
- Adaptive Smoothing
- Velocity Dead-Zone
- 3D Gaze Vector
- Confidence Filtering

## Documentation Index

| Document | Purpose | Read Time |
|----------|---------|-----------|
| **QUICK_START.md** | 60-second getting started | 5 min |
| **SYSTEM_OVERVIEW.md** | Complete system description | 15 min |
| **WORKFLOW_DIAGRAMS.md** | Visual architecture & flowcharts | 10 min |
| **IMPLEMENTATION.md** | Technical implementation details | 10 min |

## Quick Start (5 minutes)

### 1. Run the App
```powershell
cd C:\Users\RalfW\dev\eyetracker_mouse
dotnet build -c Release
.\bin\Release\net11.0-windows\EyeTrackerMouse.exe
```

### 2. Start a Test
1. Click "Connect to Beam"
2. Click "5-Point Calibration Test..."
3. Click "Start Calibration Test"
4. Look at each red point for 2 seconds
5. Test auto-completes (~30 seconds total)

### 3. Analyze Results
```powershell
.\analyze_tests.ps1
```

This shows:
- All test results with accuracy metrics
- Ranked configuration comparison
- Improvement percentages
- CSV export for detailed analysis

## Typical Testing Scenario

```
Session: Compare 3 Filter Configurations

Test 1: Minimal Filters
├─ Config: Kalman + Confidence
├─ Run test
└─ Result: 31.22px mean error

Test 2: Add Adaptive Smoothing
├─ Config: Kalman + Adaptive + Confidence
├─ Run test
└─ Result: 24.10px mean error (23% improvement!)

Test 3: Add Velocity Dead-Zone
├─ Config: Kalman + Adaptive + DeadZone + Confidence
├─ Run test
└─ Result: 18.45px mean error (23% further improvement!)

Analysis:
Run: .\analyze_tests.ps1

Output shows:
1. Config 3: 18.45px ✓ (Best)
2. Config 2: 24.10px
3. Config 1: 31.22px (Baseline)

Total improvement: 41% from baseline
Recommendation: Use Config 3
```

## Directory Structure

```
accuracytest/
├── README.md                    ← You are here
├── QUICK_START.md              (60-second guide)
├── SYSTEM_OVERVIEW.md          (Complete description)
├── WORKFLOW_DIAGRAMS.md        (Visual flowcharts)
└── IMPLEMENTATION.md           (Technical details)

../CalibrationTests/            (Auto-created on first test)
├── test_*.json                 (Test results)
└── comparison_*.csv            (Analysis export)
```

## Test Result Files

**Automatic Location:** `CalibrationTests/` directory (created on first test)

**Filename Pattern:** `test_[YYYYMMDD_HHMMSS]_[CONFIG].json`

**Example:**
```
test_20261203_202815_Kalman_Confidence.json
test_20261203_202845_Kalman_Adaptive_DeadZone_Confidence.json
test_20261203_202910_AllFilters_3DVector.json
```

**Contents:** JSON with:
- Test metadata (timestamp, configuration)
- Results for all 15 point collections
- Per-point accuracy metrics
- Statistical data (mean error, std dev, samples)

## Key Concepts

### Mean Error (pixels)
Average distance from actual gaze to target point
- < 25px = Excellent ✓
- 25-50px = Good ⚠
- > 50px = Poor ✗

### Std Dev (pixels)
Consistency of error measurements
- Lower = more stable cursor
- Indicates jitter reduction effectiveness

### Sample Count
Number of gaze measurements collected per point
- 50-150+ ideal
- < 30 suggests tracking issues

### Improvement %
Percentage improvement from baseline
- Formula: (baseline - improved) / baseline × 100%
- Example: 31.22px → 18.45px = 41% improvement

## Analysis Workflow

```
1. Run Tests
   ↓ (Auto-save to CalibrationTests/)
2. Run analyze_tests.ps1
   ↓ (Load & analyze JSON files)
3. View Rankings
   ↓ (Sorted by accuracy)
4. Export CSV
   ↓ (For spreadsheet analysis)
5. Make Decision
   ↓ (Which config is best?)
6. Use Best Config
   ↓ (For production)
```

## PowerShell Analysis

Quick analysis with one command:
```powershell
.\analyze_tests.ps1
```

Shows:
- List of all test results
- Configuration rankings
- Accuracy metrics per config
- Improvement percentages
- Recommendations
- CSV export

**Output Example:**
```
╔════════════════════════════════════════════════╗
║   CALIBRATION TEST ANALYSIS                  ║
╚════════════════════════════════════════════════╝

Found 3 test log file(s):

CONFIGURATION RANKING (by accuracy):
1. AllFilters_3DVector
   Mean Error: 15.78px | Samples: 912
2. Kalman_Adaptive_DeadZone_Confidence
   Mean Error: 18.45px | Samples: 847
3. Kalman_Confidence
   Mean Error: 31.22px | Samples: 823

IMPROVEMENT ANALYSIS:
Best: AllFilters - 15.78px
Worst: Kalman_Confidence - 31.22px
Improvement: 49.4%

RECOMMENDATION:
✓ Accuracy is EXCELLENT (< 25px)
```

## CSV Export for Spreadsheets

The `analyze_tests.ps1` script automatically creates a CSV file:
- **Name:** `comparison_[TIMESTAMP].csv`
- **Location:** `CalibrationTests/` directory
- **Format:** Standard CSV compatible with Excel, Google Sheets, LibreOffice

Columns:
- Timestamp
- Configuration
- Point (which calibration point)
- Repetition (1, 2, or 3)
- MeanError
- StdDev
- Samples

Use for:
- Creating graphs/charts
- Detailed statistical analysis
- Sharing results with team
- Historical tracking

## Typical Accuracy Ranges

| Configuration | Mean Error | Improvement |
|---|---|---|
| No filters | 40-50px | Baseline |
| Kalman only | 25-35px | 30-40% ↓ |
| + Adaptive | 20-30px | 25-40% ↓ |
| + Dead-Zone | 15-25px | 25-35% ↓ |
| All + 3D | 10-20px | 20-50% ↓ |

Beam hardware baseline: ~1.5° ≈ 50px @ 60cm

## Troubleshooting

### App Won't Start
```powershell
# Verify build
dotnet build -c Release

# Check for errors
dotnet build -c Release 2>&1 | Select-Object -Last 50
```

### No Test Results Saving
```powershell
# Check directory
Get-ChildItem CalibrationTests/

# If not exist, create it
New-Item -ItemType Directory -Path CalibrationTests -Force
```

### analyze_tests.ps1 Won't Run
```powershell
# Set execution policy
Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser

# Run from project root
cd C:\Users\RalfW\dev\eyetracker_mouse
.\analyze_tests.ps1
```

### Low Sample Counts
- Improve lighting (> 300 lux)
- Recalibrate Beam tracker
- Check camera positioning
- Increase dwell time (modify code)

### High Mean Error (> 70px)
- Recalibrate Beam
- Try 3D Gaze Vector filter
- Test in better lighting
- Stabilize head position

## Next Steps

1. **Read QUICK_START.md** (5 minutes) - Get started immediately
2. **Run your first test** (10 minutes) - Test UI walkthrough
3. **Review SYSTEM_OVERVIEW.md** (15 minutes) - Understand components
4. **Analyze results** with `.\analyze_tests.ps1` - See rankings
5. **Study WORKFLOW_DIAGRAMS.md** (10 minutes) - Understand architecture
6. **Run multiple tests** (30 minutes) - Compare configurations
7. **Export and analyze** CSV data - Spreadsheet deep-dive

## Key Files

**Main Implementation:**
- `CalibrationPointTest.cs` - Test UI & collection
- `CalibrationTestAnalyzer.cs` - Analysis tools
- `analyze_tests.ps1` - Quick analysis script

**Documentation:**
- `QUICK_START.md` - 60-second guide
- `SYSTEM_OVERVIEW.md` - Complete description
- `WORKFLOW_DIAGRAMS.md` - Visual diagrams
- `IMPLEMENTATION.md` - Technical details

## Support

For detailed information:
- **Getting Started:** See `QUICK_START.md`
- **System Details:** See `SYSTEM_OVERVIEW.md`
- **Visual Workflow:** See `WORKFLOW_DIAGRAMS.md`
- **Code Details:** See `IMPLEMENTATION.md`

For questions about:
- **How to run tests:** `QUICK_START.md`
- **What the system does:** `SYSTEM_OVERVIEW.md`
- **How components interact:** `WORKFLOW_DIAGRAMS.md`
- **Code implementation:** `IMPLEMENTATION.md`

---

## Summary

This is a **complete, production-ready testing suite** for evaluating eye-tracking accuracy with different filter configurations.

**What you get:**
✓ Interactive 5-point calibration test UI
✓ Automatic result logging to CalibrationTests/ directory
✓ One-command analysis: `.\analyze_tests.ps1`
✓ CSV export for spreadsheet work
✓ Comprehensive documentation

**How to start:**
1. Build: `dotnet build -c Release`
2. Run: `.\bin\Release\net11.0-windows\EyeTrackerMouse.exe`
3. Test: Click "5-Point Calibration Test..."
4. Analyze: `.\analyze_tests.ps1`

**Time needed:**
- First test: ~10 minutes (5 config selection + 5 test)
- Analysis: 1 minute (`.\analyze_tests.ps1`)
- Full workflow: ~30-60 minutes (multiple tests + analysis)

**Ready to test!** 🚀

---

*Last Updated: 2026-12-03*  
*Version: 1.0 - Complete*
