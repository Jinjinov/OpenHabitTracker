using System.Runtime.InteropServices;

namespace OpenHabitTracker.EndToEndTests.Smoke;

// Windows reports a request to keep the system awake in its execution state, which any process can read.
// The state is the whole system's, so another program's request would also pass; KeepAwake is what holds it during a run.
[TestFixture]
public class KeepAwakeTests
{
    private const int SystemExecutionState = 16;

    private const uint SystemRequired = 0x1;

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int informationLevel, nint inputBuffer, uint inputBufferLength, out uint outputBuffer, uint outputBufferLength);

    [Test]
    public void Run_OnWindows_KeepsTheSystemAwake()
    {
        Assume.That(OperatingSystem.IsWindows(), Is.True, "Only Windows has this execution state");

        Assert.That(CallNtPowerInformation(SystemExecutionState, 0, 0, out uint state, sizeof(uint)), Is.Zero, "Windows did not report its execution state");

        Assert.That(state & SystemRequired, Is.EqualTo(SystemRequired), "Nothing keeps the system awake during the run");
    }
}
