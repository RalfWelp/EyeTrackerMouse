namespace EyeTrackerMouse.Targeting;

internal sealed record SelectedCandidate(GameNode Node, int Position, int Count, bool Manual);

internal sealed class CandidateSelection
{
    private GameNode[] ranked = [];
    private string? screen;
    private string? selectedId;
    private string? anchorId;
    private string? latestGazeId;
    private long anchorFixationStart;
    private Fixation? latestFixation;
    private bool manual;

    public SelectedCandidate? Current
    {
        get
        {
            int index = Array.FindIndex(ranked, node => node.Id == selectedId);
            return index < 0 ? null : new SelectedCandidate(ranked[index], index + 1, ranked.Length, manual);
        }
    }

    public void Update(GameSnapshot snapshot, Fixation? fixation)
    {
        if (fixation is not Fixation gaze)
        {
            Reset();
            return;
        }
        if (!string.Equals(screen, snapshot.Screen, StringComparison.Ordinal))
            Reset();
        screen = snapshot.Screen;
        latestFixation = gaze;
        GameNode[] available = snapshot.Nodes.Where(node => node.Enabled)
            .GroupBy(node => node.Id, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
        GameNode[] byGaze = CandidateRanking.Rank(available, gaze.CenterX, gaze.CenterY, snapshot.Angular);
        if (byGaze.Length == 0)
        {
            Reset();
            return;
        }
        latestGazeId = byGaze[0].Id;
        if (manual && gaze.StartTicks > anchorFixationStart && byGaze[0].Id != anchorId)
            manual = false;
        if (manual)
        {
            var current = available.ToDictionary(node => node.Id, StringComparer.Ordinal);
            ranked = ranked.Where(node => current.ContainsKey(node.Id)).Select(node => current[node.Id]).ToArray();
            if (!ranked.Any(node => node.Id == selectedId)) manual = false;
        }
        if (!manual)
        {
            IEnumerable<GameNode> candidates = snapshot.Screen == "NCombatRoom" &&
                byGaze[0].Class == "NCardHolderHitbox"
                ? available.Where(node => node.Class == "NCardHolderHitbox")
                : available;
            ranked = candidates.OrderBy(node => node.Rect[0] + node.Rect[2] / 2)
                .ThenBy(node => node.Rect[1] + node.Rect[3] / 2)
                .ThenBy(node => node.Id, StringComparer.Ordinal).ToArray();
            selectedId = latestGazeId;
        }
    }

    /// <summary>
    /// Selection driven by a gaze-bound target (3D views, see <see cref="GazeDwell"/>) instead
    /// of a fixation. Rotation order and manual mode work as with fixations; manual mode ends
    /// when the gaze binds to a target other than the one it was bound to when rotating.
    /// </summary>
    public void UpdateBound(GameSnapshot snapshot, string? boundId)
    {
        if (!string.Equals(screen, snapshot.Screen, StringComparison.Ordinal))
            Reset();
        screen = snapshot.Screen;
        latestFixation = null;
        GameNode[] available = snapshot.Nodes.Where(node => node.Enabled)
            .GroupBy(node => node.Id, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
        if (boundId != null && !available.Any(node => node.Id == boundId)) boundId = null;
        if (boundId != null) latestGazeId = boundId;
        if (manual && boundId != null && boundId != anchorId)
            manual = false;
        if (manual)
        {
            var current = available.ToDictionary(node => node.Id, StringComparer.Ordinal);
            ranked = ranked.Where(node => current.ContainsKey(node.Id)).Select(node => current[node.Id]).ToArray();
            if (!ranked.Any(node => node.Id == selectedId)) manual = false;
        }
        if (manual) return;
        if (boundId == null)
        {
            string? keepScreen = screen;
            Reset();
            screen = keepScreen;
            return;
        }
        ranked = available.OrderBy(node => node.Rect[0] + node.Rect[2] / 2)
            .ThenBy(node => node.Rect[1] + node.Rect[3] / 2)
            .ThenBy(node => node.Id, StringComparer.Ordinal).ToArray();
        selectedId = boundId;
    }

    public void Rotate(int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (ranked.Length == 0 || (latestFixation == null && latestGazeId == null)) return;
        int index = Array.FindIndex(ranked, node => node.Id == selectedId);
        if (index < 0) return;
        int next = index + direction;
        if (next < 0 || next >= ranked.Length) return;
        if (!manual)
        {
            anchorId = latestGazeId;
            anchorFixationStart = latestFixation?.StartTicks ?? 0;
            manual = true;
        }
        selectedId = ranked[next].Id;
    }

    public void Reset()
    {
        ranked = [];
        screen = selectedId = anchorId = latestGazeId = null;
        latestFixation = null;
        manual = false;
    }
}
