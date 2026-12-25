using System.Text;
using System.Text.Json;
using EyeTrackerMouse.Targeting;

bool drift = args.Length > 0 && args[0] == "--drift";
bool drgSelect = args.Length > 0 && args[0] == "--drg-select";
string[] arguments = drift || drgSelect ? args[1..] : args;
if (arguments.Length < 3 || arguments[0] != "--output")
{
    Console.Error.WriteLine("Usage: Replay [--drift | --drg-select] --output <new-report.csv> <session.jsonl> [session.jsonl ...]");
    return 2;
}

try
{
    if (drgSelect)
    {
        var results = arguments.Skip(2)
            .SelectMany(path => SkipForeignProfile(path, file => (IReadOnlyList<DrgSelectionResult>)[DrgSelectionReplay.Evaluate(file)]))
            .ToArray();
        var rows = results.SelectMany(result => result.Rows).ToArray();
        using (var writer = new StreamWriter(new FileStream(arguments[1], FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false)))
            DrgSelectionReplay.WriteCsv(writer, rows);
        Console.WriteLine($"Wrote {rows.Length} selection rows for {arguments.Length - 2} session(s).");
        Console.WriteLine();
        Console.WriteLine("Gaze at player hits, median offset from the crosshair (large and steady: tracker was off):");
        foreach (DrgGazeCheck check in results.Select(result => result.Check))
            Console.WriteLine($"  {check.InputFile}: {check.Minutes:0.0} min, {check.Hits} hits, {check.Onsets} onsets, " +
                              $"offset {check.OffsetXPx:0} / {check.OffsetYPx:0} px = {check.OffsetDeg:0.0}°");
        PrintDrgSummary(rows);
    }
    else if (drift)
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

// All sessions together: share of player hits whose enemy was the favourite, per horizon.
static void PrintDrgSummary(IReadOnlyList<DrgSelectionRow> rows)
{
    foreach (bool onsets in new[] { false, true })
    {
        var selected = rows.Where(row => row.OnsetsOnly == onsets).ToArray();
        if (selected.Length == 0) continue;
        int hits = selected.Where(row => row.HorizonMs == 0).GroupBy(row => row.Config).First().Sum(row => row.Hits);
        Console.WriteLine();
        Console.WriteLine($"{(onsets ? "Onsets (first hit after 1 s)" : "All player hits")}: {hits}; favourite rate at ms before the hit, changes/min");
        Console.WriteLine($"{"config",-30}" + string.Concat(DrgSelectionReplay.Horizons.Select(h => $"{h,7}")) + $"{"chg/min",9}");
        foreach (var config in selected.GroupBy(row => row.Config))
        {
            string rates = string.Concat(DrgSelectionReplay.Horizons.Select(horizon =>
            {
                var at = config.Where(row => row.HorizonMs == horizon).ToArray();
                int count = at.Sum(row => row.Hits);
                return count == 0 ? $"{"-",7}" : $"{(double)at.Sum(row => row.Favourite) / count,7:P0}";
            }));
            double minutes = config.Where(row => row.HorizonMs == 0).Average(row => row.FavouriteChangesPerMinute);
            Console.WriteLine($"{config.Key,-30}{rates}{minutes,9:0}");
        }
    }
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
