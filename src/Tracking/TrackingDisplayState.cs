namespace EyeTrackerMouse;

internal sealed class TrackingDisplayState
{
    private string trackingStatus = "";
    private string gazeStatus = "";
    private string toggleText = "Enable cursor control (F8)";

    public event EventHandler? Changed;

    public string TrackingStatus { get => trackingStatus; set => Set(ref trackingStatus, value); }
    public string GazeStatus { get => gazeStatus; set => Set(ref gazeStatus, value); }
    public string ToggleText { get => toggleText; set => Set(ref toggleText, value); }

    private void Set(ref string field, string value)
    {
        if (field == value) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
