using System.Drawing;

namespace EyeTrackerMouse;

internal static class ManualGazeCorrection
{
    public static double Multiplier(double input, int leftGainPercent, int rightGainPercent, int expo)
    {
        double t = Math.Clamp(input, 0, 1);
        double distance = Math.Abs(2 * t - 1);
        double edgeGain = (t < 0.5 ? leftGainPercent : rightGainPercent) / 100.0;
        return 1 + (edgeGain - 1) * Math.Pow(distance, Math.Pow(4, expo / 100.0));
    }

    public static double MapPosition(double input, int leftGainPercent, int rightGainPercent, int expo)
    {
        double t = Math.Clamp(input, 0, 1);
        return 0.5 + (t - 0.5) * Multiplier(t, leftGainPercent, rightGainPercent, expo);
    }

    public static PointF Correct(PointF point, Rectangle screen, AppSettings settings)
    {
        if (!screen.Contains(Point.Round(point))) return point;
        if (screen.Width < 2 || screen.Height < 2) throw new InvalidDataException("Screen is too small for manual correction.");
        double x = (point.X - screen.Left) / (screen.Width - 1.0);
        double y = (point.Y - screen.Top) / (screen.Height - 1.0);
        double correctedX = MapPosition(x, settings.ManualXLeftGainPercent, settings.ManualXRightGainPercent, settings.ManualXExpo);
        double correctedY = MapPosition(y, settings.ManualYLeftGainPercent, settings.ManualYRightGainPercent, settings.ManualYExpo);
        return new PointF(
            (float)(screen.Left + Math.Clamp(correctedX, 0, 1) * (screen.Width - 1)),
            (float)(screen.Top + Math.Clamp(correctedY, 0, 1) * (screen.Height - 1)));
    }
}
