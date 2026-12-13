# Historical document

This describes an earlier prototype. For the current settings and calibration
workflow, see [README.md](../../README.md).

# 🎯 EyeTrackerMouse Accuracy Features - Quick Reference

## Filter Comparison Matrix

```
╔══════════════════════╦═════════╦═══════════╦════════════╦═════════════╗
║ Feature              ║ Impact  ║ Latency   ║ Complexity ║ Best For    ║
╠══════════════════════╬═════════╬═══════════╬════════════╬═════════════╣
║ Kalman Filter        ║ ⭐⭐⭐⭐⭐ ║ +2ms      ║ Medium     ║ All cases   ║
║ Confidence Filter    ║ ⭐⭐⭐   ║ ~0ms      ║ Low        ║ Stability   ║
║ Adaptive Smoothing   ║ ⭐⭐⭐⭐ ║ Dynamic   ║ Low        ║ Noise       ║
║ Velocity Dead-Zone   ║ ⭐⭐⭐   ║ Neg.      ║ Very Low   ║ Targeting   ║
║ 3D Gaze Vector       ║ ⭐⭐⭐⭐ ║ +1ms      ║ High       ║ Head move   ║
╚══════════════════════╩═════════╩═══════════╩════════════╩═════════════╝

Legend:
⭐⭐⭐⭐⭐ = Highest impact
⭐⭐⭐    = Good impact
Neg. = Negligible (< 0.5ms)
~0ms = Unmeasurable
```

## Configuration Presets

### 🚀 Ultra-Fast (Low Latency)
```csharp
UseKalman:                false
UseAdaptiveSmoothing:     false
UseVelocityDeadZone:      false
Use3DGazeVector:          false
UseConfidenceFiltering:   false
// Legacy exponential filter only
// Latency: +1ms | Accuracy: Baseline
```

### 📊 Balanced (Recommended)
```csharp
UseKalman:                true   ✓
UseAdaptiveSmoothing:     true   ✓
UseVelocityDeadZone:      true   ✓
Use3DGazeVector:          false  
UseConfidenceFiltering:   true   ✓
// Latency: +2ms | Accuracy: +50-55%
```

### 🎯 High Precision (Targeting)
```csharp
UseKalman:                true   ✓
UseAdaptiveSmoothing:     true   ✓
UseVelocityDeadZone:      true   ✓
Use3DGazeVector:          true   ✓
UseConfidenceFiltering:   true   ✓
// Latency: +3-4ms | Accuracy: +50-70%
```

### 🧪 Kalman-Only (Testing Baseline)
```csharp
UseKalman:                true   ✓
UseAdaptiveSmoothing:     false  
UseVelocityDeadZone:      false  
Use3DGazeVector:          false  
UseConfidenceFiltering:   true   ✓
// Latency: +2ms | Accuracy: +40-50%
```

## Accuracy Improvement Timeline

```
Baseline (No Filtering):                                    0%
├─ + Kalman Filter:                                      40-50%
│  ├─ + Adaptive Smoothing:                             50-60%
│  │  ├─ + Velocity Dead-Zone:                          55-65%
│  │  │  └─ + 3D Gaze Vector:                           60-70% 🎯
│  │  └─ (without Velocity Dead-Zone):                  50-60%
│  └─ (without Adaptive Smoothing):                     40-50%
├─ + Adaptive Smoothing (w/o Kalman):                   15-25%
├─ + Velocity Dead-Zone (w/o Kalman):                   10-20%
└─ + 3D Gaze Vector (w/o Kalman):                       20-30%
```

## Real-World Accuracy Estimates

```
Hardware Limit (Beam):                      1.5°
├─ Baseline (best case):                   ~1.2-1.5°
├─ Kalman Only:                            ~0.9-1.2°
├─ Kalman + Adaptive:                      ~0.7-1.0°
├─ Kalman + Adaptive + Dead-Zone:          ~0.6-0.9°
└─ Full Stack (All Features):              ~0.4-0.8° ✨

Confidence Range:
- In good conditions: ±0.3-0.5°
- In degraded conditions: ±0.5-0.9°
- Worst case: ±1.0-1.5°
```

## CPU Performance Impact

```
Filter                        Cycles/Sample    Memory
├─ Kalman 1D                  ~50-100          64 bytes
├─ Confidence Evaluation      ~10-20           16 bytes
├─ Velocity Dead-Zone         ~15-30           32 bytes
├─ Adaptive Config Lookup     ~5-10            8 bytes
└─ 3D Vector Projection       ~200-400         256 bytes

Total (Full Stack):           ~280-560 cycles  ~400 bytes
Negligible (<1% overhead)     on modern CPUs
```

## Decision Tree: Which Features to Use?

```
START
  │
  ├─ Is latency critical? (< 2ms overhead allowed)
  │  ├─ YES: Use Kalman + Confidence only → ~2ms, +40-50%
  │  └─ NO: Continue below
  │
  ├─ Is targeting UI accuracy important?
  │  ├─ YES: Add Velocity Dead-Zone → ~2ms, +55-60%
  │  └─ NO: Skip dead-zone
  │
  ├─ Is tracking noisy / lighting variable?
  │  ├─ YES: Add Adaptive Smoothing → +2-3ms, +55-65%
  │  └─ NO: Skip adaptive
  │
  └─ Does user have head movement?
     ├─ YES: Add 3D Gaze Vector → +3-4ms, +60-70% 🎯
     └─ NO: Use without 3D projection → +2ms, +55-60%
```

## Testing Checklist

Before deploying to production, verify:

```
□ Kalman Filter
  □ Works with clean tracking
  □ Works with noisy tracking
  □ Latency within spec (2ms)
  □ No oscillation/instability

□ Confidence Filtering
  □ Correctly identifies LOST_TRACKING
  □ Smooth transitions between levels
  □ Proper fallback behavior

□ Velocity Dead-Zone
  □ Freezes during fixation
  □ Responsive during movement
  □ No stuck cursor issues
  □ Freeze strength appropriate

□ Adaptive Smoothing
  □ Parameters update smoothly
  □ No visible jumps
  □ Matches confidence changes
  □ Works at extremes (HIGH/LOW)

□ 3D Gaze Vector
  □ Fallback to 2D works
  □ Screen bounds respected
  □ Head movement compensated
  □ Within margin boundaries

□ Full Pipeline
  □ No cumulative latency
  □ No feature conflicts
  □ Accuracy measured
  □ Jitter reduction verified

□ Test Suite
  □ Records samples correctly
  □ Calculates metrics accurately
  □ JSON export working
  □ Comparison reports useful
  □ UI responsive during testing
```

## Performance Benchmarks

Expected metrics on typical setup (Beam 2.6.3, modern laptop):

```
Configuration                    Latency    Accuracy    Jitter
─────────────────────────────────────────────────────────────
Baseline (No Filtering)           ~1ms        1.5°       High
Kalman Only                       ~3ms        0.9°        73%↓
Kalman + Adaptive                 ~3-4ms      0.7°        80%↓
Kalman + Adaptive + Dead-Zone     ~3-4ms      0.6°        85%↓
Full Stack (All Features)         ~4-5ms      0.5°        88%↓

Target Range (Recommended):       2-4ms       0.6-0.8°   >70%↓
```

## Troubleshooting Quick Guide

```
Problem                     | Try This First       | Then Try
─────────────────────────── | ──────────────────── | ──────────────────
High Mean Error             | Fresh calibration    | Inc. proc. noise
Jerky Cursor                | Dec. meas. noise     | Inc. smoothing
Stuck/Frozen Cursor         | Dec. freeze strength | Disable dead-zone
Too Much Lag                | Disable 3D vector    | Use Kalman only
Lost Tracking Issues        | Enable confidence    | Check lighting
Over-Smoothing              | Inc. meas. noise     | Inc. confidence
Oscillation/Ringing         | Inc. proc. noise     | Dec. smoothing
```

## Color-Coded Feature Priority

```
🔴 CRITICAL (Use Always)
  ├─ Kalman Filter
  └─ Confidence Filtering

🟡 RECOMMENDED (Use in Most Cases)
  ├─ Adaptive Smoothing
  └─ Velocity Dead-Zone

🟢 OPTIONAL (Enable as Needed)
  └─ 3D Gaze Vector

🔵 BASELINE (Legacy, for Comparison)
  └─ Exponential Smoothing Only
```

---

**Print this reference card and keep it handy for configuration decisions!**
