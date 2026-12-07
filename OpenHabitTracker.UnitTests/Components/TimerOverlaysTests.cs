using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Blazor.Layout;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// The overlays render beside the detail, as MainLayout renders them beside the page, over the same screen state.
[TestFixture]
[SetCulture("en-US")]
public class TimerOverlaysTests
{
    private AppTestContext _app = null!;
    private HabitModel _habit = null!;
    private int _closed;

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    // A duration of 0 minutes is none, as the app stores it.
    private async Task StartWith(TimerDim dim, bool alarm = false, int durationMinutes = 30, DisplayMetric metric = DisplayMetric.Repetitions)
    {
        _app = new AppTestContext();

        // For MainLayout, whose Main waits for the window's size.
        _app.Ctx.Services.AddSingleton(Substitute.For<INavBarFragment>());
        _app.JsInterop.GetWindowDimensions().Returns(new Dimensions { Width = 1400, Height = 900 });

        TimeOnly? duration = durationMinutes == 0 ? null : new TimeOnly(0, durationMinutes);

        ClientState clientState = await _app.Start(settings =>
        {
            settings.ShowLargeCalendar = false;
            settings.ShowHabitStatistics = false;
            settings.ShowHabitCharts = false;
            settings.TimerDim = dim;
            settings.TimerAlarm = alarm;
        });

        HabitModel model = new() { Title = "Run", RepeatCount = 1, RepeatInterval = 1, Duration = duration, DisplayMetric = metric, TargetQuantity = 5 };

        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [model], Tasks = [new TaskModel { Title = "Pack", Duration = duration }] }]);

        IHabitService habitService = _app.Get<IHabitService>();
        await habitService.Initialize();

        _habit = clientState.Habits!.Values.Single();
        await habitService.SetSelectedHabit(_habit.Id);

        _closed = 0;
    }

    private IRenderedComponent<TimerOverlays> Overlays() => _app.Ctx.Render<TimerOverlays>();

    private IRenderedComponent<HabitComponent> Detail() =>
        _app.Ctx.Render<HabitComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.CloseSelected, () => _closed++));

    private static void StartTimer(IRenderedComponent<HabitComponent> detail)
    {
        _ = detail.Find("button[aria-label='Start']").ClickAsync(new MouseEventArgs());
        detail.WaitForElement("button[aria-label='Stop']");
    }

    private static bool Shows(IRenderedComponent<TimerOverlays> overlays, string id) => overlays.FindAll($"#{id}").Count == 1;

    [TestCase(TimerDim.Off, false, "")]
    [TestCase(TimerDim.Black, true, "")]
    [TestCase(TimerDim.BlackWithRemainingTime, true, "00:30:00")]
    public async Task HabitStart_EachDimSetting_ShowsItsOverlay(TimerDim dim, bool overlay, string time)
    {
        await StartWith(dim);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());

        Assert.Multiple(() =>
        {
            Assert.That(Shows(overlays, "dim-overlay"), Is.EqualTo(overlay));
            Assert.That(overlays.FindAll("#dim-overlay .display-1").Select(x => x.TextContent).SingleOrDefault() ?? "", Is.EqualTo(time));
        });
    }

    [TestCase(TimerDim.Off, false)]
    [TestCase(TimerDim.BlackWithRemainingTime, true)]
    public async Task TaskStart_EachDimSetting_ShowsItsOverlay(TimerDim dim, bool overlay)
    {
        await StartWith(dim);
        TaskModel task = _app.ClientState.Tasks!.Values.Single();
        _app.Get<ITaskService>().SetSelectedTask(task.Id);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        IRenderedComponent<TaskComponent> detail = _app.Ctx.Render<TaskComponent>(parameters => parameters.Add(p => p.Task, task));
        _ = detail.Find("[data-tasks-step-14] button[aria-label='Start']").ClickAsync(new MouseEventArgs());
        detail.WaitForElement("[data-tasks-step-14] button[aria-label='Stop']");

        Assert.That(Shows(overlays, "dim-overlay"), Is.EqualTo(overlay));
    }

    [Test]
    public async Task Start_WithoutADuration_ShowsNoOverlay()
    {
        await StartWith(TimerDim.BlackWithRemainingTime, alarm: true, durationMinutes: 0);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());

        Assert.That(Shows(overlays, "dim-overlay"), Is.False);
    }

    [Test]
    public async Task RemainingTime_CountsDown()
    {
        await StartWith(TimerDim.BlackWithRemainingTime);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());
        _app.Clock.Advance(TimeSpan.FromSeconds(5));

        overlays.WaitForAssertion(() => Assert.That(overlays.Find("#dim-overlay .display-1").TextContent, Is.EqualTo("00:29:55")));
    }

    // A tap removes the overlay and does nothing else: the timer runs on, the habit is not done, and nothing is stored.
    [Test]
    public async Task DimOverlay_Tap_RemovesItAndLeavesTheTimerRunning()
    {
        await StartWith(TimerDim.Black);
        IRenderedComponent<TimerOverlays> overlays = Overlays();
        IRenderedComponent<HabitComponent> detail = Detail();

        StartTimer(detail);
        TimeEntity before = (await _app.Store.GetTimes(_habit.Id)).Single();

        await overlays.Find("#dim-overlay").ClickAsync(new MouseEventArgs());

        TimeEntity after = (await _app.Store.GetTimes(_habit.Id)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(Shows(overlays, "dim-overlay"), Is.False);
            Assert.That(detail.FindAll("button[aria-label='Stop']"), Has.Count.EqualTo(1));
            Assert.That((after.StartedAt, after.CompletedAt, after.PausedAt), Is.EqualTo((before.StartedAt, (DateTime?)null, (DateTime?)null)));
            Assert.That((_app.Screen.IsAwake, _app.Screen.IsDimmed), Is.EqualTo((true, false)));
        });
    }

    // The first Escape only removes the overlay; the next one, in the detail, closes it.
    [Test]
    public async Task DimOverlay_Escape_RemovesItAndKeepsTheDetailOpen()
    {
        await StartWith(TimerDim.Black);
        IRenderedComponent<TimerOverlays> overlays = Overlays();
        IRenderedComponent<HabitComponent> detail = Detail();

        StartTimer(detail);

        await overlays.Find("#dim-overlay").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        int closedByTheFirst = _closed;

        await detail.Find("#habit-component").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        Assert.Multiple(() =>
        {
            Assert.That(Shows(overlays, "dim-overlay"), Is.False);
            Assert.That(closedByTheFirst, Is.Zero);
            Assert.That(_closed, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task DimOverlay_TenSecondsAfterTheTap_ComesBack()
    {
        await StartWith(TimerDim.Black);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());
        await overlays.Find("#dim-overlay").ClickAsync(new MouseEventArgs());

        _app.Clock.Advance(TimeSpan.FromSeconds(9));
        bool afterNine = Shows(overlays, "dim-overlay");

        _app.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.That(afterNine, Is.False);
        overlays.WaitForAssertion(() => Assert.That(Shows(overlays, "dim-overlay"), Is.True));
    }

    [Test]
    public async Task AlarmOverlay_AtTheEnd_ShowsAnnouncesAndATapDismissesIt()
    {
        await StartWith(TimerDim.Black, alarm: true, durationMinutes: 1);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());
        string announcedBefore = overlays.Find("[aria-live]").TextContent;

        _app.Clock.Advance(TimeSpan.FromMinutes(1));

        overlays.WaitForAssertion(() => Assert.That(Shows(overlays, "alarm-overlay"), Is.True));

        (bool, string, bool) ringing = (Shows(overlays, "dim-overlay"), overlays.Find("[aria-live]").TextContent, _app.AlarmSound.IsRinging);

        await overlays.Find("#alarm-overlay").ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(announcedBefore, Is.Empty);
            Assert.That(ringing, Is.EqualTo((false, "Time is up", true)));
            Assert.That(Shows(overlays, "alarm-overlay"), Is.False);
            Assert.That((overlays.Find("[aria-live]").TextContent, _app.AlarmSound.IsRinging), Is.EqualTo(("", false)));
        });
    }

    [Test]
    public async Task AlarmOverlay_AnyKey_DismissesIt()
    {
        await StartWith(TimerDim.Off, alarm: true, durationMinutes: 1);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());
        _app.Clock.Advance(TimeSpan.FromMinutes(1));
        overlays.WaitForAssertion(() => Assert.That(Shows(overlays, "alarm-overlay"), Is.True));

        await overlays.Find("#alarm-overlay").KeyDownAsync(new KeyboardEventArgs { Key = "a" });

        Assert.That((Shows(overlays, "alarm-overlay"), _app.AlarmSound.IsRinging), Is.EqualTo((false, false)));
    }

    // The quantity dialog opens at the end as without the alarm, and waits under the overlay.
    [Test]
    public async Task AlarmOverlay_QuantityHabit_TheQuantityDialogWaitsUnderItAndStaysAfterTheDismissal()
    {
        await StartWith(TimerDim.Off, alarm: true, durationMinutes: 1, metric: DisplayMetric.Quantity);
        IRenderedComponent<TimerOverlays> overlays = Overlays();
        IRenderedComponent<HabitComponent> detail = Detail();

        StartTimer(detail);
        _app.Clock.Advance(TimeSpan.FromMinutes(1));

        overlays.WaitForAssertion(() => Assert.That(Shows(overlays, "alarm-overlay"), Is.True));
        detail.WaitForElement("#completion-modal-quantity");

        await overlays.Find("#alarm-overlay").ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(Shows(overlays, "alarm-overlay"), Is.False);
            Assert.That(detail.FindAll("#completion-modal-quantity"), Has.Count.EqualTo(1));
        });
    }

    // The overlay takes the focus when it shows and gives it back when it goes, to the detail if what had it is gone.
    [Test]
    public async Task Overlay_HoldsTheFocusWhileItShowsAndReleasesItToTheDetail()
    {
        await StartWith(TimerDim.Black);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());
        await _app.JsInterop.Received(1).HoldFocus(Arg.Any<ElementReference>());
        await _app.JsInterop.DidNotReceive().ReleaseFocus(Arg.Any<string>());

        await overlays.Find("#dim-overlay").ClickAsync(new MouseEventArgs());

        await _app.JsInterop.Received(1).ReleaseFocus("#habit-component, #task-component");
    }

    [Test]
    public async Task Overlays_AreDialogsNamedForWhatTheyShow()
    {
        await StartWith(TimerDim.Black, alarm: true, durationMinutes: 1);
        IRenderedComponent<TimerOverlays> overlays = Overlays();

        StartTimer(Detail());
        AngleSharp.Dom.IElement dim = overlays.Find("#dim-overlay");
        (string?, string?, string?) dimDialog = (dim.GetAttribute("role"), dim.GetAttribute("aria-modal"), dim.GetAttribute("aria-label"));

        _app.Clock.Advance(TimeSpan.FromMinutes(1));
        overlays.WaitForAssertion(() => Assert.That(Shows(overlays, "alarm-overlay"), Is.True));
        AngleSharp.Dom.IElement alarm = overlays.Find("#alarm-overlay");

        Assert.Multiple(() =>
        {
            Assert.That(dimDialog, Is.EqualTo(("dialog", "true", "Timer running")));
            Assert.That((alarm.GetAttribute("role"), alarm.GetAttribute("aria-modal"), alarm.GetAttribute("aria-label")), Is.EqualTo(("alertdialog", "true", "Time is up")));
        });
    }

    // A key in the detail is input like a tap on the overlay, so typing keeps the overlay away.
    [Test]
    public async Task MainLayout_AKeyInTheDetail_RestartsTheTimeWithoutInput()
    {
        await StartWith(TimerDim.Black);

        IRenderedComponent<MainLayout> layout = _app.Ctx.Render<MainLayout>(parameters => parameters.Add(p => p.Body, (RenderFragment)(builder =>
        {
            builder.OpenComponent<HabitComponent>(0);
            builder.AddAttribute(1, nameof(HabitComponent.Habit), _habit);
            builder.CloseComponent();
        })));

        _ = layout.WaitForElement("button[aria-label='Start']").ClickAsync(new MouseEventArgs());
        layout.WaitForElement("#dim-overlay");

        await layout.Find("#dim-overlay").ClickAsync(new MouseEventArgs());
        _app.Clock.Advance(TimeSpan.FromSeconds(9));

        await layout.Find("input[aria-label='Habit title']").KeyDownAsync(new KeyboardEventArgs { Key = "a" });
        _app.Clock.Advance(TimeSpan.FromSeconds(9));
        bool nineAfterTheKey = layout.FindAll("#dim-overlay").Count == 1;

        _app.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.That(nineAfterTheKey, Is.False);
        layout.WaitForAssertion(() => Assert.That(layout.FindAll("#dim-overlay"), Has.Count.EqualTo(1)));
    }
}
