namespace EyeTrackerMouse;

internal sealed class GameInteractionState
{
    public bool SelectionRequested { get; private set; }
    public bool ClicksRequested { get; private set; }
    public bool Recording { get; private set; }

    public bool ToggleSelection()
    {
        SelectionRequested = !SelectionRequested;
        if (!SelectionRequested) DisableClicks();
        return SelectionRequested;
    }

    public void StopSelection()
    {
        SelectionRequested = false;
        DisableClicks();
    }

    public bool ToggleClicks()
    {
        if (!SelectionRequested || Recording) return false;
        ClicksRequested = !ClicksRequested;
        return true;
    }

    public void DisableClicks() => ClicksRequested = false;

    public void SetRecording(bool active)
    {
        Recording = active;
        if (active) DisableClicks();
    }
}
