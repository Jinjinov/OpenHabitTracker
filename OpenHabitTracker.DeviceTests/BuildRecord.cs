using System.Collections.Concurrent;

namespace OpenHabitTracker.DeviceTests;

// The scripts record beside each build they make the hash of the source it is built from,
// and the tests refuse a build that is not made from the source as it is now.
// OHT_SOURCE_ROOT names the checkout to compare with when a script was given another one as its SourceRoot.
public static class BuildRecord
{
    // Each project is hashed once per run.
    private static readonly ConcurrentDictionary<string, string> CurrentSource = new();

    // The record is source-hash.txt in the folder; the script is the one that makes the build again.
    public static void AssertCurrent(string folder, string project, string script)
    {
        string record = Path.Combine(folder, "source-hash.txt");
        string current = CurrentSource.GetOrAdd(project, name => SourceHash.Of(name, Environment.GetEnvironmentVariable("OHT_SOURCE_ROOT")));

        Assert.That(File.Exists(record) && File.ReadAllText(record).Trim() == current, Is.True, $"The build in {folder} is not made from the current source; run Scripts/{script}");
    }
}
