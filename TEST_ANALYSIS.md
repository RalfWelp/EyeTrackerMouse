# Test Analysis & Auto-Logging

## Automatic Test Logging

When you run a 5-Point Calibration Test, results are **automatically saved** to the `CalibrationTests` directory with this structure:

```
CalibrationTests/
├── test_20261203_202815_Kalman_Adaptive_DeadZone_Confidence.json
├── test_20261203_202845_Kalman_Confidence.json
├── test_20261203_202910_AllFilters.json
└── comparison_20261203_203000.csv
```

**Filename Pattern:**
```
test_[YYYYMMDD_HHMMSS]_[CONFIG_NAME].json
```

The configuration name is automatically derived from your filter settings:
- Kalman Filter → `Kalman`
- Adaptive Smoothing → `Adaptive`
- Velocity Dead-Zone → `DeadZone`
- 3D Gaze Vector → `3DVector`
- Confidence Filter → `Confidence`

## Analyzing Test Results

### Quick Analysis with PowerShell

```powershell
cd C:\Users\RalfW\dev\eyetracker_mouse
.\analyze_tests.ps1
```

This script will:
1. ✅ List all test log files
2. ✅ Show accuracy for each configuration
3. ✅ Rank configurations by accuracy
4. ✅ Calculate improvement percentages
5. ✅ Export comparison data as CSV

**Output Example:**
```
╔════════════════════════════════════════════════════════════╗
║   CALIBRATION TEST ANALYSIS                              ║
╚════════════════════════════════════════════════════════════╝

Found 3 test log file(s):

  ✓ test_20261203_202815_Kalman_Adaptive_DeadZone_Confidence.json
    Config: Kalman+Adaptive+DeadZone+Confidence
    Time: 2026-12-03T20:28:15
    Samples: 847 | Mean Error: 23.45px

  ✓ test_20261203_202845_Kalman_Confidence.json
    Config: Kalman+Confidence
    Time: 2026-12-03T20:28:45
    Samples: 823 | Mean Error: 31.22px

  ✓ test_20261203_202910_AllFilters.json
    Config: Kalman+Adaptive+DeadZone+Confidence
    Time: 2026-12-03T20:29:10
    Samples: 912 | Mean Error: 22.18px

╔════════════════════════════════════════════════════════════╗
║   COMPARISON RESULTS                                       ║
╚════════════════════════════════════════════════════════════╝

CONFIGURATION RANKING (by accuracy):

1. AllFilters
   Mean Error: 22.18px | Samples: 912

2. Kalman_Adaptive_DeadZone_Confidence
   Mean Error: 23.45px | Samples: 847

3. Kalman_Confidence
   Mean Error: 31.22px | Samples: 823

IMPROVEMENT ANALYSIS:
  Best:  AllFilters - 22.18px
  Worst: Kalman_Confidence - 31.22px
  Improvement: 28.9%
```

### Programmatic Analysis

Use `CalibrationTestAnalyzer.cs` from your code:

```csharp
// Load all test results
var testFiles = CalibrationTestAnalyzer.GetTestLogFiles();
var results = testFiles
    .Select(f => CalibrationTestAnalyzer.LoadTestResult(f))
    .Where(r => r != null)
    .ToList();

// Generate comparison report
string report = CalibrationTestAnalyzer.GenerateComparisonReport(results);
Console.WriteLine(report);

// Export as CSV for Excel/Sheets
string csv = CalibrationTestAnalyzer.ExportAsCSV(results);
File.WriteAllText("analysis.csv", csv);

// Analyze improvement between two configs
string improvement = CalibrationTestAnalyzer.AnalyzeImprovement(baseline, improved);
Console.WriteLine(improvement);
```

## Test Log Format

Each JSON file contains:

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
    {
      "point": "Top-Left",
      "pointIndex": 0,
      "repetition": 2,
      "meanError": 24.10,
      "stdDevError": 7.98,
      "sampleCount": 58
    },
    // ... more points ...
  ]
}
```

## Workflow: Systematic Testing

### 1. Baseline Test
```
Configuration: Kalman + Confidence (minimal)
→ Run test
→ Auto-saved to: test_..._Kalman_Confidence.json
Result: 31px mean error
```

### 2. Add Adaptive Smoothing
```
Configuration: Kalman + Adaptive + Confidence
→ Run test
→ Auto-saved to: test_..._Kalman_Adaptive_Confidence.json
Result: 27px mean error
→ 13% improvement ✓
```

### 3. Add Velocity Dead-Zone
```
Configuration: Kalman + Adaptive + DeadZone + Confidence
→ Run test
→ Auto-saved to: test_..._Kalman_Adaptive_DeadZone_Confidence.json
Result: 23px mean error
→ 15% improvement over previous ✓✓
```

### 4. Test with 3D Gaze Vector
```
Configuration: All + 3D Vector
→ Run test
→ Auto-saved to: test_..._Kalman_Adaptive_DeadZone_Confidence_3DVector.json
Result: 20px mean error
→ 13% improvement ✓✓✓
```

### 5. Analyze All Results
```powershell
.\analyze_tests.ps1
# Shows ranking and improvement percentages
```

**Output:**
```
1. AllFilters - 20.12px (Best)
2. Kalman+Adaptive+DeadZone+Confidence - 23.45px
3. Kalman+Adaptive+Confidence - 27.18px
4. Kalman+Confidence - 31.22px (Baseline)

Improvement: 35.5% from baseline to best
```

## CSV Export for Spreadsheet Analysis

The `analyze_tests.ps1` script automatically creates a CSV file:

```
comparison_20261203_203000.csv
```

Can be opened in:
- Excel
- Google Sheets
- LibreOffice Calc
- Any text editor

Format:
```
Timestamp,Configuration,Point,Repetition,MeanError,StdDev,Samples
2026-12-03T20:28:15,Kalman+Adaptive+DeadZone+Confidence,Top-Left,1,23.45,8.12,56
2026-12-03T20:28:15,Kalman+Adaptive+DeadZone+Confidence,Top-Left,2,24.10,7.98,58
...
```

Use for:
- Creating graphs/charts
- Statistical analysis
- Detailed comparisons
- Sharing results

## Directory Structure

```
eyetracker_mouse/
├── CalibrationPointTest.cs          (Test UI)
├── CalibrationTestAnalyzer.cs       (Analysis tool)
├── analyze_tests.ps1                (PowerShell analyzer)
└── CalibrationTests/                (Auto-generated)
    ├── test_*.json                  (Test results)
    └── comparison_*.csv             (Exported data)
```

## Tips for Best Results

1. **Multiple runs of same config**
   - Run each configuration 2-3 times
   - Averaging reduces noise
   - Identify consistency issues

2. **Keep test log file**
   - Don't delete JSON files
   - Build history for comparison
   - Track improvements over time

3. **Export before major changes**
   - If you recalibrate Beam
   - If you change filter parameters
   - Different testing conditions

4. **Use analyze_tests.ps1 regularly**
   - After each new test
   - See trends over time
   - Identify best configuration

## Troubleshooting

### "CalibrationTests directory not found"
**Solution:** Run at least one calibration test first
```powershell
# In the app: 5-Point Calibration Test → Start → Complete
# This creates the directory
```

### No test files showing up
**Solution:** Check file locations
```powershell
# Check if files exist
Get-ChildItem -Path "C:\Users\RalfW\dev\eyetracker_mouse\CalibrationTests"

# Check file permissions
$dir = "C:\Users\RalfW\dev\eyetracker_mouse\CalibrationTests"
Get-Acl $dir
```

### Analysis script won't run
**Solution:** Set execution policy
```powershell
Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser
.\analyze_tests.ps1
```

---

**Ready to analyze!** Run tests and use `.\analyze_tests.ps1` to compare results. 📊
