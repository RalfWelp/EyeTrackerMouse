using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal interface IGameBridgeOverlay : IDisposable
{
    bool Visible { get; }
    void Show();
    void Hide();
    void UpdateSnapshot(GameSnapshot snapshot, GameClick? click, SelectedCandidate? selection = null,
        IReadOnlyList<OverlayProbe>? probes = null, long dataTicks = 0, string? status = null);
}

internal interface ISelectionOverlay : IDisposable
{
    bool Visible { get; }
    void Hide();
    void UpdateSelection(SelectedCandidate selection, GameWindow window, AppSettings settings);
}

internal interface IGameBridgeOverlayFactory
{
    IGameBridgeOverlay CreateDebugOverlay();
    ISelectionOverlay CreateSelectionOverlay();
}
