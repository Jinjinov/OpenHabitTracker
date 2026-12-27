using System.Security.Cryptography;

// Ends the run at its start when http://localhost serves anything but a publish of the current source.
// Outside any namespace, so it covers every fixture of the assembly.
[SetUpFixture]
public class ServedBuild
{
    private const string Publish = "publish it with OpenHabitTracker.EndToEndTests/Scripts/publish-to-iis.ps1";

    [OneTimeSetUp]
    public async Task CheckItIsTheCurrentSource()
    {
        string record = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenHabitTracker.EndToEndTests", "iis-build.txt");
        Assert.That(File.Exists(record), Is.True, $"Nothing records what http://localhost serves; {Publish}");

        string[] published = await File.ReadAllLinesAsync(record);

        using HttpClient client = new();
        byte[] manifest = await client.GetByteArrayAsync("http://localhost/service-worker-assets.js");

        Assert.That(Convert.ToHexString(SHA256.HashData(manifest)), Is.EqualTo(published[1]), $"http://localhost serves another build than the script published last; {Publish}");
        Assert.That(SourceHash.Of("OpenHabitTracker.Blazor.Wasm"), Is.EqualTo(published[0]), $"The source has changed since http://localhost was published; {Publish}");
    }
}
