using Microsoft.JSInterop;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenHabitTracker.Blazor;

namespace OpenHabitTracker.UnitTests.Components;

// The browser side of the wake lock is in the end-to-end tests; here only what reaches it.
[TestFixture]
public class BrowserScreenTests
{
    private IJsInterop _jsInterop = null!;

    private BrowserScreen _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _jsInterop = Substitute.For<IJsInterop>();
        _sut = new BrowserScreen(_jsInterop);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task KeepAwake_AsksTheBrowserForTheWakeLockOrLetsItGo(bool keepAwake)
    {
        await _sut.KeepAwake(keepAwake);

        await _jsInterop.Received(1).SetWakeLock(keepAwake);
        await _jsInterop.DidNotReceive().SetWakeLock(!keepAwake);
    }

    // On Blazor Server the release on closing can come after the circuit is gone.
    [Test]
    public async Task KeepAwake_AfterTheCircuitIsGone_RaisesNothing()
    {
        _jsInterop.SetWakeLock(Arg.Any<bool>()).Throws(new JSDisconnectedException("gone"));

        await Assert.DoesNotThrowAsync(() => _sut.KeepAwake(false));
    }

    [Test]
    public async Task KeepAwake_AnotherFailure_IsRaised()
    {
        _jsInterop.SetWakeLock(Arg.Any<bool>()).Throws(new JSException("broken"));

        await Assert.ThrowsAsync<JSException>(() => _sut.KeepAwake(true));
    }

    // A web page has no brightness API, so the dim overlay alone dims the screen.
    [TestCase(true)]
    [TestCase(false)]
    public async Task SetDimmed_ReachesNothingInTheBrowser(bool dimmed)
    {
        await _sut.SetDimmed(dimmed);

        Assert.That(_jsInterop.ReceivedCalls(), Is.Empty);
    }
}
