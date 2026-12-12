namespace Sts2GazeBridge;

internal static class PlayZoneGeometry
{
    public static bool TryGetPoint(float left, float top, float width, float height, float threshold,
        out float x, out float y)
    {
        x = y = 0;
        if (!float.IsFinite(left) || !float.IsFinite(top) || !float.IsFinite(width) ||
            !float.IsFinite(height) || !float.IsFinite(threshold) || width <= 2 || height <= 0)
            return false;
        float bottom = Math.Min(top + height, threshold);
        if (!float.IsFinite(bottom) || bottom <= top + 2) return false;
        x = left + width / 2;
        y = top + (bottom - top) / 2;
        return float.IsFinite(x) && float.IsFinite(y) && y < threshold;
    }
}
