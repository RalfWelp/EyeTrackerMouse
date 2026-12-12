namespace Sts2GazeBridge;

internal sealed class MouseGesture
{
    private bool pressed;
    private double startX;
    private double startY;
    private double maxDistanceSquared;
    private long startTicks;
    private long releaseTicks;
    private bool? lastDrag;

    public void Press(double x, double y, long ticks)
    {
        pressed = true;
        startX = x;
        startY = y;
        startTicks = ticks;
        maxDistanceSquared = 0;
        lastDrag = null;
    }

    public void Cancel()
    {
        pressed = false;
        lastDrag = null;
    }

    public void Move(double x, double y)
    {
        if (!pressed) return;
        double dx = x - startX;
        double dy = y - startY;
        maxDistanceSquared = Math.Max(maxDistanceSquared, dx * dx + dy * dy);
    }

    public void Release(double x, double y, long ticks, long frequency)
    {
        if (!pressed)
        {
            lastDrag = null;
            return;
        }
        Move(x, y);
        lastDrag = maxDistanceSquared > 64 || ticks - startTicks > frequency;
        releaseTicks = ticks;
        pressed = false;
    }

    public bool? LastDrag(long ticks, long frequency) =>
        lastDrag.HasValue && ticks >= releaseTicks && ticks - releaseTicks <= frequency / 4
            ? lastDrag : null;
}
