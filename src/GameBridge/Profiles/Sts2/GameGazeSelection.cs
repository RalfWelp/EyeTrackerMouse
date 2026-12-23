using System.Drawing;
using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed class GameGazeSelection(long frequency)
{
    private readonly FixationDetector fixationDetector = new(frequency);
    private readonly CandidateSelection selection = new();
    private readonly AimFollow aimFollow = new();
    private Fixation? lastFixation;
    private string? aimId;

    public long LastGazeTicks { get; private set; }
    public string? Screen { get; private set; }
    public GameSnapshot? Snapshot { get; private set; }
    public SelectedCandidate? Current => selection.Current;

    public void AddGaze(PointF raw, FixationConfidence confidence, long now)
    {
        if (confidence is not (FixationConfidence.Medium or FixationConfidence.High) ||
            !float.IsFinite(raw.X) || !float.IsFinite(raw.Y))
        {
            ClearGaze();
            return;
        }
        LastGazeTicks = now;
        lastFixation = fixationDetector.Add(new FixationInput(now, raw.X, raw.Y, confidence)) ?? lastFixation;
    }

    public void ClearGaze()
    {
        fixationDetector.Complete();
        lastFixation = null;
        LastGazeTicks = 0;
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
            Snapshot = null;
            aimFollow.Reset();
            aimId = snapshot.Aim?.Id;
        }

        Fixation? gaze = fixationDetector.Current ?? lastFixation;
        if (LastGazeTicks == 0 || (now - LastGazeTicks) / (double)frequency > 0.2)
            ClearGaze();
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
