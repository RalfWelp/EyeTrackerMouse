namespace EyeTrackerMouse;

internal sealed class TrackingDisplayState
{
    private string trackingStatus = "";
    private string gazeStatus = "";
    private string toggleText = "Enable cursor control (F8)";
    private string instructions = "";
    private bool toggleAvailable = true;
    private bool reconnectAvailable = true;
    private bool holdMode;

    public event EventHandler? Changed;

    public string TrackingStatus { get => trackingStatus; set => Set(ref trackingStatus, value); }
    public string GazeStatus { get => gazeStatus; set => Set(ref gazeStatus, value); }
    public string ToggleText { get => toggleText; set => Set(ref toggleText, value); }
    public string Instructions { get => instructions; set => Set(ref instructions, value); }
    public bool ToggleAvailable { get => toggleAvailable; set => Set(ref toggleAvailable, value); }
    public bool ReconnectAvailable { get => reconnectAvailable; set => Set(ref reconnectAvailable, value); }
    public bool HoldMode { get => holdMode; set => Set(ref holdMode, value); }

    private void Set(ref bool field, bool value)
    {
        if (field == value) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Set(ref string field, string value)
    {
        if (field == value) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
