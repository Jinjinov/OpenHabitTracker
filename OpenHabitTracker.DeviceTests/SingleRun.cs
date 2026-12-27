// Ends a device run at its start when another one is running on this machine: they share the Appium server, the installed app and its data.
// Outside any namespace, so it covers every fixture of the assembly.
[SetUpFixture]
public class SingleRun
{
    private static readonly string LockFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenHabitTracker.DeviceTests", "running.lock");

    private FileStream? _lock;

    // Held open for the whole run. The system closes the file when the process ends, so a killed run leaves nothing locked.
    [OneTimeSetUp]
    public void Lock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LockFile)!);

        try
        {
            _lock = new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException exception)
        {
            Assert.Fail($"Another device run is going on; start this one when it has ended ({exception.Message})");
        }
    }

    [OneTimeTearDown]
    public void Unlock()
    {
        _lock?.Dispose();
    }
}
