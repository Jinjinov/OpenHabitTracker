using System.Reflection;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class RunningOnlyNotificationsTests
{
    private sealed class RecordingNotifications : RunningOnlyNotifications
    {
        private readonly List<NotificationRequest> _shown = [];

        public bool Disposed { get; private set; }

        public override bool CanNotify => true;

        public IReadOnlyList<NotificationRequest> Shown
        {
            get
            {
                lock (_shown)
                    return _shown.ToList();
            }
        }

        public override Task<bool> RequestPermission() => Task.FromResult(true);

        public override Task<NotificationPermission> GetPermission() => Task.FromResult(NotificationPermission.Allowed);

        protected override Task Show(NotificationRequest request)
        {
            lock (_shown)
                _shown.Add(request);

            return Task.CompletedTask;
        }

        public void Activate(string route) => OnActivated(route);

        protected override Task OnDispose()
        {
            Disposed = true;
            return Task.CompletedTask;
        }
    }

    private RecordingNotifications _sut = null!;

    // No tick comes until a test starts them, so what a test does before the first tick does not race it.
    [SetUp]
    public void SetUp()
    {
        _sut = new RecordingNotifications();

        Field("_interval").SetValue(_sut, TimeSpan.FromHours(1));
    }

    [TearDown]
    public async Task TearDown()
    {
        await _sut.DisposeAsync();
    }

    private static NotificationRequest Request(string id, TimeSpan fromNow) =>
        new() { Id = id, Title = id, NotifyAt = DateTime.Now + fromNow, Route = $"/{id}" };

    private static FieldInfo Field(string name) => typeof(RunningOnlyNotifications).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!;

    private DateTime LastTick
    {
        get => (DateTime)Field("_lastTick").GetValue(_sut)!;
        set => Field("_lastTick").SetValue(_sut, value);
    }

    // The requests' moments pass: they come due a minute ago, after the last tick.
    private void PassTheMomentsOf(params NotificationRequest[] requests)
    {
        LastTick = DateTime.Now.AddMinutes(-2);

        foreach (NotificationRequest request in requests)
            request.NotifyAt = DateTime.Now.AddMinutes(-1);
    }

    // Lets the timer that Replace started tick, and ends after a few ticks. A tick writes its time before it shows what is due,
    // so the next one's time shows that it has ended.
    private async Task Tick()
    {
        ((PeriodicTimer)Field("_timer").GetValue(_sut)!).Period = TimeSpan.FromMilliseconds(20);

        System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();

        for (int ticks = 0; ticks < 4; ticks++)
        {
            DateTime last = LastTick;

            while (LastTick == last)
            {
                if (waited.Elapsed > TimeSpan.FromSeconds(10))
                    Assert.Fail("The timer does not tick");

                await Task.Delay(5);
            }
        }
    }

    [Test]
    public async Task Capabilities_OnlyNotifyingWhileRunning()
    {
        bool exactTimingAllowed = await _sut.IsExactTimingAllowed();

        Assert.Multiple(() =>
        {
            Assert.That(_sut.CanScheduleWhileClosed, Is.False);
            Assert.That(_sut.CanOpenSettings, Is.False);
            Assert.That(_sut.CanRequestExactTiming, Is.False);
            Assert.That(exactTimingAllowed, Is.False);
        });
    }

    [Test]
    public async Task Replace_ShowsOnlyWhatFallsDueWhileRunningAndEachOnce()
    {
        NotificationRequest missed = Request("missed", TimeSpan.FromMinutes(-30));
        NotificationRequest due = Request("due", TimeSpan.FromHours(1));
        NotificationRequest later = Request("later", TimeSpan.FromHours(1));

        await _sut.Replace([missed, due, later]);
        PassTheMomentsOf(due);
        await Tick();

        Assert.That(_sut.Shown, Is.EqualTo(new[] { due }));
    }

    [Test]
    public async Task Replace_ASecondTime_ReplacesTheWholeSet()
    {
        NotificationRequest dropped = Request("dropped", TimeSpan.FromHours(1));
        NotificationRequest kept = Request("kept", TimeSpan.FromHours(1));

        await _sut.Replace([dropped]);
        await _sut.Replace([kept]);
        PassTheMomentsOf(dropped, kept);
        await Tick();

        Assert.That(_sut.Shown, Is.EqualTo(new[] { kept }));
    }

    [Test]
    public async Task CancelAll_BeforeTheMoment_ShowsNothing()
    {
        NotificationRequest cancelled = Request("cancelled", TimeSpan.FromHours(1));

        await _sut.Replace([cancelled]);
        await _sut.CancelAll();
        PassTheMomentsOf(cancelled);
        await Tick();

        Assert.That(_sut.Shown, Is.Empty);
    }

    [Test]
    public async Task Replace_WhileARequestIsDueAndNotShown_KeepsItForTheNextTick()
    {
        NotificationRequest due = Request("due", TimeSpan.FromHours(1));
        NotificationRequest later = Request("later", TimeSpan.FromHours(1));

        await _sut.Replace([due]);
        PassTheMomentsOf(due);

        // a rebuild after the moment no longer holds it, since what is past is never scheduled
        await _sut.Replace([later]);

        Assert.That(_sut.Shown, Is.Empty, "shown before the tick");

        await Tick();

        Assert.That(_sut.Shown, Is.EqualTo(new[] { due }));
    }

    [Test]
    public async Task Replace_AfterTheDueRequestWasShown_DoesNotShowItAgain()
    {
        NotificationRequest due = Request("due", TimeSpan.FromHours(1));

        await _sut.Replace([due]);
        PassTheMomentsOf(due);
        await _sut.Replace([]);
        await Tick();

        await _sut.Replace([]);
        await Tick();

        Assert.That(_sut.Shown, Is.EqualTo(new[] { due }));
    }

    [Test]
    public async Task Replace_WithTheSameIdMovedLater_WaitsForTheNewMoment()
    {
        NotificationRequest due = Request("due", TimeSpan.FromHours(1));
        NotificationRequest moved = Request("due", TimeSpan.FromHours(1));

        await _sut.Replace([due]);
        PassTheMomentsOf(due);
        await _sut.Replace([moved]);
        await Tick();

        Assert.That(_sut.Shown, Is.Empty);
    }

    [Test]
    public async Task CancelAll_WhileARequestIsDueAndNotShown_ShowsNothing()
    {
        NotificationRequest due = Request("due", TimeSpan.FromHours(1));

        await _sut.Replace([due]);
        PassTheMomentsOf(due);
        await _sut.CancelAll();
        await Tick();

        Assert.That(_sut.Shown, Is.Empty);
    }

    // The gap between two ticks is as long as the computer slept.
    [Test]
    public async Task Tick_AfterALongGap_ShowsOnlyWhatIsNotTooLate()
    {
        DateTime now = DateTime.Now;

        LastTick = now.AddHours(-10);

        NotificationRequest digestInTime = Request("digest-20261126", TimeSpan.FromHours(-5.9));
        NotificationRequest digestTooLate = Request("digest-20261125", TimeSpan.FromHours(-6.1));
        NotificationRequest reminderInTime = Request("task-1", TimeSpan.FromMinutes(-59));
        NotificationRequest reminderTooLate = Request("task-2", TimeSpan.FromMinutes(-61));
        NotificationRequest notYet = Request("task-3", TimeSpan.FromHours(1));

        await _sut.Replace([digestTooLate, digestInTime, reminderTooLate, reminderInTime, notYet]);

        await Tick();

        Assert.That(_sut.Shown, Is.EqualTo(new[] { digestInTime, reminderInTime }));
    }

    [Test]
    public void AllowedDelay_IsSixHoursForADigestAndOneHourForEverythingElse()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new NotificationRequest { Id = "digest-20261126" }.AllowedDelay, Is.EqualTo(TimeSpan.FromHours(6)));
            Assert.That(new NotificationRequest { Id = "task-1" }.AllowedDelay, Is.EqualTo(TimeSpan.FromHours(1)));
            Assert.That(new NotificationRequest { Id = "Digest-20261126" }.AllowedDelay, Is.EqualTo(TimeSpan.FromHours(1)));
            Assert.That(new NotificationRequest().AllowedDelay, Is.EqualTo(TimeSpan.FromHours(1)));
        });
    }

    [Test]
    public async Task DisposeAsync_StopsTheTimerAndRunsTheHostCleanup()
    {
        NotificationRequest request = Request("after dispose", TimeSpan.FromHours(1));

        await _sut.Replace([request]);

        PeriodicTimer timer = (PeriodicTimer)Field("_timer").GetValue(_sut)!;
        timer.Period = TimeSpan.FromMilliseconds(20);

        await _sut.DisposeAsync();
        PassTheMomentsOf(request);

        // a timer still running would tick several times
        await Task.Delay(200);

        Assert.Multiple(() =>
        {
            Assert.That(_sut.Disposed, Is.True);
            Assert.That(_sut.Shown, Is.Empty);
        });
    }

    [Test]
    public void OnActivated_CallsTheLatestActionWithTheRoute()
    {
        List<string> first = [];
        List<string> second = [];

        _sut.Activate("/before any action");
        _sut.SetActivatedAction(first.Add);
        _sut.SetActivatedAction(second.Add);
        _sut.Activate("/tasks/3");

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Empty);
            Assert.That(second, Is.EqualTo(new[] { "/tasks/3" }));
        });
    }

    [Test]
    public async Task NullHost_ReportsNoCapabilityAndIgnoresEveryCall()
    {
        Notifications sut = new();

        await sut.Replace([Request("x", TimeSpan.Zero)]);
        await sut.CancelAll();
        await sut.OpenSettings();
        await sut.OpenExactTimingSettings();
        sut.SetActivatedAction(_ => { });

        NotificationPermission permission = await sut.GetPermission();
        bool granted = await sut.RequestPermission();
        bool exactTimingAllowed = await sut.IsExactTimingAllowed();

        Assert.Multiple(() =>
        {
            Assert.That(sut.CanNotify, Is.False);
            Assert.That(sut.CanScheduleWhileClosed, Is.False);
            Assert.That(sut.CanOpenSettings, Is.False);
            Assert.That(sut.CanRequestExactTiming, Is.False);
            Assert.That(permission, Is.EqualTo(NotificationPermission.Unknown));
            Assert.That(granted, Is.False);
            Assert.That(exactTimingAllowed, Is.False);
        });
    }
}
