# 5-Point Test System - Visual Overview

## Complete Workflow

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                    USER RUNS CALIBRATION TEST                               │
└────────────────────────────────┬────────────────────────────────────────────┘
                                 │
                                 ▼
                    ┌────────────────────────┐
                    │  Select Configuration  │
                    │  ☑ Kalman              │
                    │  ☑ Adaptive            │
                    │  ☑ DeadZone            │
                    │  ☐ 3D Vector           │
                    │  ☑ Confidence          │
                    └────────┬───────────────┘
                             │
                             ▼
                 ┌──────────────────────────┐
                 │  "Start Calibration Test"│
                 └──────────┬───────────────┘
                            │
                 ┌──────────▼──────────┐
                 │   Test Loop: 15×    │  (5 points × 3 reps)
                 │                     │
                 │  1. Show red point  │
                 │  2. Collect samples │  (2 seconds/point)
                 │  3. Calculate error │
                 │  4. Auto-advance    │
                 │                     │
                 │  Progress: 0/15 →   │
                 │  Progress: 15/15 ✓  │
                 └──────────┬──────────┘
                            │
                            ▼
              ┌─────────────────────────────┐
              │  Test Complete              │
              │  Auto-Save Results          │
              │  ↓                          │
              │  CalibrationTests/          │
              │  └─ test_..._[CONFIG].json  │
              │                             │
              │  Display Summary:           │
              │  Mean Error: 23.45px ✓      │
              │  Std Dev: 8.12px            │
              │  Samples: 847               │
              └──────────┬──────────────────┘
                         │
              ┌──────────▼──────────┐
              │ User can:           │
              │ • Run another test  │
              │ • Change config     │
              │ • Analyze results   │
              └─────────────────────┘
```

## Test Directory Auto-Organization

```
CalibrationTests/                           ← Auto-created on first test
│
├── test_20261203_202815_Kalman_Confidence.json
│   └─ Config: Kalman + Confidence
│      Mean Error: 31.22px
│      Timestamp: 2026-12-03T20:28:15
│      Samples: 823
│
├── test_20261203_202845_Kalman_Adaptive_DeadZone_Confidence.json
│   └─ Config: Kalman + Adaptive + DeadZone + Confidence
│      Mean Error: 23.45px
│      Timestamp: 2026-12-03T20:28:45
│      Samples: 847
│
├── test_20261203_202910_AllFilters_3DVector.json
│   └─ Config: All filters including 3D Vector
│      Mean Error: 20.12px
│      Timestamp: 2026-12-03T20:29:10
│      Samples: 912
│
└── comparison_20261203_203000.csv
    └─ CSV export for spreadsheet analysis
       Rows: 60 (5 points × 3 reps × 4 configs)
       Columns: Timestamp, Config, Point, Error, etc.
```

## Analysis Pipeline

```
                          ┌──────────────────┐
                          │  Test Log Files  │
                          │   (*.json)       │
                          └────────┬─────────┘
                                   │
                    ┌──────────────▼──────────────┐
                    │  CalibrationTestAnalyzer.cs │
                    │                             │
                    │  • Load JSON files          │
                    │  • Parse results            │
                    │  • Calculate statistics     │
                    └────┬─────────────┬──────┬──┘
                         │             │      │
        ┌────────────────▼─┐  ┌───────▼──┐  ┌▼──────────┐
        │  Comparison     │  │ Detailed │  │  CSV      │
        │  Report         │  │ Report   │  │  Export   │
        │                 │  │          │  │           │
        │ • Rankings      │  │ • Per-   │  │ • Chart   │
        │ • Improvements  │  │   point  │  │   ready   │
        │ • Best config   │  │   data   │  │ • Sheets  │
        │ • Recommend.    │  │ • Trends │  │   compatible
        └─────────────────┘  └──────────┘  └───────────┘
```

## PowerShell Analysis Script

```
┌─────────────────────────────────────────────────┐
│          .\analyze_tests.ps1                    │
│                                                 │
│  1. Load all test_*.json files                 │
│  2. Parse JSON for each test                   │
│  3. Calculate:                                 │
│     • Overall mean error                       │
│     • Per-point accuracy                       │
│     • Improvement percentages                  │
│  4. Display rankings:                          │
│     1. AllFilters - 20.12px ✓                  │
│     2. Config2 - 23.45px                       │
│     3. Config3 - 31.22px                       │
│  5. Export comparison_*.csv                    │
│  6. Print recommendations                      │
│                                                 │
└─────────────────────────────────────────────────┘
     │
     ├─→ Console Output (Rankings, Stats)
     │
     └─→ CSV Export (For Spreadsheets)
```

## Data Flow During Test

```
                    ┌──────────────────────┐
                    │  Beam Eye Tracker    │
                    │  (Gaze Data Input)   │
                    └──────────┬───────────┘
                               │
                               ▼
                    ┌──────────────────────┐
                    │  MainForm.Poll()     │
                    │  (20ms interval)     │
                    └──────────┬───────────┘
                               │
                ┌──────────────▼──────────────┐
                │  CalibrationPointTest      │
                │  .RecordSample()           │
                │                            │
                │  Store:                    │
                │  • Raw point               │
                │  • Filtered point          │
                │  • Confidence              │
                │  • Error distance          │
                │  • Timestamp               │
                └──────────┬─────────────────┘
                           │
                    ┌──────▼──────┐
                    │  Accumulate │
                    │  per point   │
                    │  (2 seconds) │
                    └──────┬──────┘
                           │
              ┌────────────▼─────────────┐
              │  After 2 seconds:        │
              │  • Calculate mean error  │
              │  • Calculate std dev     │
              │  • Count samples         │
              │  • Store result          │
              │  • Move to next point    │
              └────────────┬─────────────┘
                           │
                    After 15 points:
                           │
                ┌──────────▼──────────┐
                │  Test Complete      │
                │  Auto-Save JSON     │
                │  Show Summary       │
                └─────────────────────┘
```

## Configuration Name Generation

```
Input Checkboxes:
┌──────────────────────┐
│ ✓ Kalman             │
│ ✓ Adaptive           │
│ ✓ Velocity DeadZone  │
│ ✓ Confidence         │
│ ☐ 3D Vector          │
└──────────────────────┘
         │
         ▼
Build config name:
Kalman → "Kalman"
+ Adaptive → "Kalman_Adaptive"
+ Velocity → "Kalman_Adaptive_DeadZone"
+ Confidence → "Kalman_Adaptive_DeadZone_Confidence"
(Skip 3D Vector - not checked)
         │
         ▼
Filename:
test_20261203_202815_Kalman_Adaptive_DeadZone_Confidence.json
         │
         ▼
Stored in: CalibrationTests/
```

## Test Result JSON Structure

```json
{
  "testType": "5-Point Calibration",
  "timestamp": "2026-12-03T20:28:15",
  "configuration": "Kalman+Adaptive+DeadZone+Confidence",
  "totalSamples": 847,
  "results": [
    // Repetition 1
    { "point": "Top-Left", "repetition": 1, "meanError": 23.45, ... },
    { "point": "Top-Right", "repetition": 1, "meanError": 22.10, ... },
    { "point": "Bottom-Left", "repetition": 1, "meanError": 24.80, ... },
    { "point": "Bottom-Right", "repetition": 1, "meanError": 25.33, ... },
    { "point": "Center", "repetition": 1, "meanError": 21.95, ... },
    
    // Repetition 2
    { "point": "Top-Left", "repetition": 2, "meanError": 24.10, ... },
    { "point": "Top-Right", "repetition": 2, "meanError": 23.45, ... },
    { "point": "Bottom-Left", "repetition": 2, "meanError": 25.12, ... },
    { "point": "Bottom-Right", "repetition": 2, "meanError": 26.00, ... },
    { "point": "Center", "repetition": 2, "meanError": 22.67, ... },
    
    // Repetition 3
    { "point": "Top-Left", "repetition": 3, "meanError": 23.78, ... },
    { "point": "Top-Right", "repetition": 3, "meanError": 22.89, ... },
    { "point": "Bottom-Left", "repetition": 3, "meanError": 24.45, ... },
    { "point": "Bottom-Right", "repetition": 3, "meanError": 25.67, ... },
    { "point": "Center", "repetition": 3, "meanError": 21.34, ... }
  ]
  // Total: 15 results (5 points × 3 repetitions)
}
```

## Accuracy Improvement Visualization

```
Test Results Ranking:

Baseline (Kalman + Confidence):
█████████████████████████████████ 31.22px

Config 2 (+ Adaptive):
█████████████████████████ 24.10px
              Improvement: ↓ 7.12px (22.8%)

Config 3 (+ DeadZone):
███████████████████ 18.45px
              Improvement: ↓ 5.65px (23.4%)

Config 4 (All + 3D Vector):
███████████████ 15.78px
              Improvement: ↓ 2.67px (14.5%)

Best Config: 15.78px
Baseline: 31.22px
Total Improvement: 50.4% ✓✓✓
```

## Workflow Timing

```
Time   Event
────   ────────────────────────────────────────
0:00   Test starts, Point 1 displayed (red)
0:02   Point 1 complete, calculate stats
       Point 2 displayed
0:04   Point 2 complete
       Point 3 displayed
0:06   Point 3 complete
       Point 4 displayed
0:08   Point 4 complete
       Point 5 displayed
0:10   Point 5 complete (Repetition 1 done)

0:10   Point 1 displayed (Repetition 2 starts)
0:20   Point 5 complete (Repetition 2 done)

0:20   Point 1 displayed (Repetition 3 starts)
0:30   Point 5 complete (Repetition 3 done)
       TEST COMPLETE
       Auto-save to CalibrationTests/
       Display summary
```

---

**Visual system overview complete!** The 5-Point Test is fully integrated with automatic logging and analysis. 🎯
