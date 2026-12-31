using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using NSubstitute;
using NUnit.Framework.Constraints;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Blazor.Pages;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// The ratios read the clock, so every habit here is hours or days from its threshold.
[TestFixture]
[SetCulture("en-US")]
public class HabitsPageTests
{
    private AppTestContext _app = null!;

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private static HabitModel Daily(string title, double daysSinceDone) =>
        new() { Title = title, LastTimeDoneAt = DateTime.Now.AddDays(-daysSinceDone), CreatedAt = DateTime.Now.AddDays(-30), TimesDone = [] };

    private async Task<ClientState> Seed(Action<SettingsModel>? configure = null, params HabitModel[] habits)
    {
        ClientState clientState = await _app.Start(configure);

        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [.. habits] }]);

        return clientState;
    }

    private long IdOf(string title) => _app.ClientState.Habits!.Values.Single(x => x.Title == title).Id;

    private static List<string> Titles(IRenderedComponent<Habits> cut) =>
        cut.FindAll("button[id^='habit-item-']").Select(x => x.TextContent.Trim()).ToList();

    private IElement Badge(IRenderedComponent<Habits> cut, string title) =>
        cut.Find($"#habit-item-{IdOf(title)}").ParentElement!.QuerySelector("[data-habits-step-3]")!;

    private static string Text(IElement element) => string.Join(" ", element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Test]
    public async Task List_SortsByTheRatioAndColorsTheBadgeByHowOverdue()
    {
        await Seed(null, Daily("Overdue", 2), Daily("Fresh", 0.5), Daily("Nearly", 0.85));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.Multiple(() =>
        {
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Overdue", "Nearly", "Fresh" }));
            Assert.That(Text(Badge(cut, "Overdue")), Is.EqualTo("2 d (200%)"));
            Assert.That(Badge(cut, "Overdue").ClassList, Does.Contain("bg-danger-subtle"));
            Assert.That(Text(Badge(cut, "Nearly")), Is.EqualTo("20 h (85%)"));
            Assert.That(Badge(cut, "Nearly").ClassList, Does.Contain("bg-warning-subtle"));
            Assert.That(Text(Badge(cut, "Fresh")), Is.EqualTo("12 h (50%)"));
            Assert.That(Badge(cut, "Fresh").ClassList, Does.Contain("bg-success-subtle"));
        });
    }

    [Test]
    public async Task List_ANeverDoneHabitShowsNoElapsedTime()
    {
        await Seed(null, new HabitModel { Title = "New", CreatedAt = DateTime.Now.AddHours(-6), TimesDone = [] });

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(Text(Badge(cut, "New")), Is.EqualTo("⊘ (25%)"));
    }

    [Test]
    public async Task SmallCalendarOn_ShowsTheCalendarInsteadOfTheButton()
    {
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[data-habits-step-6]"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[data-habits-step-4]"), Is.Empty);
        });
    }

    [Test]
    public async Task MarkAsDone_WithTheSmallCalendarOff_StoresACompletionAndResetsTheBadge()
    {
        await Seed(settings => settings.ShowSmallCalendar = false, Daily("Run", 2));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetTimes(runId)).Count, Is.EqualTo(1));
            Assert.That(Text(Badge(cut, "Run")), Is.EqualTo("0 m (0%)"));
            Assert.That(Badge(cut, "Run").ClassList, Does.Contain("bg-success-subtle"));
        });
    }

    [Test]
    public async Task MarkAsDone_QuantityHabit_AsksForTheQuantityAndStoresIt()
    {
        HabitModel water = Daily("Water", 2);
        water.DisplayMetric = DisplayMetric.Quantity;
        water.TargetQuantity = 2;
        await Seed(settings => settings.ShowSmallCalendar = false, water);
        long waterId = IdOf("Water");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());

        Assert.That(cut.Find("#completion-modal-quantity").GetAttribute("value"), Is.EqualTo("2"));

        cut.Find("#completion-modal-quantity").Change("1.5");
        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetTimes(waterId)).Single().Quantity, Is.EqualTo(1.5));
            Assert.That(cut.FindAll("#completion-modal"), Is.Empty);
        });
    }

    [Test]
    public async Task MarkAsDone_QuantityHabitCancelled_StoresNothing()
    {
        HabitModel water = Daily("Water", 2);
        water.DisplayMetric = DisplayMetric.Quantity;
        await Seed(settings => settings.ShowSmallCalendar = false, water);
        long waterId = IdOf("Water");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());
        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetTimes(waterId), Is.Empty);
            Assert.That(cut.FindAll("#completion-modal"), Is.Empty);
        });
    }

    [TestCase(CompletionTimePrompt.Never)]
    [TestCase(CompletionTimePrompt.PastDays)]
    public async Task MarkAsDone_NeverOrPastDays_StoresNowWithoutAsking(CompletionTimePrompt prompt)
    {
        await Seed(settings => { settings.ShowSmallCalendar = false; settings.CompletionTimePrompt = prompt; }, Daily("Run", 2));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That((await _app.Store.GetTimes(runId)).Single().CompletedAt, Is.EqualTo(_app.Clock.GetLocalNow().DateTime));
        });
    }

    [Test]
    public async Task MarkAsDone_Always_AsksAndStoresTheChosenTimeOfToday()
    {
        // Noon, because in the first minute of a day midnight is the minute the dialog opens at, which records the moment itself.
        DateTime today = DateTime.Today.AddDays(2);
        _app.SetNow(today.AddHours(12));

        await Seed(settings => { settings.ShowSmallCalendar = false; settings.CompletionTimePrompt = CompletionTimePrompt.Always; }, Daily("Run", 2));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());

        Assert.That(cut.Find("#completion-modal-title").TextContent, Is.EqualTo("Today"));

        cut.Find("#completion-modal-time").Change("00:00");
        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetTimes(runId)).Select(x => (x.StartedAt, x.CompletedAt)), Is.EqualTo(new[] { (today, (DateTime?)today) }));
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
        });
    }

    [Test]
    public async Task MarkAsDone_AlwaysCancelled_StoresNothing()
    {
        await Seed(settings => { settings.ShowSmallCalendar = false; settings.CompletionTimePrompt = CompletionTimePrompt.Always; }, Daily("Run", 2));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());
        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetTimes(runId), Is.Empty);
            Assert.That(Text(Badge(cut, "Run")), Is.EqualTo("2 d (200%)"));
        });
    }

    // A timer started in the detail and left running ends at now, with the timer's own start.
    [TestCase(DisplayMetric.Repetitions)]
    [TestCase(DisplayMetric.Quantity)]
    public async Task MarkAsDone_AlwaysWithARunningEntry_CompletesItWithoutAskingForATime(DisplayMetric metric)
    {
        HabitModel run = Daily("Run", 2);
        run.DisplayMetric = metric;
        await Seed(settings => { settings.ShowSmallCalendar = false; settings.CompletionTimePrompt = CompletionTimePrompt.Always; }, run);
        long runId = IdOf("Run");

        await _app.Get<IHabitService>().Start(_app.ClientState.Habits![runId]);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-4]").ClickAsync(new MouseEventArgs());

        Assert.That(cut.FindAll("#completion-modal-time"), Is.Empty);

        if (metric == DisplayMetric.Quantity)
        {
            cut.Find("#completion-modal-quantity").Change("3");
            await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());
        }

        IReadOnlyList<TimeEntity> stored = await _app.Store.GetTimes(runId);

        Assert.Multiple(() =>
        {
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That(stored[0].CompletedAt, Is.Not.Null);
            Assert.That(stored[0].Quantity, Is.EqualTo(metric == DisplayMetric.Quantity ? 3.0 : 1.0));
        });
    }

    // The sort puts the done habit last, so the row the button was in now holds another habit.
    [Test]
    public async Task MarkAsDone_TheRowMovesAfterOk_TheCompletionIsStoredOnItsHabitAlone()
    {
        await Seed(settings => { settings.ShowSmallCalendar = false; settings.CompletionTimePrompt = CompletionTimePrompt.Always; }, Daily("Overdue", 2), Daily("Fresh", 0.5));
        long overdueId = IdOf("Overdue");
        long freshId = IdOf("Fresh");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(Titles(cut), Is.EqualTo(new[] { "Overdue", "Fresh" }));

        await cut.FindAll("[data-habits-step-4]")[0].ClickAsync(new MouseEventArgs());
        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Fresh", "Overdue" }));
            Assert.That(await _app.Store.GetTimes(overdueId), Has.Count.EqualTo(1));
            Assert.That(await _app.Store.GetTimes(freshId), Is.Empty);
            Assert.That(Text(Badge(cut, "Overdue")), Is.EqualTo("0 m (0%)"));
        });
    }

    [Test]
    public async Task AddNew_RepeatDisplayAndTarget_AreStored()
    {
        await Seed(null);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("button.btn-plain.input-group").ClickAsync(new MouseEventArgs());

        Assert.That(cut.FindAll("input[aria-label='Target quantity']"), Is.Empty);

        cut.Find("input[placeholder='Add new habit']").Input("Pushups");
        cut.Find("#countInput").Change("3");
        cut.Find("#intervalInput").Change("2");
        cut.Find("select[aria-label='Repeat period']").Change(nameof(Period.Week));
        cut.Find("select[aria-label='Display']").Change(nameof(DisplayMetric.Quantity));
        cut.Find("input[aria-label='Target quantity']").Change("20");
        await cut.Find("button[aria-label='Save']").ClickAsync(new MouseEventArgs());

        HabitEntity stored = (await _app.Store.GetHabits()).Single();

        Assert.Multiple(() =>
        {
            Assert.That((stored.Title, stored.RepeatCount, stored.RepeatInterval, stored.RepeatPeriod), Is.EqualTo(("Pushups", 3, 2, Period.Week)));
            Assert.That((stored.DisplayMetric, stored.TargetQuantity), Is.EqualTo((DisplayMetric.Quantity, 20.0)));
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Pushups" }));
        });
    }

    [Test]
    public async Task AddNew_PlannedTime_IsStoredAndTheNextNewHabitStartsWithout()
    {
        await Seed(null);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("button.btn-plain.input-group").ClickAsync(new MouseEventArgs());
        cut.Find("input[placeholder='Add new habit']").Input("Stretch");
        cut.Find("input[type='time'][aria-label='Planned at']").Change("07:15");
        await cut.Find("button[aria-label='Save']").ClickAsync(new MouseEventArgs());

        await cut.Find("button.btn-plain.input-group").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetHabits()).Single().PlannedTime, Is.EqualTo(new TimeOnly(7, 15)));
            Assert.That(cut.Find("input[type='time'][aria-label='Planned at']").GetAttribute("value"), Is.Empty.Or.Null);
            Assert.That(_app.Get<IHabitService>().NewHabit!.PlannedTime, Is.Null);
        });
    }

    [Test]
    public async Task AddNew_PlannedTimeThenClosed_StoresNothing()
    {
        await Seed(null);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("button.btn-plain.input-group").ClickAsync(new MouseEventArgs());
        cut.Find("input[placeholder='Add new habit']").Input("Stretch");
        cut.Find("input[type='time'][aria-label='Planned at']").Change("07:15");
        await cut.Find("button[aria-label='Close']").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetHabits(), Is.Empty);
            Assert.That(_app.Get<IHabitService>().NewHabit, Is.Null);
        });
    }

    [Test]
    public async Task GroupedByCategory_TheCompletionRuleColorsTheButtonAndAClickStoresTheOtherRule()
    {
        HabitModel doneThisWeek = Daily("Done", 0);
        doneThisWeek.TimesDone = [new TimeModel { StartedAt = DateTime.Now, CompletedAt = DateTime.Now }];

        await Seed(settings => settings.ShowGroupedByCategory = true, doneThisWeek, Daily("Not done", 30));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        IElement rule() => cut.Find("button.btn-sm");

        Assert.Multiple(() =>
        {
            Assert.That(rule().TextContent, Is.EqualTo("all habits are done"));
            Assert.That(rule().ClassList, Does.Contain("btn-outline-warning"));
        });

        await rule().ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(rule().TextContent, Is.EqualTo("any habit is done"));
            Assert.That(rule().ClassList, Does.Contain("btn-outline-success"));
            Assert.That((await _app.Store.GetCategories()).Single().CompletionRule, Is.EqualTo(CompletionRule.Any));
        });
    }

    [Test]
    public async Task GroupedByCategory_NothingDoneThisWeekIsDanger()
    {
        await Seed(settings => settings.ShowGroupedByCategory = true, Daily("Not done", 30));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(cut.Find("button.btn-sm").ClassList, Does.Contain("btn-outline-danger"));
    }

    // Blazor renders a bool attribute value as an empty attribute when true and drops it when false,
    // so aria-pressed is bound to the text "true" or "false".
    [Test]
    public async Task GroupedByCategory_TheCompletionRuleButtonReportsItsPressedState()
    {
        await Seed(settings => settings.ShowGroupedByCategory = true, Daily("Not done", 30));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(cut.Find("button.btn-sm").GetAttribute("aria-pressed"), Is.EqualTo("true"));

        await cut.Find("button.btn-sm").ClickAsync(new MouseEventArgs());

        Assert.That(cut.Find("button.btn-sm").GetAttribute("aria-pressed"), Is.EqualTo("false"));
    }

    [Test]
    public async Task Id_OfAHabit_OpensItsEditorInPlaceOfItsRow()
    {
        await Seed(null, Daily("Run", 2), Daily("Read", 1));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters.Add(p => p.Id, runId));

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#habit-component"), Has.Count.EqualTo(1));
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Read" }));
            Assert.That(_app.Get<IHabitService>().SelectedHabit!.Id, Is.EqualTo(runId));
        });
    }

    [Test]
    public async Task Title_Click_NavigatesToTheHabit()
    {
        await Seed(null, Daily("Run", 2));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find($"#habit-item-{runId}").ClickAsync(new MouseEventArgs());

        Assert.That(_app.Get<NavigationManager>().Uri, Does.EndWith($"/habits/{runId}"));
    }

    private IRenderedComponent<Habits> RenderWide(long? id = null) =>
        _app.Ctx.Render<Habits>(parameters => parameters
            .Add(p => p.Id, id)
            .AddCascadingValue("WindowDimensions", new Dimensions { Width = 1400, Height = 900 }));

    [Test]
    public async Task WideWindow_OpenAndClose_TheEditorIsInTheSecondColumnAndTheFocusComesBack()
    {
        await Seed(null, Daily("Run", 2), Daily("Read", 1));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = RenderWide();

        Assert.That(cut.FindAll(".child-column #habit-component"), Is.Empty);

        await cut.Find($"#habit-item-{runId}").ClickAsync(new MouseEventArgs());
        cut.Render(parameters => parameters.Add(p => p.Id, runId));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.FindAll(".child-column #habit-component"), Has.Count.EqualTo(1));
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Run", "Read" }));
            await _app.JsInterop.Received(1).FocusElementById("habit-component");
        });

        await cut.Find("[data-habits-step-11]").ClickAsync(new MouseEventArgs());

        Assert.That(_app.Get<NavigationManager>().Uri, Does.EndWith("/habits"));

        cut.Render(parameters => parameters.Add(p => p.Id, (long?)null));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.FindAll("#habit-component"), Is.Empty);
            await _app.JsInterop.Received(1).FocusElementById($"habit-item-{runId}");
        });
    }

    [Test]
    public async Task Embedded_OpenAndClose_StayOnTheSamePage()
    {
        await Seed(null, Daily("Run", 2), Daily("Read", 1));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters.Add(p => p.IsEmbedded, true));
        string startUri = _app.Get<NavigationManager>().Uri;

        await cut.Find($"#habit-item-{runId}").ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#habit-component"), Has.Count.EqualTo(1));
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Read" }));
        });

        await cut.Find("[data-habits-step-11]").ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#habit-component"), Is.Empty);
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Run", "Read" }));
            Assert.That(_app.Get<NavigationManager>().Uri, Is.EqualTo(startUri));
        });
    }

    // Deleting closes the detail, and closing it releases the screen.
    [Test]
    public async Task Delete_WhileTheTimerRuns_ReleasesTheScreen()
    {
        await Seed(settings => { settings.TimerDim = TimerDim.Black; settings.TimerAlarm = true; }, Daily("Run", 2));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters.Add(p => p.IsEmbedded, true));

        await cut.Find($"#habit-item-{runId}").ClickAsync(new MouseEventArgs());
        cut.Find("select[aria-label='Duration minutes']").Change("30");

        _ = cut.Find("[data-habits-step-21] button[aria-label='Start']").ClickAsync(new MouseEventArgs());
        cut.WaitForElement("[data-habits-step-21] button[aria-label='Stop']");

        (bool, bool) started = (_app.Screen.IsAwake, _app.Screen.IsDimmed);

        await cut.Find("[data-habits-step-10]").ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.EqualTo((true, true)));
            Assert.That(cut.FindAll("#habit-component"), Is.Empty);
            Assert.That((_app.Screen.IsAwake, _app.Screen.IsDimmed), Is.EqualTo((false, false)));
        });
    }

    [Test]
    public async Task WideColumn_TheCalendarStripFillsTheRestOfTheRow()
    {
        _app.ColumnWidth = 800;
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        IElement strip = cut.Find("[data-habits-step-6]");

        Assert.Multiple(() =>
        {
            Assert.That(strip.ClassList, Does.Contain("d-flex"));
            Assert.That(strip.QuerySelectorAll("[role='gridcell']"), Has.Length.EqualTo((800 - 350) / 50));
            Assert.That(cut.Find($"#habit-item-{IdOf("Run")}").ParentElement!.GetAttribute("style"), Is.EqualTo("height: 50px;"));
        });
    }

    // From a column of 400 px the strip stands beside the title, in what is left of the row; below that it has a line of its own.
    [TestCase(300, false, 6)]
    [TestCase(399, false, 7)]
    [TestCase(400, true, 1)]
    [TestCase(449, true, 1)]
    [TestCase(450, true, 2)]
    public async Task CalendarStrip_StandsBesideTheTitleFromAColumnOf400(int columnWidth, bool beside, int cells)
    {
        _app.ColumnWidth = columnWidth;
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        IElement strip = cut.Find("[data-habits-step-6]");

        Assert.Multiple(() =>
        {
            Assert.That(strip.ClassList.Contains("d-flex"), Is.EqualTo(beside));
            Assert.That(strip.QuerySelectorAll("[role='gridcell']"), Has.Length.EqualTo(cells));
        });
    }

    [Test]
    public async Task EmbeddedOnAWideWindow_HasOneColumn_WithTheStripBelowTheTitle()
    {
        _app.ColumnWidth = 640;
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters
            .Add(p => p.IsEmbedded, true)
            .AddCascadingValue("WindowDimensions", new Dimensions { Width = 1920, Height = 900 }));

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll(".child-column"), Has.Count.EqualTo(1));
            Assert.That(cut.Find("[data-habits-step-6]").ClassList, Does.Not.Contain("d-flex"));
            Assert.That(cut.FindAll("[data-habits-step-6] [role='gridcell']"), Has.Count.EqualTo(640 / 50));
        });
    }

    // One column up to 1279 px: the open habit stands in place of its row. From 1280 px it has a column of its own and its row stays.
    [TestCase(400, 1)]
    [TestCase(767, 1)]
    [TestCase(768, 1)]
    [TestCase(1279, 1)]
    [TestCase(1280, 2)]
    [TestCase(1920, 2)]
    public async Task OpenHabit_HasAColumnOfItsOwnFrom1280(int width, int columns)
    {
        await Seed(null, Daily("Run", 2), Daily("Read", 1));
        long runId = IdOf("Run");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters
            .Add(p => p.Id, runId)
            .AddCascadingValue("WindowDimensions", new Dimensions { Width = width, Height = 900 }));

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll(".child-column"), Has.Count.EqualTo(columns));
            Assert.That(cut.FindAll(".child-column")[^1].QuerySelectorAll("#habit-component"), Has.Length.EqualTo(1));
            Assert.That(Titles(cut), Is.EqualTo(columns == 2 ? new[] { "Run", "Read" } : new[] { "Read" }));
        });
    }

    [TestCase(400, 0)]
    [TestCase(1279, 0)]
    [TestCase(1280, 1)]
    public async Task NothingOpen_TheStatisticsAreInTheLastColumn(int width, int column)
    {
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters
            .AddCascadingValue("WindowDimensions", new Dimensions { Width = width, Height = 900 }));

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll(".child-column"), Has.Count.EqualTo(column + 1));
            Assert.That(cut.FindAll(".child-column")[^1].TextContent, Does.Contain("This week"));
            Assert.That(cut.FindComponents<OpenHabitTracker.Blazor.Components.HabitsStatisticsComponent>(), Has.Count.EqualTo(1));
        });
    }

    // --- The width of the column ---

    [Test]
    public async Task ColumnWidth_NotReportedYet_ShowsTheAddButtonAndNoList()
    {
        _app.ColumnWidth = 0;
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("button.oht-add-new"), Has.Count.EqualTo(1));
            Assert.That(Titles(cut), Is.Empty);
        });
    }

    [TestCase(800, 300, false, 6)]
    [TestCase(300, 800, true, 9)]
    [TestCase(399, 400, true, 1)]
    [TestCase(400, 399, false, 7)]
    public async Task ColumnWidth_Changed_DrawsTheStripForTheNewWidth(int before, int after, bool beside, int cells)
    {
        _app.ColumnWidth = before;
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Instance.OnWidthChanged(after);

        IElement strip = cut.Find("[data-habits-step-6]");

        Assert.Multiple(() =>
        {
            Assert.That(strip.ClassList.Contains("d-flex"), Is.EqualTo(beside));
            Assert.That(strip.QuerySelectorAll("[role='gridcell']"), Has.Length.EqualTo(cells));
            Assert.That(strip.QuerySelectorAll("[role='gridcell']").Last().ClassList, Does.Contain("oht-today"));
        });
    }

    // A call from the browser has no culture of its own, and the dates would be written in the device's language.
    [Test]
    public async Task ColumnWidth_Changed_SetsTheLanguageOfTheApp()
    {
        await Seed(null, Daily("Run", 2));
        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();
        _app.CultureTarget.ClearReceivedCalls();

        await cut.Instance.OnWidthChanged(500);

        _app.CultureTarget.ReceivedWithAnyArgs(1).Apply(default!, default!);
    }

    // A detail that is created again loses the text that is typed in it.
    [Test]
    public async Task ColumnWidth_ChangedTogetherWithTheOrder_KeepsTheOpenDetail()
    {
        await Seed(null, Daily("Run", 3), Daily("Read", 2));
        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters.Add(p => p.Id, IdOf("Read")));

        bool DetailIsFirst() => cut.Markup.IndexOf("id=\"habit-component\"", StringComparison.Ordinal) < cut.Markup.IndexOf($"habit-item-{IdOf("Run")}", StringComparison.Ordinal);

        HabitComponent detail = cut.FindComponent<HabitComponent>().Instance;
        bool firstBefore = DetailIsFirst();

        // Done just now, so it goes from the first place to the last.
        _app.ClientState.Habits![IdOf("Run")].LastTimeDoneAt = DateTime.Now;
        await cut.Instance.OnWidthChanged(500);

        Assert.Multiple(() =>
        {
            Assert.That((firstBefore, DetailIsFirst()), Is.EqualTo((false, true)));
            Assert.That(cut.FindComponent<HabitComponent>().Instance, Is.SameAs(detail));
        });
    }

    [Test]
    public async Task ColumnWidth_ChangedWhileTheCompletionDialogIsOpen_TheDialogStaysAndRecordsOnItsHabit()
    {
        await Seed(settings => settings.CompletionTimePrompt = CompletionTimePrompt.Always, Daily("Run", 3), Daily("Read", 2));
        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await Strip(cut, "Run").QuerySelectorAll("[role='gridcell']").Last().ClickAsync(new MouseEventArgs());
        _app.ClientState.Habits![IdOf("Run")].LastTimeDoneAt = DateTime.Now;
        await cut.Instance.OnWidthChanged(500);

        Assert.That((Titles(cut)[0], cut.FindAll("[role='dialog']").Count), Is.EqualTo(("Read", 1)));

        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetTimes(IdOf("Run")), Has.Count.EqualTo(1));
            Assert.That(await _app.Store.GetTimes(IdOf("Read")), Is.Empty);
        });
    }

    [Test]
    public async Task Column_IsObservedOnce_AndNoLongerWhenThePageIsLeft()
    {
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();
        await cut.Instance.OnWidthChanged(500);
        cut.Render();

        string id = (string)_app.JsInterop.ReceivedCalls().Single(x => x.GetMethodInfo().Name == nameof(IJsInterop.ObserveElementWidth)).GetArguments()[0]!;
        await _app.JsInterop.DidNotReceive().UnobserveElementWidth(Arg.Any<string>());

        await _app.Ctx.DisposeComponentsAsync();

        Assert.That(id, Is.Not.Empty);
        await _app.JsInterop.Received(1).UnobserveElementWidth(id);
    }

    // The connection of a self-hosted page can be gone before the page, and a report can still be on its way.
    [Test]
    public async Task PageLeft_TheConnectionIsGone_NeitherTheEndNorALateReportThrows()
    {
        await Seed(null, Daily("Run", 2));
        _app.JsInterop.UnobserveElementWidth(Arg.Any<string>()).Returns(_ => ValueTask.FromException(new JSDisconnectedException("gone")));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();
        Habits page = cut.Instance;
        int renders = cut.RenderCount;

        // Called here, because an exception from the framework's own call would not reach the test.
        await Assert.DoesNotThrowAsync(async () => await page.DisposeAsync());

        await _app.Ctx.DisposeComponentsAsync();
        await page.OnWidthChanged(500);

        Assert.That(cut.RenderCount, Is.EqualTo(renders));
    }

    [Test]
    public async Task SmallCalendar_ClickToday_UpdatesTheBadge()
    {
        await Seed(null, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("[data-habits-step-6] button.border-primary-subtle").ClickAsync(new MouseEventArgs());

        Assert.That(Text(Badge(cut, "Run")), Is.EqualTo("0 m (0%)"));
    }

    // The page is not redrawn here at midnight, as when the tap comes before the redraw: the cell that was today must not record on yesterday.
    [TestCase(Period.Day)]
    [TestCase(Period.Week)]
    public async Task SmallCalendar_ClickOnAStripDrawnYesterday_StoresNothingAndDrawsItAgain(Period period)
    {
        // a Sunday, so the next day is in another week too
        _app.Clock.AdjustTime(new DateTimeOffset(new DateTime(2027, 3, 28, 23, 58, 0)).ToUniversalTime());

        HabitModel habit = new() { Title = "Run", RepeatPeriod = period, CreatedAt = _app.Now.AddDays(-30), TimesDone = [] };
        await Seed(settings => { InPeriods(settings); settings.CompletionTimePrompt = CompletionTimePrompt.Never; }, habit);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();
        string shownBefore = LastLabel(cut, "Run");

        _app.Clock.AdjustTime(_app.Clock.GetUtcNow().AddMinutes(5));

        await Strip(cut, "Run").QuerySelectorAll("[role='gridcell']").Last().ClickAsync(new MouseEventArgs());

        string shownAfter = LastLabel(cut, "Run");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(shownBefore, Is.EqualTo(period == Period.Day ? "28" : "W12"));
            Assert.That(shownAfter, Is.EqualTo(period == Period.Day ? "29" : "W13"));
            Assert.That(await _app.Store.GetTimes(IdOf("Run")), Is.Empty);
        });

        await Strip(cut, "Run").QuerySelectorAll("[role='gridcell']").Last().ClickAsync(new MouseEventArgs());

        Assert.That((await _app.Store.GetTimes(IdOf("Run"))).Select(x => x.StartedAt), Is.EqualTo(new[] { new DateTime(2027, 3, 29, 0, 3, 0) }));
    }

    private async Task SeedTwoCategories(Action<SettingsModel> configure)
    {
        ClientState clientState = await _app.Start(settings =>
        {
            settings.ShowGroupedByCategory = true;
            configure(settings);
        });

        await clientState.AddUserData(
        [
            new CategoryModel { Title = "Health", Habits = [Daily("Run", 2)] },
            new CategoryModel { Title = "Home", Habits = [Daily("Dust", 1)] }
        ]);
    }

    private long CategoryIdOf(string title) => _app.ClientState.Categories!.Values.Single(x => x.Title == title).Id;

    [Test]
    public async Task GroupedByCategory_HeaderClick_FoldsTheGroupStoresItAndReportsIt()
    {
        await SeedTwoCategories(_ => { });
        int reported = 0;

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>(parameters => parameters.Add(p => p.OnIsCollapsedChanged, () => reported++));

        await cut.FindAll("button.btn-plain.border-0").First(x => x.TextContent.Contains("Health")).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Dust" }));
            Assert.That((await _app.Store.GetCategory(CategoryIdOf("Health")))!.IsCollapsed, Is.True);
            Assert.That(reported, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GroupedByCategory_HiddenCategory_IsLeftOut()
    {
        await SeedTwoCategories(_ => { });
        _app.ClientState.Settings.HiddenCategoryIds.Add(CategoryIdOf("Home"));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(Titles(cut), Is.EqualTo(new[] { "Run" }));
    }

    [TestCase(FilterDisplay.RadioButtons)]
    [TestCase(FilterDisplay.SelectOptions)]
    public async Task GroupedByCategory_OneSelectedCategory_IsTheOnlyGroup(FilterDisplay display)
    {
        await SeedTwoCategories(settings => settings.CategoryFilterDisplay = display);
        _app.ClientState.Settings.SelectedCategoryId = CategoryIdOf("Home");

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(Titles(cut), Is.EqualTo(new[] { "Dust" }));
    }

    [Test]
    public async Task Help_StartsTheHabitsTour()
    {
        await Seed(settings => settings.ShowHelp = true, Daily("Run", 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        await cut.Find("button[aria-label='Help']").ClickAsync(new MouseEventArgs());

        await _app.GTourService.Received(1).StartTour("habits");
    }

    // --- Calendars in repeat periods ---

    private static HabitModel Periodic(string title, Period period, double daysSinceDone)
    {
        HabitModel habit = Daily(title, daysSinceDone);
        habit.RepeatPeriod = period;
        return habit;
    }

    private static void InPeriods(SettingsModel settings)
    {
        settings.ShowSmallCalendarInRepeatPeriod = true;
        settings.FirstDayOfWeek = DayOfWeek.Monday;
    }

    private IElement Strip(IRenderedComponent<Habits> cut, string title) =>
        cut.Find($"#habit-item-{IdOf(title)}").ParentElement!.ParentElement!.QuerySelector("[data-habits-step-6]")!;

    // The text on the main line of the last cell, the period of today.
    private string LastLabel(IRenderedComponent<Habits> cut, string title) =>
        Strip(cut, title).QuerySelectorAll("[role='gridcell']").Last().ChildNodes[0].TextContent.Trim();

    // Monday weeks carry their ISO number.
    private static string LabelOfToday(Period unit, DateTime today) => unit switch
    {
        Period.Week => $"W{ISOWeek.GetWeekOfYear(today)}",
        Period.Month => today.ToString("MMM"),
        Period.Year => today.ToString("yyyy"),
        _ => today.Day.ToString()
    };

    // The expectation on the day the test started, or on the day after midnight.
    private static IResolveConstraint TodayOf(Period unit, DateTime before) =>
        Is.EqualTo(LabelOfToday(unit, before)).Or.EqualTo(LabelOfToday(unit, DateTime.Today));

    [Test]
    public async Task InRepeatPeriods_EachRowDrawsItsOwnUnitAndAClickStoresOnThatHabitAlone()
    {
        DateTime before = DateTime.Today;
        await Seed(InPeriods, Periodic("Run", Period.Day, 2), Periodic("Swim", Period.Week, 2), Periodic("Paint", Period.Month, 2), Periodic("Travel", Period.Year, 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.Multiple(() =>
        {
            Assert.That(LastLabel(cut, "Run"), TodayOf(Period.Day, before));
            Assert.That(LastLabel(cut, "Swim"), TodayOf(Period.Week, before));
            Assert.That(LastLabel(cut, "Paint"), TodayOf(Period.Month, before));
            Assert.That(LastLabel(cut, "Travel"), TodayOf(Period.Year, before));
            Assert.That(Strip(cut, "Swim").QuerySelectorAll("[role='gridcell']"), Has.Length.EqualTo(300 / 50));
        });

        await Strip(cut, "Swim").QuerySelector("button.border-primary-subtle")!.ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetTimes(IdOf("Swim"))).Count, Is.EqualTo(1));
            Assert.That((await _app.Store.GetTimes(IdOf("Run"))).Count, Is.Zero);
            Assert.That((await _app.Store.GetTimes(IdOf("Paint"))).Count, Is.Zero);
            Assert.That((await _app.Store.GetTimes(IdOf("Travel"))).Count, Is.Zero);
        });
    }

    [Test]
    public async Task InRepeatPeriods_ARowThatMovesAfterAClick_BothRowsKeepTheirOwnUnit()
    {
        DateTime before = DateTime.Today;
        await Seed(InPeriods, Periodic("Swim", Period.Week, 14), Periodic("Run", Period.Day, 0.5));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.That(Titles(cut), Is.EqualTo(new[] { "Swim", "Run" }));

        await Strip(cut, "Swim").QuerySelector("button.border-primary-subtle")!.ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(Titles(cut), Is.EqualTo(new[] { "Run", "Swim" }));
            Assert.That(LastLabel(cut, "Run"), TodayOf(Period.Day, before));
            Assert.That(LastLabel(cut, "Swim"), TodayOf(Period.Week, before));
        });
    }

    [Test]
    public async Task InRepeatPeriods_WideWindow_TheRepeatPeriodChangedInTheDetailRedrawsTheRowAtOnce()
    {
        DateTime before = DateTime.Today;
        await Seed(InPeriods, Daily("Run", 2));

        IRenderedComponent<Habits> cut = RenderWide(IdOf("Run"));

        Assert.That(LastLabel(cut, "Run"), TodayOf(Period.Day, before));

        cut.Find(".child-column select[aria-label='Repeat period']").Change(nameof(Period.Week));

        Assert.Multiple(() =>
        {
            Assert.That(LastLabel(cut, "Run"), TodayOf(Period.Week, before));
            Assert.That(Text(Badge(cut, "Run")), Is.EqualTo("2 d (29%)"));
        });
    }

    [Test]
    public async Task InRepeatPeriods_WithTheSmallCalendarOff_ShowsTheButtonAndNoStrip()
    {
        await Seed(settings => { InPeriods(settings); settings.ShowSmallCalendar = false; }, Periodic("Swim", Period.Week, 2));

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[data-habits-step-4]"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[data-habits-step-6]"), Is.Empty);
        });
    }
}
