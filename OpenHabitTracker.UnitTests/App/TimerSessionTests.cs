using Microsoft.Extensions.Time.Testing;
using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class TimerSessionTests
{
    private FakeTimeProvider _clock = null!;

    private SettingsModel _settings = null!;

    private TimeSpan? _duration;

    private bool _isRunningInData;

    private TimerSession? _session;

    private readonly List<string> _events = [];

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero));
        _clock.SetLocalTimeZone(TimeZoneInfo.Utc);

        _settings = new SettingsModel();
        _duration = TimeSpan.FromSeconds(10);
        _isRunningInData = true;
    }

    [TearDown]
    public void TearDown()
    {
        _session?.Dispose();
        _session = null;
        _events.Clear();
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    private static TimeSpan Seconds(double seconds) => TimeSpan.FromSeconds(seconds);

    private TimerSession Listen(TimerSession session)
    {
        session.Paused += at => _events.Add($"paused {at:HH:mm:ss}");
        session.Resumed += at => _events.Add($"resumed {at:HH:mm:ss}");
        session.Restarted += at => _events.Add($"restarted {at:HH:mm:ss}");
        session.Completed += () => _events.Add("completed");

        _session = session;

        return session;
    }

    private TimerSession Start()
    {
        return Listen(TimerSession.Started(ContentType.Habit, 7, Now, () => _duration, () => _settings, () => _isRunningInData, _clock));
    }

    private TimerSession Restore(DateTime startedAt, DateTime? pausedAt = null)
    {
        return Listen(TimerSession.Restored(ContentType.Task, 8, startedAt, pausedAt, () => _duration, () => _settings, () => _isRunningInData, _clock));
    }

    private void Configure(bool alarm, TimerDim dim, int ringSeconds = 0)
    {
        _settings.TimerAlarm = alarm;
        _settings.TimerDim = dim;
        _settings.TimerRingSeconds = ringSeconds;
    }

    private static (bool Awake, bool Dim, bool Ringing) Screen(TimerSession session) => (session.WantsAwake, session.WantsDim, session.IsRinging);

    private static readonly (bool, bool, bool) _released = (false, false, false);

    // --- start and end ---

    [Test]
    public void Started_KnowsItsItemAndElapsedFollowsTheClock()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(3));

        Assert.Multiple(() =>
        {
            Assert.That((session.ContentType, session.Id), Is.EqualTo((ContentType.Habit, 7L)));
            Assert.That(session.State, Is.EqualTo(TimerState.Running));
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(3)));
            Assert.That(session.Remaining, Is.EqualTo(Seconds(7)));
        });
    }

    [Test]
    public void Tick_OneSecondBeforeTheDuration_HasNotEnded()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(9));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Running));
            Assert.That(_events, Is.Empty);
        });
    }

    [Test]
    public void Tick_AtTheDuration_EndsAndRaisesCompletedOnce()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(10));
        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(10)));
            Assert.That(session.Remaining, Is.EqualTo(TimeSpan.Zero));
            Assert.That(_events, Is.EqualTo(new[] { "completed" }));
        });
    }

    [Test]
    public void Started_WithoutADuration_NeverEndsRingsKeepsAwakeOrDims()
    {
        _duration = null;
        Configure(alarm: true, TimerDim.BlackWithRemainingTime);

        TimerSession session = Start();

        _clock.Advance(TimeSpan.FromHours(10));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Running));
            Assert.That(session.Elapsed, Is.EqualTo(TimeSpan.FromHours(10)));
            Assert.That(session.Remaining, Is.Null);
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(_events, Is.Empty);
        });
    }

    private static IEnumerable<TestCaseData> AlarmAndDimCases()
    {
        foreach (bool alarm in new[] { false, true })
            foreach (TimerDim dim in Enum.GetValues<TimerDim>())
                yield return new TestCaseData(alarm, dim).SetArgDisplayNames(alarm ? "alarm" : "no alarm", dim.ToString());
    }

    [TestCaseSource(nameof(AlarmAndDimCases))]
    public void Screen_AfterTheStartAndAfterTheEnd_FollowsTheAlarmAndTheDimming(bool alarm, TimerDim dim)
    {
        Configure(alarm, dim);

        TimerSession session = Start();

        (bool, bool, bool) afterStart = Screen(session);
        bool showsRemainingTime = session.ShowsRemainingTime;

        _clock.Advance(Seconds(10));

        Assert.Multiple(() =>
        {
            Assert.That(afterStart, Is.EqualTo((alarm || dim != TimerDim.Off, dim != TimerDim.Off, false)));
            Assert.That(showsRemainingTime, Is.EqualTo(dim == TimerDim.BlackWithRemainingTime));
            Assert.That(Screen(session), Is.EqualTo((alarm, false, alarm)));
        });
    }

    // --- pause and resume ---

    [Test]
    public void Pause_ReleasesTheScreenAndFreezesTheElapsedTime()
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Start();

        _clock.Advance(Seconds(4));
        session.Pause();
        _clock.Advance(Seconds(100));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Paused));
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(4)));
            Assert.That(session.PausedAt, Is.EqualTo(Now.AddSeconds(-100)));
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(_events, Is.EqualTo(new[] { "paused 09:00:04" }));
        });
    }

    [Test]
    public void Resume_TakesTheScreenBackAndContinuesFromThePausedTime()
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Start();
        DateTime startedAt = session.StartedAt;

        _clock.Advance(Seconds(4));
        session.Pause();
        _clock.Advance(Seconds(100));
        session.Resume();

        (bool, bool, bool) afterResume = Screen(session);

        _clock.Advance(Seconds(2));

        Assert.Multiple(() =>
        {
            Assert.That(afterResume, Is.EqualTo((true, true, false)));
            Assert.That(session.State, Is.EqualTo(TimerState.Running));
            Assert.That(session.StartedAt, Is.EqualTo(startedAt.AddSeconds(100)));
            Assert.That(session.PausedAt, Is.Null);
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(6)));
            Assert.That(_events, Is.EqualTo(new[] { "paused 09:00:04", "resumed 09:01:44" }));
        });
    }

    [Test]
    public void Resume_EndsAtTheDurationLeavingThePauseOut()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(4));
        session.Pause();
        _clock.Advance(Seconds(100));
        session.Resume();
        _clock.Advance(Seconds(5));

        TimerState beforeTheEnd = session.State;

        _clock.Advance(Seconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(beforeTheEnd, Is.EqualTo(TimerState.Running));
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
        });
    }

    [Test]
    public void PauseAndResume_InTheWrongState_DoNothing()
    {
        TimerSession session = Start();

        session.Resume();
        session.Pause();
        session.Pause();

        Assert.That(_events, Is.EqualTo(new[] { "paused 09:00:00" }));
    }

    // --- reset ---

    [TestCase(false)]
    [TestCase(true)]
    public void Reset_RunsFromZeroAndDims(bool paused)
    {
        Configure(alarm: false, TimerDim.Black);
        TimerSession session = Start();

        _clock.Advance(Seconds(4));
        session.Input();

        if (paused)
            session.Pause();

        _clock.Advance(Seconds(2));
        session.Reset();

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Running));
            Assert.That(session.Elapsed, Is.EqualTo(TimeSpan.Zero));
            Assert.That((session.StartedAt, session.PausedAt), Is.EqualTo((Now, (DateTime?)null)));
            Assert.That(Screen(session), Is.EqualTo((true, true, false)));
            Assert.That(_events.Last(), Is.EqualTo("restarted 09:00:06"));
        });

        _clock.Advance(Seconds(9));

        Assert.That(session.State, Is.EqualTo(TimerState.Running));
    }

    // --- stop ---

    [Test]
    public void Stop_BeforeTheEnd_ReleasesEverythingWithoutRinging()
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Start();

        _clock.Advance(Seconds(4));
        session.Stop();
        _clock.Advance(Seconds(30));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(4)));
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(_events, Is.EqualTo(new[] { "completed" }));
        });
    }

    [Test]
    public void Stop_WhilePaused_KeepsTheElapsedTimeOfThePause()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(4));
        session.Pause();
        _clock.Advance(Seconds(100));
        session.Stop();

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(4)));
            Assert.That(_events, Is.EqualTo(new[] { "paused 09:00:04", "completed" }));
        });
    }

    [Test]
    public void Stop_AfterTheEnd_DoesNotCompleteAgain()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(10));
        session.Stop();

        Assert.That(_events, Is.EqualTo(new[] { "completed" }));
    }

    // --- the end and the alarm ---

    [TestCase(TimerDim.Off)]
    [TestCase(TimerDim.BlackWithRemainingTime)]
    public void End_WithoutTheAlarm_ReleasesEverything(TimerDim dim)
    {
        Configure(alarm: false, dim);
        TimerSession session = Start();

        _clock.Advance(Seconds(10));

        Assert.That(Screen(session), Is.EqualTo(_released));
    }

    [Test]
    public void End_WithTheAlarm_RingsWithoutTheOverlayAndKeepsAwakeUntilTheRingingStops()
    {
        Configure(alarm: true, TimerDim.Black, ringSeconds: 5);
        TimerSession session = Start();

        _clock.Advance(Seconds(10));

        (bool, bool, bool) atTheEnd = Screen(session);

        _clock.Advance(Seconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(atTheEnd, Is.EqualTo((true, false, true)));
            Assert.That(Screen(session), Is.EqualTo(_released));
        });
    }

    [Test]
    public void Ringing_UntilDismissed_StillRingsHoursLater()
    {
        Configure(alarm: true, TimerDim.Off, ringSeconds: 0);
        TimerSession session = Start();

        _clock.Advance(Seconds(10));
        _clock.Advance(TimeSpan.FromHours(3));

        Assert.That(Screen(session), Is.EqualTo((true, false, true)));
    }

    [TestCase(1)]
    [TestCase(300)]
    public void Ringing_ForSomeSeconds_StopsAfterExactlyThatLong(int ringSeconds)
    {
        Configure(alarm: true, TimerDim.Off, ringSeconds);
        TimerSession session = Start();

        _clock.Advance(Seconds(10));
        _clock.Advance(Seconds(ringSeconds - 1));

        bool ringingOneSecondBefore = session.IsRinging;

        _clock.Advance(Seconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(ringingOneSecondBefore, Is.True);
            Assert.That(Screen(session), Is.EqualTo(_released));
        });
    }

    // The ring duration is read when the ringing would stop, not when it starts.
    [Test]
    public void Ringing_DurationChangedWhileRinging_StopsByTheNewOne()
    {
        Configure(alarm: true, TimerDim.Off, ringSeconds: 0);
        TimerSession session = Start();

        _clock.Advance(Seconds(10));
        _clock.Advance(Seconds(4));
        _settings.TimerRingSeconds = 5;
        _clock.Advance(Seconds(1));

        Assert.That(session.IsRinging, Is.False);
    }

    [Test]
    public void Dismiss_WhileRinging_StopsTheRingingAndReleasesEverything()
    {
        Configure(alarm: true, TimerDim.Black, ringSeconds: 0);
        TimerSession session = Start();

        _clock.Advance(Seconds(10));
        session.Dismiss();

        Assert.Multiple(() =>
        {
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
        });
    }

    [Test]
    public void Dismiss_WhenNotRinging_ChangesNothing()
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Start();
        int changes = 0;
        session.Changed += () => changes++;

        session.Dismiss();

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Running));
            Assert.That(Screen(session), Is.EqualTo((true, true, false)));
            Assert.That(changes, Is.Zero);
        });
    }

    // Done in the data by the timer's own end, the item keeps ringing.
    [Test]
    public void Ringing_TheItemDoneInTheDataByItsOwnEnd_KeepsRinging()
    {
        Configure(alarm: true, TimerDim.Off);
        TimerSession session = Start();
        session.Completed += () => _isRunningInData = false;

        _clock.Advance(Seconds(10));
        _clock.Advance(Seconds(30));

        Assert.That(session.IsRinging, Is.True);
    }

    [Test]
    public void AlarmSwitchedOnWhileRunning_RingsAtTheEnd()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(5));
        _settings.TimerAlarm = true;
        _clock.Advance(Seconds(5));

        Assert.That(session.IsRinging, Is.True);
    }

    [Test]
    public void DurationChangedWhileRunning_EndsAtTheNewDuration()
    {
        TimerSession session = Start();

        _clock.Advance(Seconds(5));
        _duration = Seconds(20);
        _clock.Advance(Seconds(14));

        TimerState beforeTheEnd = session.State;

        _clock.Advance(Seconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(beforeTheEnd, Is.EqualTo(TimerState.Running));
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
        });
    }

    // --- the dim overlay ---

    [Test]
    public void Input_RemovesTheOverlayAndItComesBackAfterTenSecondsWithoutInput()
    {
        _duration = TimeSpan.FromMinutes(5);
        Configure(alarm: false, TimerDim.Black);
        TimerSession session = Start();

        session.Input();
        bool afterInput = session.WantsDim;

        _clock.Advance(Seconds(9));
        bool afterNine = session.WantsDim;

        _clock.Advance(Seconds(1));

        Assert.Multiple(() =>
        {
            Assert.That((afterInput, afterNine, session.WantsDim), Is.EqualTo((false, false, true)));
            Assert.That(session.WantsAwake, Is.True);
        });
    }

    [Test]
    public void Input_JustBeforeTheTenthSecond_RestartsTheCount()
    {
        _duration = TimeSpan.FromMinutes(5);
        Configure(alarm: false, TimerDim.Black);
        TimerSession session = Start();

        session.Input();
        _clock.Advance(Seconds(9));
        session.Input();
        _clock.Advance(Seconds(9));
        bool nineAfterTheSecondInput = session.WantsDim;

        _clock.Advance(Seconds(1));

        Assert.That((nineAfterTheSecondInput, session.WantsDim), Is.EqualTo((false, true)));
    }

    // Every key in the app reaches Input, so only the one that removes the overlay is a change to render.
    [Test]
    public void Input_WhenTheOverlayIsAlreadyGone_RaisesNoChange()
    {
        _duration = TimeSpan.FromMinutes(5);
        Configure(alarm: false, TimerDim.Black);
        TimerSession session = Start();
        int changes = 0;
        session.Changed += () => changes++;

        session.Input();
        session.Input();
        session.Input();

        Assert.That(changes, Is.EqualTo(1));
    }

    [Test]
    public void Dimming_WhilePausedAndAfterTheEnd_NeverComesBack()
    {
        Configure(alarm: false, TimerDim.Black);
        TimerSession session = Start();

        session.Input();
        session.Pause();
        _clock.Advance(Seconds(30));
        bool whilePaused = session.WantsDim;

        session.Resume();
        session.Input();
        _clock.Advance(Seconds(10));
        _clock.Advance(Seconds(30));

        Assert.Multiple(() =>
        {
            Assert.That(whilePaused, Is.False);
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(session.WantsDim, Is.False);
        });
    }

    // A detail opened on a running timer dims only after the time without input.
    [Test]
    public void Restored_Running_DimsAfterTenSecondsWithoutInput()
    {
        _duration = TimeSpan.FromMinutes(5);
        Configure(alarm: false, TimerDim.Black);
        TimerSession session = Restore(Now.AddSeconds(-30));

        bool atOpen = session.WantsDim;

        _clock.Advance(Seconds(10));

        Assert.That((atOpen, session.WantsDim), Is.EqualTo((false, true)));
    }

    // --- restored from the saved data ---

    [Test]
    public void Restored_FromAStartInThePast_CountsFromThatStart()
    {
        Configure(alarm: true, TimerDim.Off);
        TimerSession session = Restore(Now.AddSeconds(-3));

        TimeSpan atOpen = session.Elapsed;

        _clock.Advance(Seconds(7));

        Assert.Multiple(() =>
        {
            Assert.That((session.ContentType, session.Id), Is.EqualTo((ContentType.Task, 8L)));
            Assert.That(atOpen, Is.EqualTo(Seconds(3)));
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(session.IsRinging, Is.True);
        });
    }

    [Test]
    public void Restored_AfterItsEndHasPassed_EndsOnTheFirstTickWithoutRinging()
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Restore(Now.AddSeconds(-20));

        TimerState atOpen = session.State;

        _clock.Advance(Seconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(atOpen, Is.EqualTo(TimerState.Running));
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(_events, Is.EqualTo(new[] { "completed" }));
        });
    }

    [Test]
    public void Restored_Paused_StaysPausedAtThePausedElapsedTimeWithoutTheScreen()
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Restore(Now.AddSeconds(-60), Now.AddSeconds(-30));

        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Paused));
            Assert.That(session.Elapsed, Is.EqualTo(Seconds(30)));
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(_events, Is.Empty);
        });
    }

    // --- completed elsewhere ---

    [TestCase(false)]
    [TestCase(true)]
    public void CompletedElsewhere_EndsWithoutRingingOrEvents(bool paused)
    {
        Configure(alarm: true, TimerDim.Black);
        TimerSession session = Start();

        if (paused)
            session.Pause();

        _events.Clear();

        _clock.Advance(Seconds(3));
        _isRunningInData = false;
        _clock.Advance(Seconds(1));
        _clock.Advance(Seconds(30));

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(_events, Is.Empty);
        });
    }

    // --- dispose ---

    private static IEnumerable<TestCaseData> DisposeCases()
    {
        yield return new TestCaseData(0, false).SetArgDisplayNames("running");
        yield return new TestCaseData(0, true).SetArgDisplayNames("paused");
        yield return new TestCaseData(10, false).SetArgDisplayNames("ringing");
        yield return new TestCaseData(20, false).SetArgDisplayNames("ended");
    }

    [TestCaseSource(nameof(DisposeCases))]
    public void Dispose_InEveryState_ReleasesEverythingAndRaisesNothingMore(int seconds, bool paused)
    {
        Configure(alarm: true, TimerDim.Black, ringSeconds: 5);
        TimerSession session = Start();

        if (paused)
            session.Pause();

        _clock.Advance(Seconds(seconds));

        int changes = 0;
        session.Changed += () => changes++;
        _events.Clear();

        session.Dispose();
        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(Screen(session), Is.EqualTo(_released));
            Assert.That(session.State, Is.EqualTo(TimerState.Ended));
            Assert.That(changes, Is.Zero);
            Assert.That(_events, Is.Empty);
        });
    }

    [Test]
    public void Changed_IsRaisedOnEveryTickWhileRunning()
    {
        _duration = null;
        TimerSession session = Start();
        int changes = 0;
        session.Changed += () => changes++;

        _clock.Advance(Seconds(5));

        Assert.That(changes, Is.EqualTo(5));
    }
}
