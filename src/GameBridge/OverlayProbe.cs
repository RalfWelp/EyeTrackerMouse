namespace EyeTrackerMouse;

// Debug overlay drawing that is not part of a game snapshot (stage D2: visibility rays).

/// <summary>One visibility ray's target point in screen pixels; free means not blocked.</summary>
internal sealed record OverlayProbePoint(double X, double Y, bool Free);

/// <summary>Debug drawing for one target: ray target points and a label under its box.</summary>
internal sealed record OverlayProbe(double[] Rect, OverlayProbePoint[] Points, string Label);
