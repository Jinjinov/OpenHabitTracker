using Microsoft.JSInterop;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenHabitTracker.Blazor;

namespace OpenHabitTracker.UnitTests.Components;

// The audio element itself is in the end-to-end tests; here only what reaches it.
[TestFixture]
public class AlarmSoundTests
{
    private IJsInterop _jsInterop = null!;

    private AlarmSound _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _jsInterop = Substitute.For<IJsInterop>();
        _sut = new AlarmSound(_jsInterop);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SetRinging_StartsOrStopsTheSoundInTheBrowser(bool ringing)
    {
        await _sut.SetRinging(ringing);

        await _jsInterop.Received(1).SetAlarm(ringing);
        await _jsInterop.DidNotReceive().SetAlarm(!ringing);
    }

    // On Blazor Server the stop on closing can come after the circuit is gone.
    [Test]
    public void SetRinging_AfterTheCircuitIsGone_RaisesNothing()
    {
        _jsInterop.SetAlarm(Arg.Any<bool>()).Throws(new JSDisconnectedException("gone"));

        Assert.DoesNotThrowAsync(() => _sut.SetRinging(false));
    }

    [Test]
    public void SetRinging_AnotherFailure_IsRaised()
    {
        _jsInterop.SetAlarm(Arg.Any<bool>()).Throws(new JSException("broken"));

        Assert.ThrowsAsync<JSException>(() => _sut.SetRinging(true));
    }
}
