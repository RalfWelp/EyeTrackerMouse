namespace EyeTrackerMouse;

internal sealed class CursorInputGate
{
    private bool configurationPageActive;
    private int modalCount;

    public bool IsBlocked => configurationPageActive || modalCount > 0;

    public void SetConfigurationPageActive(bool active) => configurationPageActive = active;

    public IDisposable EnterModal()
    {
        modalCount++;
        return new ModalScope(this);
    }

    private void LeaveModal()
    {
        if (modalCount <= 0) throw new InvalidOperationException("The cursor input gate has no active modal scope.");
        modalCount--;
    }

    private sealed class ModalScope(CursorInputGate owner) : IDisposable
    {
        private CursorInputGate? owner = owner;

        public void Dispose()
        {
            CursorInputGate? current = owner;
            if (current == null) return;
            owner = null;
            current.LeaveModal();
        }
    }
}
