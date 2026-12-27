using System.Text.Json;

namespace OpenHabitTracker.DeviceTests;

// The Mac keeps the crash reports of its own apps and of the simulator's in one folder, named after the process,
// and every build of the app runs as the same process. The first line of a report is JSON that names the app's bundle id.
public static class AppleCrashReports
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "DiagnosticReports");

    // The app's newest report written since the moment, or null.
    public static string? Newest(string bundleId, DateTime since)
    {
        if (!Directory.Exists(Folder))
            return null;

        return new DirectoryInfo(Folder).GetFiles("OpenHT-*.ips")
            .Where(report => report.LastWriteTime >= since)
            .OrderByDescending(report => report.LastWriteTime)
            .Select(report => File.ReadAllText(report.FullName))
            .FirstOrDefault(report => IsOf(report, bundleId));
    }

    // A report that names no app counts too, so a crash is never missed.
    private static bool IsOf(string report, string bundleId)
    {
        try
        {
            using JsonDocument header = JsonDocument.Parse(report.Split('\n', 2)[0]);

            return !header.RootElement.TryGetProperty("bundleID", out JsonElement reported) || reported.GetString() == bundleId;
        }
        catch (JsonException)
        {
            return true;
        }
    }
}
