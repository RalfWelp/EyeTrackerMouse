using System.Drawing;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class GameGazeSelection(long frequency)
{
    private readonly FixationDetector fixationDetector = new(frequency);
    private readonly CandidateSelection selection = new();
    private readonly AimFollow aimFollow = new();
    // 3D views (DRG): gaze binding instead of fixations, on lightly averaged raw gaze.
    private readonly GazeDwell dwell = new(frequency);
    private readonly Queue<(long Ticks, float X, float Y)> recentGaze = new();
    private static readonly double RecentGazeSeconds = 0.04;
    private Fixation? lastFixation;
    private string? aimId;

    public long LastGazeTicks { get; private set; }
    public string? Screen { get; private set; }
    public GameSnapshot? Snapshot { get; private set; }
    public SelectedCandidate? Current => selection.Current;
    /// <summary>Subtracted from the raw gaze in 3D views (the running offset from player hits), or null.</summary>
    public (double X, double Y)? GazeOffset { get; set; }

    public void AddGaze(PointF raw, FixationConfidence confidence, long now)
    {
        if (confidence is not (FixationConfidence.Medium or FixationConfidence.High) ||
            !float.IsFinite(raw.X) || !float.IsFinite(raw.Y))
        {
            ClearGaze();
            return;
        }
        LastGazeTicks = now;
        recentGaze.Enqueue((now, raw.X, raw.Y));
        while (recentGaze.Count > 0 && (now - recentGaze.Peek().Ticks) / (double)frequency > RecentGazeSeconds)
            recentGaze.Dequeue();
        lastFixation = fixationDetector.Add(new FixationInput(now, raw.X, raw.Y, confidence)) ?? lastFixation;
    }

    public void ClearGaze()
    {
        fixationDetector.Complete();
        lastFixation = null;
        LastGazeTicks = 0;
        recentGaze.Clear();
        dwell.Reset();
        Snapshot = null;
        aimFollow.Reset();
        selection.Reset();
    }

    public void ClearContext()
    {
        Screen = null;
        aimId = null;
        ClearGaze();
    }

    public void Update(GameSnapshot snapshot, long now)
    {
        if (!string.Equals(Screen, snapshot.Screen, StringComparison.Ordinal))
        {
            ClearGaze();
            Screen = snapshot.Screen;
            aimId = snapshot.Aim?.Id;
        }
        else if (!string.Equals(aimId, snapshot.Aim?.Id, StringComparison.Ordinal))
        {
            selection.Reset();
            dwell.Reset();
            Snapshot = null;
            aimFollow.Reset();
            aimId = snapshot.Aim?.Id;
        }

        Fixation? gaze = fixationDetector.Current ?? lastFixation;
        if (LastGazeTicks == 0 || (now - LastGazeTicks) / (double)frequency > 0.2)
            ClearGaze();
        else if (snapshot.Angular is AngularTargets angular)
        {
            // Mean of the raw gaze of the last 40 ms: binds the target the gaze is on or
            // follows, without waiting for a fixation.
            double x = recentGaze.Average(sample => sample.X), y = recentGaze.Average(sample => sample.Y);
            if (GazeOffset is (double offsetX, double offsetY)) { x -= offsetX; y -= offsetY; }
            GameNode[] available = snapshot.Nodes.Where(node => node.Enabled).ToArray();
            string? nearest = CandidateRanking.Rank(available, x, y, angular).FirstOrDefault()?.Id;
            var ids = available.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
            selection.UpdateBound(snapshot, dwell.Update(now, nearest, ids.Contains));
            Snapshot = snapshot;
        }
        else if (gaze is not Fixation fix ||
            ((now - fix.EndTicks) / (double)frequency > 0.5 && selection.Current?.Manual != true))
            selection.Reset();
        else if (snapshot.Aim is { IsSupported: false })
            selection.Reset();
        else
        {
            GameSnapshot rankedSnapshot = snapshot.Aim is GameAim aim
                ? snapshot with { Nodes = aim.Targets }
                : snapshot;
            selection.Update(rankedSnapshot, gaze);
            Snapshot = snapshot;
        }
    }

    public void Rotate(int direction) => selection.Rotate(direction);
    public void ResetSelection() => selection.Reset();
    public void ResetAimFollow() => aimFollow.Reset();
    public AimMoveDecision PlanAim(GameSnapshot snapshot, SelectedCandidate? target, bool active,
        IEnumerable<Rectangle> screens, out Point point) =>
        aimFollow.Plan(snapshot, target, active, screens, out point);
    public void AimMoved(string id, Point point) => aimFollow.Moved(id, point);
}
