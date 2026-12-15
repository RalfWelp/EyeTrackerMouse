namespace EyeTrackerMouse;

internal sealed class NavigationState(int pageCount)
{
    public int Index { get; private set; }

    public event EventHandler? Changed;

    public bool Select(int index)
    {
        if (index < 0 || index >= pageCount || index == Index) return false;
        Index = index;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
