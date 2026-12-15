using EyeTrackerMouse.Targeting;

namespace EyeTrackerMouse;

internal sealed record RecorderVariantOption(DriftVariant Variant, string Label);

internal sealed class RecorderState
{
    private string directory;
    private bool includeGame = true;
    private DriftVariant variant = DriftVariant.SteadyStart;
    private bool optionsEnabled = true;
    private bool startEnabled;
    private bool stopEnabled;
    private bool interactive = true;
    private string status = "";

    public RecorderState(string directory) => this.directory = directory;

    public static IReadOnlyList<RecorderVariantOption> Variants { get; } =
    [
        new(DriftVariant.SteadyStart, "Steady Start"), new(DriftVariant.DriftCompass, "Drift Compass"),
        new(DriftVariant.DriftPilot, "Drift Pilot"), new(DriftVariant.GazeMap, "Gaze Map"),
        new(DriftVariant.HeadCompass, "Head Compass"), new(DriftVariant.SilentAlign, "Silent Align (experimental)")
    ];

    public event EventHandler? Changed;
    public string Directory { get => directory; set => Set(ref directory, value); }
    public bool IncludeGame { get => includeGame; set => Set(ref includeGame, value); }
    public DriftVariant Variant
    {
        get => variant;
        set
        {
            if (!Variants.Any(option => option.Variant == value))
                throw new ArgumentOutOfRangeException(nameof(value), "Unsupported recording variant.");
            Set(ref variant, value);
        }
    }
    public bool OptionsEnabled { get => optionsEnabled; set => Set(ref optionsEnabled, value); }
    public bool StartEnabled { get => startEnabled; set => Set(ref startEnabled, value); }
    public bool StopEnabled { get => stopEnabled; set => Set(ref stopEnabled, value); }
    public bool Interactive { get => interactive; set => Set(ref interactive, value); }
    public string Status { get => status; set => Set(ref status, value); }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
