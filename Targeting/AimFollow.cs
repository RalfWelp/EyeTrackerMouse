namespace EyeTrackerMouse.Targeting;

internal enum AimMoveDecision { Inactive, Unchanged, Move, InvalidTarget }

internal sealed class AimFollow
{
    private string? targetId;
    private Point? position;

    public AimMoveDecision Plan(GameSnapshot snapshot, SelectedCandidate? selected, bool active,
        IEnumerable<Rectangle> screens, out Point point)
    {
        point = default;
        if (!active || snapshot.Aim is not { IsSupported: true } aim || selected == null)
        {
            Reset();
            return AimMoveDecision.Inactive;
        }
        GameNode[] matches = aim.Targets.Where(node => node.Id == selected.Node.Id && node.Enabled).ToArray();
        if (matches.Length != 1 || !CandidateClick.TryGetPoint(matches[0], snapshot.Window, screens, out point))
        {
            Reset();
            return AimMoveDecision.InvalidTarget;
        }
        return targetId == selected.Node.Id && position == point ? AimMoveDecision.Unchanged : AimMoveDecision.Move;
    }

    public void Moved(string id, Point point)
    {
        targetId = id;
        position = point;
    }

    public void Reset()
    {
        targetId = null;
        position = null;
    }
}
