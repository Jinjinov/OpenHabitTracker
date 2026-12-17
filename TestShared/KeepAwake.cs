using System.Runtime.InteropServices;

// Keeps Windows from going to sleep for the whole run of the e2e and device tests, which a sleep would end
// with every test after it failing, the emulator offline and the browsers gone.
// Outside any namespace, so it covers every fixture of the assembly it is compiled into.
// Only the system is held, never the display, so the Windows ScreenTests still see the app's own display request.
// Windows ties the hold to the thread that asks for it, so a thread of its own keeps it from the first fixture to the last.
// On the Mac nothing is needed: a booted simulator and a Mac2 session keep it awake.
[SetUpFixture]
public class KeepAwake
{
    private const uint Continuous = 0x80000000;

    private const uint SystemRequired = 0x1;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    private readonly ManualResetEventSlim _released = new();

    private Thread? _holder;

    [OneTimeSetUp]
    public void Hold()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using ManualResetEventSlim held = new();
        bool holds = false;

        _holder = new Thread(() =>
        {
            // The previous state comes back, and zero when Windows refused the request.
            holds = SetThreadExecutionState(Continuous | SystemRequired) != 0;
            held.Set();

            _released.Wait();

            SetThreadExecutionState(Continuous);
        })
        { IsBackground = true, Name = nameof(KeepAwake) };

        _holder.Start();
        held.Wait();

        Assert.That(holds, Is.True, "Windows did not keep the system awake for the run");
    }

    [OneTimeTearDown]
    public void Release()
    {
        _released.Set();
        _holder?.Join();
        _released.Dispose();
    }
}
