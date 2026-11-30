using BeamPoint = Eyeware.BeamEyeTracker.Point;

namespace EyeTrackerMouse;

internal sealed class CursorController
{
    public double Smoothing { get; set; } = 0.35;

    private double filteredX;
    private double filteredY;
    private bool filterInitialized;

    public bool Move(BeamPoint point, out int error)
    {
        if (!filterInitialized)
        {
            filteredX = point.X;
            filteredY = point.Y;
            filterInitialized = true;
        }
        else
        {
            filteredX += Smoothing * (point.X - filteredX);
            filteredY += Smoothing * (point.Y - filteredY);
        }

        return WindowsInput.SetCursorPosition(
            (int)Math.Round(filteredX), (int)Math.Round(filteredY), out error);
    }

    public void Reset() => filterInitialized = false;
}
