using Eyeware.BeamEyeTracker;
using System.Drawing;
using PointF = System.Drawing.PointF;

namespace EyeTrackerMouse;

internal sealed record StatusGazeSample(PointF Raw, PointF Corrected, TrackingConfidence Confidence, Rectangle Bounds);

internal sealed class TrackingGazeDisplayState(
    TrackingFreshness freshness, Func<long> timestamp, Func<bool> connected, Func<int> timeout)
{
    private StatusGazeSample? sample;

    public event EventHandler? Changed;

    public StatusGazeSample? Current =>
        connected() && freshness.IsFresh(timestamp(), timeout()) ? sample : null;

    public bool Set(StatusGazeSample value)
    {
        bool changed = sample != value;
        sample = value;
        if (changed) Changed?.Invoke(this, EventArgs.Empty);
        return changed;
    }

    public void Clear()
    {
        if (sample == null) return;
        sample = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
