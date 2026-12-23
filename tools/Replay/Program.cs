using System.Text;
using System.Text.Json;
using EyeTrackerMouse.Targeting;

bool drift = args.Length > 0 && args[0] == "--drift";
string[] arguments = drift ? args[1..] : args;
if (arguments.Length < 3 || arguments[0] != "--output")
{
    Console.Error.WriteLine("Usage: Replay [--drift] --output <new-report.csv> <session.jsonl> [session.jsonl ...]");
    return 2;
}

try
{
    if (drift)
    {
        var rows = arguments.Skip(2).SelectMany(path => SkipForeignProfile(path, ReplayEngine.EvaluateDrift)).ToArray();
        using var writer = new StreamWriter(new FileStream(arguments[1], FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false));
        DriftReplay.WriteCsv(writer, rows);
        if (rows.Any(row => row.UnknownGestures > 0))
            Console.Error.WriteLine("Warning: unknown gestures are excluded from click training and scoring.");
        Console.WriteLine($"Wrote {rows.Length} drift result rows for {arguments.Length - 2} session(s).");
    }
    else
    {
        var rows = arguments.Skip(2).SelectMany(path => SkipForeignProfile(path, ReplayEngine.Evaluate)).ToArray();
        using var writer = new StreamWriter(new FileStream(arguments[1], FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false));
        ReplayEngine.WriteCsv(writer, rows);
        Console.WriteLine($"Wrote {rows.Length} result rows for {arguments.Length - 2} session(s).");
    }
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
                           JsonException or ArgumentException or InvalidOperationException or NotSupportedException or KeyNotFoundException)
{
    Console.Error.WriteLine($"Replay failed: {ex.Message}");
    return 1;
}

// Sessions of other game profiles are skipped with a message instead of failing the run.
static IReadOnlyList<T> SkipForeignProfile<T>(string path, Func<string, IReadOnlyList<T>> evaluate)
{
    try { return evaluate(path); }
    catch (UnsupportedGameProfileException ex)
    {
        Console.Error.WriteLine($"Skipped {Path.GetFileName(path)}: {ex.Message}");
        return [];
    }
}
