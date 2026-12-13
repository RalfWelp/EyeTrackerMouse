# Historical document

This describes an earlier prototype and removed accuracy tests. For the current
filter pipeline and calibration workflow, see [README.md](../../README.md).

# Accuracy Improvements - Technical Documentation

## Architecture Overview

```
┌─────────────────────────────────────────────────────────────────┐
│                     Beam Eye Tracker SDK                        │
│                    (Raw Gaze Data Input)                        │
└────────────────────────┬────────────────────────────────────────┘
                         │
                         ▼
            ┌────────────────────────┐
            │   UserState (3D Data)  │
            │  - Point of Regard     │
            │  - Confidence Level    │
            │  - Gaze Vectors        │
            │  - Head Pose (6 DOF)   │
            └────────┬───────────────┘
                     │
      ┌──────────────┴──────────────┐
      ▼                             ▼
  ┌─────────────────────┐   ┌────────────────────────┐
  │ ConfidenceFilter    │   │ GazeVector3DProcessor  │
  │                     │   │                        │
  │ Evaluates:          │   │ Projects 3D vectors    │
  │ - HIGH/MEDIUM/LOW   │   │ - Head compensation    │
  │ - Confidence weight │   │ - Distance calibration │
  │ - Tracking quality  │   │ - Multi-screen safe    │
  └──────────┬──────────┘   └──────────┬─────────────┘
             │                         │
             └──────────────┬──────────┘
                            ▼
              ┌──────────────────────────┐
              │  AdaptiveFilterConfig    │
              │                          │
              │  Dynamic Parameters:     │
              │  - Smoothing (25-65%)    │
              │  - Process Noise         │
              │  - Measurement Noise     │
              │  Based on confidence     │
              └──────────────┬───────────┘
                             │
              ┌──────────────┴──────────┐
              ▼                         ▼
        ┌──────────────┐    ┌────────────────────┐
        │ KalmanFilter │    │ VelocityDeadZone   │
        │              │    │                    │
        │ Processes:   │    │ Detects:           │
        │ - X axis     │    │ - Stationary gaze  │
        │ - Y axis     │    │ - Drift in fixation│
        │ Constant vel │    │ Reduces:           │
        │ motion model │    │ - Micro-movements  │
        │ 73% jitter ↓ │    │ - Mouse flutter    │
        └──────────────┘    └────────────────────┘
              │                         │
              └──────────────┬──────────┘
                             ▼
                  ┌────────────────────┐
                  │  Filtered Point    │
                  │  (High Precision)  │
                  └────────────┬───────┘
                               │
                ┌──────────────┴──────────────┐
                ▼                             ▼
         ┌────────────────┐    ┌──────────────────────┐
         │ CursorController│    │ GazeAccuracyTester   │
         │ (Move Mouse)    │    │ (Measure Impact)     │
         └────────────────┘    └──────────────────────┘
```

## Processing Pipeline

### Stage 1: Input Validation
```csharp
UserState state = tracking.GetLatestUserState();
// Check: Confidence != LostTracking
// Extract: Point of Regard, Gaze Vectors, Head Pose
```

### Stage 2: 3D Vector Processing (Optional)
```csharp
BeamPoint projectedPoint = processor3D.Project(state, screenBounds);
// Uses: GazeVector + HeadPose
// Outputs: Screen-corrected coordinates
```

### Stage 3: Adaptive Configuration
```csharp
var (smoothing, procNoise, measNoise) = 
    adaptiveConfig.GetConfig(state.UnifiedScreenGaze.Confidence);
// Confidence HIGH  → Trust signal (smoothing=0.25)
// Confidence MEDIUM → Normal (smoothing=0.45)
// Confidence LOW    → Filter noise (smoothing=0.65)
```

### Stage 4: Kalman Filtering
```csharp
var (filteredX, filteredY) = kalmanFilter.Update(x, y);
// State: [position, velocity]
// Predict: next position based on momentum
// Correct: adjust based on measurement
// Result: 73% jitter reduction
```

### Stage 5: Velocity Dead-Zone
```csharp
(var point, var velocity) = deadZone.Process(filteredPoint, now);
// If velocity < threshold:
//   Freeze position (reduce drift)
// Else:
//   Normal update
```

### Stage 6: Cursor Movement
```csharp
cursor.Move(filteredPoint, confidence, out error);
// Apply Windows SetCursorPos
// Record for accuracy testing (if enabled)
```

## Filter Parameters - Quick Reference

### Kalman Filter (Constant Velocity Model)

**State Vector:**
```
X = [position_x, velocity_x, position_y, velocity_y]ᵀ
```

**Motion Model (Predict step):**
```
position_next = position_current + velocity_current × Δt
velocity_next = velocity_current (constant velocity assumption)
```

**Update (Correct step):**
```
Kalman Gain = Predicted Error / (Predicted Error + Measurement Noise)
State = Predicted State + Kalman Gain × (Measurement - Predicted State)
```

### Adaptive Noise Configuration

| Confidence | Smoothing | ProcessNoise | MeasurementNoise |
|---|---|---|---|
| HIGH | 0.25 | 0.08 | 2.0 |
| MEDIUM | 0.45 | 0.15 | 5.0 |
| LOW | 0.65 | 0.30 | 8.0 |
| LOST | 1.00 | 1.00 | 20.0 |

### Velocity Dead-Zone

```
if velocity < 0.5 px/ms:
    frozen_point = last_point × 0.3 + current_point × 0.7
    # Freeze strength = 0.3 (30% stays put)
else:
    normal_update()
```

## Accuracy Metrics Explanation

### Mean Error
Average Euclidean distance between raw and filtered gaze points
```
mean_error = Σ|raw_point_i - filtered_point_i| / n
```

**What it means:** How far filtering pulls gaze from raw value
- Lower is better if raw data is accurate
- Higher smooths more (may add lag)

### Standard Deviation
Variability of errors across the test period
```
std_dev = √(Σ(error_i - mean_error)² / n)
```

**What it means:** Consistency of filtering
- Lower = more predictable behavior
- Helps identify when filtering becomes unstable

### Jitter Reduction
Reduction in position variance between samples
```
raw_variance = Σ(raw_i - raw_{i-1})² / n
filtered_variance = Σ(filtered_i - filtered_{i-1})² / n
jitter_reduction = (1 - filtered_variance / raw_variance) × 100%
```

**What it means:** How much smoothness improved
- 73% = Kalman alone
- 85%+ = Full stack recommended

### Mean Velocity
Average movement speed across recording
```
mean_velocity = Σ|point_i - point_{i-1}| / n / Δt
```

**What it means:** How fast gaze typically moves
- Helps understand if filters over-smooth
- Should match natural eye movement (0.3-1.0 px/ms)

## Expected Performance

### Latency Impact
```
Baseline (Legacy Filter):        ~1ms
+ Kalman Filter:                +2ms (3ms total)
+ Adaptive Smoothing:            ~0ms (dynamic)
+ Velocity Dead-Zone:         Negligible
+ 3D Gaze Vector:               +1ms (4ms total)
+ Confidence Filtering:          ~0ms

Maximum recommended: 8ms additional latency
```

### Accuracy Improvement
```
Baseline:                         ~1.5° (Beam hardware limit)

Kalman Filter:                 +40-50% error reduction
Confidence Filtering:          +5-15% (better tracking detection)
Velocity Dead-Zone:            +10-20% (targeting specific)
Adaptive Smoothing:            +15-25% (noisy conditions)
3D Gaze Vector:                +20-30% (with head movement)

Full Stack Combined:           50-70% total improvement
Practical accuracy:            ~0.5-0.8° effective
```

## Configuration Recommendations

### For Precision / Targeting UI Elements
```csharp
cursor.UseKalman = true;
cursor.UseVelocityDeadZone = true;
cursor.UseAdaptiveSmoothing = true;
cursor.Use3DGazeVector = false; // Faster processing
cursor.UseConfidenceFiltering = true;
```

### For Natural Movement / Low Latency
```csharp
cursor.UseKalman = true;
cursor.UseVelocityDeadZone = false; // Less freezing
cursor.UseAdaptiveSmoothing = false; // Less dynamic
cursor.Use3DGazeVector = false;
cursor.UseConfidenceFiltering = true;
```

### For Noisy Tracking Conditions
```csharp
cursor.UseKalman = true;
cursor.UseVelocityDeadZone = true;
cursor.UseAdaptiveSmoothing = true; // Heavy filtering
cursor.Use3DGazeVector = true; // Use head data
cursor.UseConfidenceFiltering = true;
```

### Conservative / Low-Risk Testing
```csharp
// Start here, gradually enable features
cursor.UseKalman = true;
cursor.UseVelocityDeadZone = false;
cursor.UseAdaptiveSmoothing = false;
cursor.Use3DGazeVector = false;
cursor.UseConfidenceFiltering = true;
```

## Testing Methodology

### Proper Test Setup
1. **Environment:** Good lighting, stable camera position
2. **Calibration:** Fresh Beam calibration before testing
3. **Head Position:** Stationary if testing accuracy, mobile for real-world
4. **Recording Length:** 10-15 seconds per configuration
5. **Repetitions:** Test each config at least 2-3 times
6. **Consistency:** Similar eye movement patterns across tests

### Common Issues & Solutions

**High Mean Error?**
- Check Beam calibration
- Verify good lighting conditions
- Try increasing Kalman process noise
- Disable velocity dead-zone (may be over-freezing)

**Erratic Cursor Movement?**
- Measurement noise too low (trust raw data less)
- Try reducing Kalman smoothing
- Check for head movement (enable 3D projection)

**Latency Complaints?**
- Disable 3D projection if not needed
- Reduce adaptive config complexity
- Use legacy filter for minimal latency

**Still Tracking Loss?**
- Confidence filtering not helping?
- Increase confidence threshold
- Check Beam application logs
- May need better camera setup

## References

- **Kalman Filter Research:** "Stable Gaze Tracking with Filtering Based on Internet of Things" (MDPI Sensors 2022)
  - Constant Velocity model: 73.83% error variance reduction
  - Constant Acceleration model: Better with head movement
  
- **Beam Eye Tracker Documentation:** https://docs.beam.eyeware.tech/2.3.0/
  - Accuracy: 1.5° hardware limitation
  - 3D gaze vectors available via API
  - Head tracking: 6 DOF via HeadPose structure

---
*Last updated: 2026-12-03*
*EyeTrackerMouse Accuracy Enhancement Suite v1.0*
