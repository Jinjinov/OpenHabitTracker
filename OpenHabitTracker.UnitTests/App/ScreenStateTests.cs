using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;
using OpenHabitTracker.UnitTests.Components;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class ScreenStateTests
{
    private FakeTimeProvider _clock = null!;

    private SettingsModel _settings = null!;

    private FakeScreen _screen = null!;

    private FakeAlarmSound _sound = null!;

    private ScreenState _sut = null!;

    private readonly List<TimerSession> _sessions = [];

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero));
        _clock.SetLocalTimeZone(TimeZoneInfo.Utc);

        _settings = new SettingsModel { TimerAlarm = true, TimerDim = TimerDim.BlackWithRemainingTime, TimerRingSeconds = 0 };

        _screen = new FakeScreen();
        _sound = new FakeAlarmSound();
        _sut = new ScreenState(_screen, _sound);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (TimerSession session in _sessions)
            session.Dispose();

        _sessions.Clear();
        _sut.Dispose();
    }

    // As the detail does: every change of the session updates the screen.
    private async Task<TimerSession> Add(TimeSpan? duration, Func<SettingsModel>? settings = null)
    {
        TimerSession session = TimerSession.Started(ContentType.Habit, _sessions.Count + 1, _clock.GetLocalNow().DateTime, () => duration, settings ?? (() => _settings), () => true, _clock);
        session.Changed += () => _sut.Update().GetAwaiter().GetResult();

        _sessions.Add(session);
        await _sut.Add(session);

        return session;
    }

    // What the user would see and hear: the host's wake lock and brightness, the overlay, and the sound, which follows the ringing.
    private (bool Awake, bool Dimmed, bool Overlay, bool Ringing) Screen()
    {
        Assert.That(_sound.IsRinging, Is.EqualTo(_sut.IsRinging), "the sound follows the ringing");

        return (_screen.IsAwake, _screen.IsDimmed, _sut.ShowsDimOverlay, _sound.IsRinging);
    }

    private static readonly (bool, bool, bool, bool) _released = (false, false, false, false);

    [Test]
    public async Task NoSession_NothingIsAwakeDimmedShownOrRinging()
    {
        await _sut.Update();

        Assert.Multiple(() =>
        {
            Assert.That(Screen(), Is.EqualTo(_released));
            Assert.That((_sut.ShowsRemainingTime, _sut.Remaining), Is.EqualTo((false, (TimeSpan?)null)));
        });
    }

    [Test]
    public async Task Running_TheScreenIsAwakeDimmedAndShowsTheRemainingTime()
    {
        await Add(TimeSpan.FromMinutes(5));

        _clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Multiple(() =>
        {
            Assert.That(Screen(), Is.EqualTo((true, true, true, false)));
            Assert.That((_sut.ShowsRemainingTime, _sut.Remaining), Is.EqualTo((true, (TimeSpan?)TimeSpan.FromSeconds(270))));
        });
    }

    [Test]
    public async Task Paused_ReleasesEverything()
    {
        TimerSession session = await Add(TimeSpan.FromMinutes(5));

        session.Pause();

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    [Test]
    public async Task Resumed_TakesTheScreenBack()
    {
        TimerSession session = await Add(TimeSpan.FromMinutes(5));

        session.Pause();
        session.Resume();

        Assert.That(Screen(), Is.EqualTo((true, true, true, false)));
    }

    [Test]
    public async Task Stopped_ReleasesEverything()
    {
        TimerSession session = await Add(TimeSpan.FromMinutes(5));

        session.Stop();

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    [Test]
    public async Task Ringing_KeepsTheScreenAwakeWithoutTheOverlayAtTheUsersBrightness()
    {
        await Add(TimeSpan.FromSeconds(10));

        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.That(Screen(), Is.EqualTo((true, false, false, true)));
    }

    [Test]
    public async Task EndWithoutTheAlarm_ReleasesEverything()
    {
        _settings.TimerAlarm = false;
        await Add(TimeSpan.FromSeconds(10));

        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    [Test]
    public async Task RingDurationRunningOut_ReleasesEverything()
    {
        _settings.TimerRingSeconds = 5;
        await Add(TimeSpan.FromSeconds(10));

        // One advance runs every due tick at its own end time, so the end and the ringing get one each.
        _clock.Advance(TimeSpan.FromSeconds(10));
        _clock.Advance(TimeSpan.FromSeconds(5));

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    [Test]
    public async Task Dismiss_WhileRinging_ReleasesEverything()
    {
        await Add(TimeSpan.FromSeconds(10));

        _clock.Advance(TimeSpan.FromSeconds(10));
        await _sut.Dismiss();

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    [Test]
    public async Task Input_RemovesTheOverlayAndTheDimmingAndKeepsTheScreenAwake()
    {
        await Add(TimeSpan.FromMinutes(5));

        await _sut.Input();

        (bool, bool, bool, bool) afterInput = Screen();

        _clock.Advance(TimerSession.DimAfter);

        Assert.Multiple(() =>
        {
            Assert.That(afterInput, Is.EqualTo((true, false, false, false)));
            Assert.That(Screen(), Is.EqualTo((true, true, true, false)));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Removed_ReleasesEverything(bool ringing)
    {
        TimerSession session = await Add(TimeSpan.FromSeconds(10));

        if (ringing)
            _clock.Advance(TimeSpan.FromSeconds(10));

        await _sut.Remove(session);

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    [Test]
    public async Task Disposed_ReleasesTheHost()
    {
        await Add(TimeSpan.FromMinutes(5));

        _sut.Dispose();

        Assert.That((_screen.IsAwake, _screen.IsDimmed), Is.EqualTo((false, false)));
    }

    [Test]
    public async Task Disposed_WhileRinging_StopsTheSound()
    {
        await Add(TimeSpan.FromSeconds(10));

        _clock.Advance(TimeSpan.FromSeconds(10));
        bool ringingBefore = _sound.IsRinging;

        _sut.Dispose();

        Assert.That((ringingBefore, _sound.IsRinging, _screen.IsAwake), Is.EqualTo((true, false, false)));
    }

    [Test]
    public async Task WithoutADuration_NothingIsAwakeDimmedOrShown()
    {
        await Add(null);

        _clock.Advance(TimeSpan.FromMinutes(5));

        Assert.That(Screen(), Is.EqualTo(_released));
    }

    // Any session that wants the screen keeps it, and the overlay shows the last one added that dims.
    [Test]
    public async Task TwoSessions_TheScreenFollowsAnyAndTheOverlayTheLastThatDims()
    {
        TimerSession first = await Add(TimeSpan.FromMinutes(5));
        _clock.Advance(TimeSpan.FromSeconds(30));
        TimerSession second = await Add(TimeSpan.FromMinutes(10));

        TimeSpan? remainingOfTheSecond = _sut.Remaining;

        second.Pause();

        TimeSpan? remainingOfTheFirst = _sut.Remaining;
        (bool, bool, bool, bool) withOnlyTheFirstRunning = Screen();

        await _sut.Remove(first);

        Assert.Multiple(() =>
        {
            Assert.That(remainingOfTheSecond, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(remainingOfTheFirst, Is.EqualTo(TimeSpan.FromSeconds(270)));
            Assert.That(withOnlyTheFirstRunning, Is.EqualTo((true, true, true, false)));
            Assert.That(Screen(), Is.EqualTo(_released));
        });
    }

    // A tick that changes nothing calls nothing, so the WebView is not asked for the wake lock every second.
    [Test]
    public async Task Ticks_CallTheHostOnlyWhenWhatIsWantedChanges()
    {
        IScreen screen = Substitute.For<IScreen>();
        IAlarmSound sound = Substitute.For<IAlarmSound>();
        _sut.Dispose();
        _sut = new ScreenState(screen, sound);

        await Add(TimeSpan.FromMinutes(5));
        _clock.Advance(TimeSpan.FromSeconds(30));

        await screen.Received(1).KeepAwake(true);
        await screen.Received(1).SetDimmed(true);
        Assert.That((screen.ReceivedCalls().Count(), sound.ReceivedCalls().Count()), Is.EqualTo((2, 0)));
    }

    // Every key in the app reaches Input, so without a timer it changes and renders nothing.
    [Test]
    public async Task Input_WithoutASession_RaisesNoChange()
    {
        int changes = 0;
        _sut.Changed += () => changes++;

        await _sut.Input();

        Assert.That(changes, Is.Zero);
    }

    [Test]
    public async Task Changed_IsRaisedOnEveryUpdate()
    {
        int changes = 0;
        _sut.Changed += () => changes++;

        await Add(TimeSpan.FromMinutes(5));
        _clock.Advance(TimeSpan.FromSeconds(3));

        Assert.That(changes, Is.EqualTo(4));
    }
}
