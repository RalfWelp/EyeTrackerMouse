# 5-Point Calibration Test Guide

## Overview

The **5-Point Calibration Test** is a specialized accuracy testing tool that measures gaze tracking precision at 5 standard calibration points on your screen. Each point is tested **3 times** in sequence, allowing you to evaluate different filter configurations and compare their impact on accuracy.

## Test Layout

The test uses 5 calibration points positioned at standard screen locations:

```
┌─────────────────────────────────┐
│  TL (50,50)              TR (1870,50)
│
│            CENTER (960, 540)
│
│  BL (50,1030)           BR (1870,1030)
└─────────────────────────────────┘
```

- **TL** = Top-Left
- **TR** = Top-Right  
- **BL** = Bottom-Left
- **BR** = Bottom-Right
- **CENTER** = Center (1920×1080 resolution reference)

## How to Use

### 1. Launch the Test
Click **"5-Point Calibration Test..."** button in the main window.

### 2. Configure Filter Settings
Before starting, select which filters to enable:
- ✅ **Kalman Filter** - Smooths gaze data using motion prediction
- ✅ **Adaptive Smoothing** - Adjusts smoothing based on confidence
- ✅ **Velocity Dead-Zone** - Freezes cursor during small movements
- ⬜ **3D Gaze Vector** - Uses head tracking to improve accuracy
- ✅ **Confidence Filter** - Rejects low-confidence data

### 3. Start the Test
Click **"Start Calibration Test"** button.

The test window will show:
- 5 blue dots (calibration points)
- Current point will turn **RED**
- Status: "Test running... Look at the red point."

### 4. Perform the Test
**For each red point:**
1. Look at the red dot
2. Keep your gaze steady for **2 seconds**
3. The test automatically moves to the next point

The test repeats this sequence **3 times** (3 repetitions):
- **Repetition 1**: Points 1-5
- **Repetition 2**: Points 1-5 (again)
- **Repetition 3**: Points 1-5 (again)

**Total time**: 5 points × 3 repetitions × 2 seconds = **~30 seconds**

### 5. Review Results
After completing all 15 point collections (5 × 3), results display showing:
- **Mean Error**: Average distance from your gaze to target point (px)
- **Std Dev**: Consistency of errors (lower = more stable)
- **Samples**: How many gaze measurements were recorded
- **Overall Accuracy**: Average error across all points

### 6. Export Results (Optional)
Click **"Export Results (JSON)"** to save detailed data:
- Raw gaze coordinates for each sample
- Error distances per point
- Confidence levels
- Filter configuration used

## Testing Multiple Configurations

To compare different filter settings:

1. **First Configuration**
   - Configure filters (e.g., Kalman + Adaptive only)
   - Run test
   - Export results to file

2. **Second Configuration**
   - Change filter settings (e.g., add Velocity Dead-Zone)
   - Run test again
   - Export to different file

3. **Compare**
   - Open exported JSON files in a text editor
   - Compare "meanError" and "stdDevError" across configs
   - See which combination works best

## Interpreting Results

### Mean Error (pixels)
- **< 20px** = Excellent accuracy ✅
- **20-50px** = Good accuracy ⚠️
- **> 50px** = Poor accuracy ❌

Beam hardware accuracy limit: ~1.5° ≈ 50-100px depending on distance

### Std Dev Error (pixels)
- **< 10px** = Very consistent
- **10-30px** = Reasonably consistent
- **> 30px** = Inconsistent (jitter/wobble)

Lower std dev means smoother, more stable cursor movement.

### Sample Count
- Ideally **50-150+ samples per point**
- Low sample count indicates intermittent tracking loss
- If < 30 samples: Try better lighting or recalibrate Beam

## Advanced Usage

### Testing with Head Movement
1. Enable **3D Gaze Vector** filter
2. During test, **slowly move your head** while maintaining gaze
3. This measures tracking under realistic conditions

### Noisy Conditions Test
1. Enable **Adaptive Smoothing** + **Velocity Dead-Zone**
2. Run test in room with suboptimal lighting
3. Compare against baseline with good lighting

### Low-Latency Mode
1. Disable **Velocity Dead-Zone** (reduces freezing)
2. Disable **Adaptive Smoothing** (simpler processing)
3. Enable only **Kalman Filter** + **Confidence Filter**
4. Test for latency vs accuracy trade-off

## Example Workflows

### Workflow 1: Baseline Testing
```
Configuration 1 (All filters):
✅ Kalman, Adaptive, Dead-Zone, Confidence
→ Run test → Export as "config_all.json"
Result: Mean Error 25px

Configuration 2 (Minimal):
✅ Kalman, Confidence
→ Run test → Export as "config_minimal.json"
Result: Mean Error 32px

Conclusion: Full stack gives 20% better accuracy
```

### Workflow 2: Finding the Best Single Feature
```
Test each feature individually:

Config A: Only Kalman
Config B: Only Adaptive Smoothing
Config C: Only Dead-Zone
Config D: Only Confidence Filter

Compare results to see which single feature has best impact
```

### Workflow 3: Performance vs Accuracy Trade-off
```
Config A: All features enabled
→ Accuracy: 25px, Latency: ~8ms

Config B: Kalman + Confidence only
→ Accuracy: 32px, Latency: ~3ms

Config C: Kalman only
→ Accuracy: 35px, Latency: ~2ms

Choose based on your use case
```

## Troubleshooting

### "Not receiving tracking data" message
- **Solution**: Make sure Beam application is running and tracking is active
- Ensure good lighting conditions
- Try recalibrating in Beam application

### Low sample counts (< 30 per point)
- **Cause**: Intermittent tracking loss
- **Solution**: 
  - Improve lighting
  - Recalibrate Beam
  - Check camera positioning
  - Increase point dwell time (modify code if needed)

### High Mean Error (> 70px)
- **Cause**: Poor calibration or tracking conditions
- **Solution**:
  - Recalibrate Beam with fresh calibration
  - Ensure stable head position
  - Check if 3D Gaze Vector filter helps
  - Try reducing measurement noise in Kalman settings

### Erratic cursor movement during test
- **Cause**: Filters are over-correcting
- **Solution**:
  - Disable Velocity Dead-Zone
  - Reduce Adaptive Smoothing
  - Check Kalman filter parameters
  - Run test again

## Export Format

JSON file structure:
```json
{
  "testType": "5-Point Calibration",
  "timestamp": "2026-12-03T20:30:00",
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
    ...
  ]
}
```

## Pro Tips

1. **Consistent head position** = Better results
   - Rest your head on a stable surface if possible
   - Avoid leaning back/forward during test

2. **Steady gaze** = More samples
   - Try to look directly at center of red dot
   - Avoid micro-saccades (tiny eye movements)

3. **Multiple runs** = Better statistics
   - Run each config 2-3 times
   - Average the results for better comparison

4. **Lighting matters**
   - Test in well-lit room (> 300 lux recommended)
   - Avoid backlighting camera
   - Consistency is key (same lighting for all configs)

5. **Script automated testing**
   - Export results to JSON
   - Parse JSON in external script
   - Automate configuration changes
   - Run tests sequentially
   - Generate comparison reports

---

**Version**: 1.0  
**Last Updated**: 2026-12-03
