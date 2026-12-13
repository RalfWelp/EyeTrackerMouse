using System.Globalization;

namespace EyeTrackerMouse;

internal static class FilenameFormats
{
    public static string Timestamp(DateTime dateTime) =>
        dateTime.ToString("yyyy_MM_dd_HH_mm_ss", CultureInfo.InvariantCulture);
}
