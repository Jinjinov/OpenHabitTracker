using System.Diagnostics;

// The hash of the source a project is built from, as it is now. The script that publishes the project records the same hash,
// both from source-hash.ps1.
internal static class SourceHash
{
    // The source is the checkout the tests run from, unless another one is given.
    public static string Of(string project, string? sourceRoot = null)
    {
        DirectoryInfo? root = new(TestContext.CurrentContext.TestDirectory);

        while (root is not null && !File.Exists(Path.Combine(root.FullName, "OpenHabitTracker.sln")))
            root = root.Parent;

        Assert.That(root, Is.Not.Null, "The tests do not run from inside the source, so there is nothing to compare the build with");

        ProcessStartInfo start = new("pwsh", ["-NoProfile", "-File", Path.Combine(root!.FullName, "TestShared", "source-hash.ps1"), "-Project", project, "-SourceRoot", sourceRoot ?? root.FullName])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using Process process = Process.Start(start)!;

        Task<string> error = process.StandardError.ReadToEndAsync();
        string hash = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();

        Assert.That(process.ExitCode, Is.Zero, $"The source of {project} could not be hashed: {error.Result}");

        return hash;
    }
}
