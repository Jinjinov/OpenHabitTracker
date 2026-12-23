using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Blazor.Layout;
using OpenHabitTracker.Blazor.Pages;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// The oht- classes a custom theme targets, on the element they name and only in the state they name.
// The cells follow today, so an expectation about today accepts the day before or after the render.
[TestFixture]
[SetCulture("en-US")]
public class ThemeClassesTests
{
    private AppTestContext _app = null!;
    private HabitModel _habit = null!;

    private async Task StartWith(Period repeatPeriod = Period.Day, int repeatCount = 1, Weekdays weekdays = Weekdays.None,
        bool smallInPeriods = false, bool largeInPeriods = false, params DateTime[] done)
    {
        _app = new AppTestContext();

        ClientState clientState = await _app.Start(settings =>
        {
            settings.ShowSmallCalendarInRepeatPeriod = smallInPeriods;
            settings.ShowLargeCalendarInRepeatPeriod = largeInPeriods;
            settings.FirstDayOfWeek = DayOfWeek.Monday;
        });

        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [new HabitModel
        {
            Title = "Run", RepeatCount = repeatCount, RepeatInterval = 1, RepeatPeriod = repeatPeriod, RepeatWeekdays = weekdays,
            CreatedAt = DateTime.Today.AddYears(-3),
            TimesDone = [.. done.Select(x => new TimeModel { StartedAt = x, CompletedAt = x, Quantity = 1 })]
        }] }]);

        await _app.Get<IHabitService>().Initialize();

        _habit = clientState.Habits!.Values.Single();
        _habit.TimesDone = null;
        _habit.TimesDoneByDay = null;
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private IRenderedComponent<CalendarComponent> RenderSmall(int columnWidth = 350) =>
        _app.Ctx.Render<CalendarComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.HabitChanged, (HabitModel? _) => { })
            .Add(p => p.ColumnWidth, columnWidth));

    private IRenderedComponent<CalendarComponent> RenderLarge() =>
        _app.Ctx.Render<CalendarComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.HabitChanged, (HabitModel? _) => { })
            .Add(p => p.DisplayMonth, true));

    private static IReadOnlyList<IElement> Cells(IRenderedComponent<CalendarComponent> cut) => cut.FindAll("button[role='gridcell']");

    // The part of the label before what was done: the day, or the period.
    private static string NameOf(IElement cell) => cell.GetAttribute("aria-label")!.Split(" — ")[0];

    private static string DayName(DateTime day) => day.ToString("dddd, MMMM d");

    private static IElement Day(IRenderedComponent<CalendarComponent> cut, DateTime day) => Cells(cut).Single(x => NameOf(x) == DayName(day));

    private static List<string> Named(IRenderedComponent<CalendarComponent> cut, string themeClass) =>
        [.. Cells(cut).Where(x => x.ClassList.Contains(themeClass)).Select(NameOf)];

    private static List<int> Indexes(IRenderedComponent<CalendarComponent> cut, string themeClass) =>
        [.. Cells(cut).Select((cell, index) => (cell, index)).Where(x => x.cell.ClassList.Contains(themeClass)).Select(x => x.index)];

    // --- Cell parts ---

    [Test]
    public async Task DayCell_CarriesTheCellAndItsUnit()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Has.Count.EqualTo(7));
            Assert.That(Cells(cut).Select(x => x.ClassList.Contains("oht-cell") && x.ClassList.Contains("oht-cell-day")), Is.All.True);
        });
    }

    [TestCase(Period.Week, "oht-cell-week")]
    [TestCase(Period.Month, "oht-cell-month")]
    [TestCase(Period.Year, "oht-cell-year")]
    public async Task PeriodCell_CarriesTheCellAndItsUnit(Period unit, string unitClass)
    {
        await StartWith(unit, smallInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Is.Not.Empty);
            Assert.That(Cells(cut).Select(x => x.ClassList.Contains("oht-cell") && x.ClassList.Contains(unitClass) && !x.ClassList.Contains("oht-cell-day")), Is.All.True);
        });
    }

    // --- Done and partial ---

    [Test]
    public async Task DayCell_DonePartialAndEmpty_AreMarkedByWhatTheDayReached()
    {
        DateTime today = DateTime.Today;
        DateTime done = today.AddDays(-2);
        DateTime partial = today.AddDays(-3);
        DateTime empty = today.AddDays(-4);

        await StartWith(repeatCount: 2, done: [done.AddHours(8), done.AddHours(9), partial.AddHours(8)]);

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        Assert.Multiple(() =>
        {
            Assert.That(Day(cut, done).ClassList, Does.Contain("oht-done").And.Not.Contain("oht-partial"));
            Assert.That(Day(cut, partial).ClassList, Does.Contain("oht-partial").And.Not.Contain("oht-done"));
            Assert.That(Day(cut, empty).ClassList, Does.Not.Contain("oht-done").And.Not.Contain("oht-partial"));
        });
    }

    [Test]
    public async Task PeriodCell_DoneAndEmpty_AreMarkedByWhatThePeriodReached()
    {
        DateTime today = DateTime.Today;
        DateTime lastYear = new(today.Year - 1, 6, 15, 8, 0, 0);

        await StartWith(Period.Year, smallInPeriods: true, done: [lastYear]);

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        List<string> doneYears = Named(cut, "oht-done");

        Assert.Multiple(() =>
        {
            Assert.That(doneYears, Is.EqualTo(new[] { lastYear.ToString("yyyy") }));
            Assert.That(Named(cut, "oht-partial"), Is.Empty);
        });
    }

    // --- Today ---

    [Test]
    public async Task DayCell_Today_IsTheOnlyCellMarkedToday()
    {
        await StartWith();

        DateTime before = DateTime.Today;
        IRenderedComponent<CalendarComponent> cut = RenderSmall();
        DateTime after = DateTime.Today;

        Assert.That(Named(cut, "oht-today"), Is.EqualTo(new[] { DayName(before) }).Or.EqualTo(new[] { DayName(after) }));
    }

    [TestCase(Period.Week)]
    [TestCase(Period.Month)]
    [TestCase(Period.Year)]
    public async Task PeriodCell_CurrentPeriod_IsTheOnlyCellMarkedToday(Period unit)
    {
        await StartWith(unit, smallInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        // The strip ends on the current period.
        Assert.That(Indexes(cut, "oht-today"), Is.EqualTo(new[] { Cells(cut).Count - 1 }));
    }

    // --- Selected ---

    [Test]
    public async Task LargeCalendar_SelectedCell_IsTheOnlyCellMarkedSelected_UntilItIsClickedAgain()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderLarge();

        Assert.That(Indexes(cut, "oht-selected"), Is.Empty);

        await Cells(cut)[10].ClickAsync(new MouseEventArgs());

        Assert.That(Indexes(cut, "oht-selected"), Is.EqualTo(new[] { 10 }));

        await Cells(cut)[10].ClickAsync(new MouseEventArgs());

        Assert.That(Indexes(cut, "oht-selected"), Is.Empty);
    }

    // --- Scheduled and weekend ---

    [Test]
    public async Task DayCell_Scheduled_MarksTheChosenWeekdaysOnly()
    {
        await StartWith(Period.Week, repeatCount: 2, weekdays: Weekdays.Wednesday | Weekdays.Saturday);

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        List<string> expected = [.. Cells(cut).Select(NameOf).Where(x => x.StartsWith("Wednesday") || x.StartsWith("Saturday"))];

        Assert.Multiple(() =>
        {
            Assert.That(expected, Has.Count.EqualTo(2));
            Assert.That(Named(cut, "oht-scheduled"), Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task DayCell_Weekend_MarksSaturdayAndSundayOnly()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        List<string> expected = [.. Cells(cut).Select(NameOf).Where(x => x.StartsWith("Saturday") || x.StartsWith("Sunday"))];

        Assert.Multiple(() =>
        {
            Assert.That(expected, Has.Count.EqualTo(2));
            Assert.That(Named(cut, "oht-weekend"), Is.EqualTo(expected));
        });
    }

    [Test]
    public async Task PeriodCell_HasNoWeekendAndNoScheduledDay()
    {
        await StartWith(Period.Week, repeatCount: 2, weekdays: Weekdays.Saturday | Weekdays.Sunday, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderLarge();

        Assert.Multiple(() =>
        {
            Assert.That(Named(cut, "oht-weekend"), Is.Empty);
            Assert.That(Named(cut, "oht-scheduled"), Is.Empty);
        });
    }

    // --- Outside ---

    [Test]
    public async Task LargeCalendar_DayCellsOfOtherMonths_AreMarkedOutside()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderLarge();

        string shownMonth = cut.Find("div.input-group.mb-1 span.input-group-text").TextContent.Trim();

        // The day name is "Weekday, Month d".
        List<string> expected = [.. Cells(cut).Select(NameOf).Where(x => x.Split(", ")[1].Split(' ')[0] != shownMonth)];

        Assert.Multiple(() =>
        {
            Assert.That(expected, Is.Not.Empty);
            Assert.That(Named(cut, "oht-outside"), Is.EqualTo(expected));
        });
    }

    // A grid of weeks has 56 cells from week 1, and a year has 52 or 53 weeks.
    [Test]
    public async Task LargeCalendar_WeekCellsOfTheNextYear_AreMarkedOutside()
    {
        await StartWith(Period.Week, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderLarge();

        List<int> outside = Indexes(cut, "oht-outside");

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Has.Count.EqualTo(56));
            Assert.That(outside, Is.EqualTo(Enumerable.Range(52, 4).ToList()).Or.EqualTo(Enumerable.Range(53, 3).ToList()));
        });
    }

    // A strip of 20 months ends on the current month, so it always reaches into the year before.
    [Test]
    public async Task SmallCalendar_MonthCellsOfTheYearBefore_AreMarkedOutside()
    {
        await StartWith(Period.Month, smallInPeriods: true);

        DateTime before = DateTime.Today;
        IRenderedComponent<CalendarComponent> cut = RenderSmall(columnWidth: 1000);
        DateTime after = DateTime.Today;

        List<int> Expected(DateTime today) => [.. Enumerable.Range(0, 20).Where(i => today.AddMonths(i - 19).Year != today.Year)];

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Has.Count.EqualTo(20));
            Assert.That(Indexes(cut, "oht-outside"), Is.EqualTo(Expected(before)).Or.EqualTo(Expected(after)));
        });
    }

    [Test]
    public async Task LargeCalendar_MonthCells_AreNeverOutside()
    {
        await StartWith(Period.Month, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderLarge();

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Has.Count.EqualTo(12));
            Assert.That(Indexes(cut, "oht-outside"), Is.Empty);
        });
    }

    [Test]
    public async Task YearCells_AreNeverOutside()
    {
        await StartWith(Period.Year, smallInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Has.Count.EqualTo(7));
            Assert.That(Indexes(cut, "oht-outside"), Is.Empty);
        });
    }

    [Test]
    public async Task SmallCalendar_DayCellsOfTheShownMonth_AreNotOutside()
    {
        await StartWith();

        DateTime before = DateTime.Today;
        IRenderedComponent<CalendarComponent> cut = RenderSmall();
        DateTime after = DateTime.Today;

        // The strip shows the month of today, so only its days before the 1st are outside.
        List<string> Expected(DateTime today) => [.. Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).Where(x => x.Month != today.Month).Select(DayName)];

        Assert.That(Named(cut, "oht-outside"), Is.EqualTo(Expected(before)).Or.EqualTo(Expected(after)));
    }

    // --- Pages, details and the layout ---

    private async Task<ClientState> StartPages(Action<SettingsModel>? configure = null, int columnWidth = 300)
    {
        _app = new AppTestContext();

        _app.Ctx.Services.AddSingleton(Substitute.For<INavBarFragment>());

        // The habit list waits for the column width, and under 400 the calendar sits under each row.
        _app.JsInterop.GetElementDimensions(Arg.Any<ElementReference>()).Returns(Task.FromResult(new Dimensions { Width = columnWidth, Height = 800 }));
        _app.JsInterop.GetWindowDimensions().Returns(new Dimensions { Width = 1400, Height = 900 });

        return await _app.Start(configure);
    }

    private static HabitModel Daily(string title, double daysSinceDone) =>
        new() { Title = title, LastTimeDoneAt = DateTime.Now.AddDays(-daysSinceDone), CreatedAt = DateTime.Now.AddDays(-30), TimesDone = [] };

    private static IElement RowOf<T>(IRenderedComponent<T> cut, string kind, long id) where T : IComponent =>
        cut.Find($"#{kind}-item-{id}").Closest(".oht-row")!;

    private static List<string> ThemeClassesOf(IElement element, string prefix) => [.. element.ClassList.Where(x => x.StartsWith(prefix))];

    [TestCase(0.7999, "oht-urgency-ok")]
    [TestCase(0.8, "oht-urgency-soon")]
    [TestCase(0.9999, "oht-urgency-soon")]
    [TestCase(1.0, "oht-urgency-late")]
    public async Task HabitRow_Urgency_FollowsTheRatioOfTheBadge(double daysSinceDone, string expected)
    {
        ClientState clientState = await StartPages();
        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [Daily("Run", daysSinceDone)] }]);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        IElement row = RowOf(cut, "habit", clientState.Habits!.Values.Single().Id);

        Assert.Multiple(() =>
        {
            Assert.That(ThemeClassesOf(row, "oht-urgency-"), Is.EqualTo(new[] { expected }));
            Assert.That(ThemeClassesOf(row.QuerySelector(".oht-status")!, "oht-urgency-"), Is.EqualTo(new[] { expected }));
        });
    }

    [Test]
    public async Task Task_Done_MarksTheRowTheDetailAndTheDoneButton_AndAnOpenTaskNone()
    {
        ClientState clientState = await StartPages(settings => settings.HideCompletedTasks = false);
        await clientState.AddUserData([new CategoryModel { Title = "Work", Tasks =
        [
            new TaskModel { Title = "Finished", CreatedAt = DateTime.Now.AddDays(-3), StartedAt = DateTime.Now.AddDays(-2), CompletedAt = DateTime.Now.AddDays(-1) },
            new TaskModel { Title = "Open", CreatedAt = DateTime.Now.AddDays(-3) }
        ] }]);

        TaskModel finished = clientState.Tasks!.Values.Single(x => x.Title == "Finished");
        TaskModel open = clientState.Tasks!.Values.Single(x => x.Title == "Open");

        IRenderedComponent<Tasks> list = _app.Ctx.Render<Tasks>();
        IRenderedComponent<TaskComponent> finishedDetail = _app.Ctx.Render<TaskComponent>(parameters => parameters.Add(p => p.Task, finished));
        IRenderedComponent<TaskComponent> openDetail = _app.Ctx.Render<TaskComponent>(parameters => parameters.Add(p => p.Task, open));

        Assert.Multiple(() =>
        {
            Assert.That(RowOf(list, "task", finished.Id).ClassList, Does.Contain("oht-done"));
            Assert.That(RowOf(list, "task", finished.Id).QuerySelector(".oht-done-button")!.ClassList, Does.Contain("oht-done"));
            Assert.That(finishedDetail.Find(".oht-detail").ClassList, Does.Contain("oht-done"));
            Assert.That(finishedDetail.Find(".oht-done-button").ClassList, Does.Contain("oht-done"));

            Assert.That(RowOf(list, "task", open.Id).ClassList, Does.Not.Contain("oht-done"));
            Assert.That(RowOf(list, "task", open.Id).QuerySelector(".oht-done-button")!.ClassList, Does.Not.Contain("oht-done"));
            Assert.That(openDetail.Find(".oht-detail").ClassList, Does.Not.Contain("oht-done"));
            Assert.That(openDetail.Find(".oht-done-button").ClassList, Does.Not.Contain("oht-done"));
        });
    }

    [Test]
    public async Task ChecklistItem_Done_IsMarkedDone_AndAnOpenItemIsNot()
    {
        ClientState clientState = await StartPages();
        await clientState.AddUserData([new CategoryModel { Title = "Trip", Tasks = [new TaskModel
        {
            Title = "Pack", CreatedAt = DateTime.Now.AddDays(-1),
            Items = [new ItemModel { Title = "Passport", DoneAt = DateTime.Now.AddHours(-1) }, new ItemModel { Title = "Tickets" }]
        }] }]);

        IRenderedComponent<Tasks> cut = _app.Ctx.Render<Tasks>();

        IElement Item(string title) => cut.FindAll(".oht-item").Single(x => x.TextContent.Trim() == title);

        Assert.Multiple(() =>
        {
            Assert.That(Item("Passport").ClassList, Does.Contain("oht-done"));
            Assert.That(Item("Tickets").ClassList, Does.Not.Contain("oht-done"));
        });
    }

    [TestCase("bg-transparent", "oht-color-transparent")]
    [TestCase("bg-body", "oht-color-body")]
    [TestCase("bg-body-secondary", "oht-color-body-secondary")]
    [TestCase("bg-body-tertiary", "oht-color-body-tertiary")]
    [TestCase("bg-primary-subtle", "oht-color-primary")]
    [TestCase("bg-secondary-subtle", "oht-color-secondary")]
    [TestCase("bg-success-subtle", "oht-color-success")]
    [TestCase("bg-danger-subtle", "oht-color-danger")]
    [TestCase("bg-warning-subtle", "oht-color-warning")]
    [TestCase("bg-info-subtle", "oht-color-info")]
    [TestCase("bg-light-subtle", "oht-color-light")]
    [TestCase("bg-dark-subtle", "oht-color-dark")]
    public async Task Color_MarksTheRowTheDetailTheChecklistAndTheNewForm(string color, string themeClass)
    {
        ClientState clientState = await StartPages();
        await clientState.AddUserData([new CategoryModel
        {
            Title = "Misc",
            Notes = [new NoteModel { Title = "Idea", Content = "Text", Color = color, CreatedAt = DateTime.Now.AddDays(-1) }],
            Tasks = [new TaskModel { Title = "Pack", Color = color, CreatedAt = DateTime.Now.AddDays(-1), Items = [new ItemModel { Title = "Passport" }] }]
        }]);

        NoteModel note = clientState.Notes!.Values.Single();
        TaskModel task = clientState.Tasks!.Values.Single();

        _app.Get<INoteService>().NewNote = new NoteModel { Color = color };

        IRenderedComponent<Notes> notes = _app.Ctx.Render<Notes>();
        IRenderedComponent<Tasks> tasks = _app.Ctx.Render<Tasks>();
        IRenderedComponent<NoteComponent> detail = _app.Ctx.Render<NoteComponent>(parameters => parameters.Add(p => p.Note, note));

        Assert.Multiple(() =>
        {
            Assert.That(ThemeClassesOf(RowOf(notes, "note", note.Id).QuerySelector(".oht-row-main")!, "oht-color-"), Is.EqualTo(new[] { themeClass }));
            Assert.That(ThemeClassesOf(notes.Find(".oht-new-form"), "oht-color-"), Is.EqualTo(new[] { themeClass }));
            Assert.That(ThemeClassesOf(detail.Find(".oht-detail"), "oht-color-"), Is.EqualTo(new[] { themeClass }));
            Assert.That(ThemeClassesOf(RowOf(tasks, "task", task.Id).QuerySelector(".oht-items")!, "oht-color-"), Is.EqualTo(new[] { themeClass }));
        });
    }

    [TestCase(300, false)]
    [TestCase(850, true)]
    public async Task HabitRow_Calendar_IsTheLastChildOfTheMainPartWhenNarrow_AndItsSiblingWhenWide(int columnWidth, bool beside)
    {
        ClientState clientState = await StartPages(columnWidth: columnWidth);
        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [Daily("Run", 0.5)] }]);

        IRenderedComponent<Habits> cut = _app.Ctx.Render<Habits>();

        IElement row = RowOf(cut, "habit", clientState.Habits!.Values.Single().Id);
        IElement main = row.Children[0];

        Assert.Multiple(() =>
        {
            Assert.That(main.ClassList, Does.Contain("oht-row-main"));

            if (beside)
            {
                Assert.That(row.Children.Select(x => x.ClassList.Contains("oht-row-calendar")), Is.EqualTo(new[] { false, true }));
                Assert.That(main.QuerySelectorAll(".oht-row-calendar"), Is.Empty);
            }
            else
            {
                Assert.That(row.Children, Has.Length.EqualTo(1));
                Assert.That(main.LastElementChild!.ClassList, Does.Contain("oht-row-calendar"));
            }
        });
    }

    [Test]
    public async Task DayCell_Date_IsTheFirstChild_AndHoldsExactlyTheDayNumber()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderSmall();

        Assert.Multiple(() =>
        {
            foreach (IElement cell in Cells(cut))
            {
                // The day name is "Weekday, Month d".
                string day = NameOf(cell).Split(' ')[^1];

                Assert.That(cell.FirstElementChild!.ClassList, Does.Contain("oht-cell-date"), NameOf(cell));
                Assert.That(cell.FirstElementChild!.TextContent, Is.EqualTo(day), NameOf(cell));
            }
        });
    }

    [TestCase("habit")]
    [TestCase("task")]
    [TestCase("note")]
    public async Task DetailFrame_HoldsTheDetailAndItsCloseRow_AndNothingElse(string kind)
    {
        ClientState clientState = await StartPages(settings => settings.ShowHelp = true);
        await clientState.AddUserData([new CategoryModel
        {
            Title = "Misc",
            Habits = [Daily("Run", 0.5)],
            Tasks = [new TaskModel { Title = "Pack", CreatedAt = DateTime.Now.AddDays(-1) }],
            Notes = [new NoteModel { Title = "Idea", Content = "Text", CreatedAt = DateTime.Now.AddDays(-1) }]
        }]);

        await _app.Get<IHabitService>().Initialize();

        IElement frame = kind switch
        {
            "habit" => _app.Ctx.Render<HabitComponent>(parameters => parameters.Add(p => p.Habit, clientState.Habits!.Values.Single())).Find(".oht-detail-frame"),
            "task" => _app.Ctx.Render<TaskComponent>(parameters => parameters.Add(p => p.Task, clientState.Tasks!.Values.Single())).Find(".oht-detail-frame"),
            _ => _app.Ctx.Render<NoteComponent>(parameters => parameters.Add(p => p.Note, clientState.Notes!.Values.Single())).Find(".oht-detail-frame")
        };

        Assert.Multiple(() =>
        {
            Assert.That(frame.Children, Has.Length.EqualTo(2));
            Assert.That(frame.Children[0].ClassList, Does.Contain("oht-detail").And.Contain($"oht-{kind}-detail"));
            Assert.That(frame.Children[1].ClassList, Does.Contain("oht-detail-close"));
        });
    }

    // What Themes.md lists. A class dropped from the markup, or one added to it and not here, fails the test below.
    private static readonly string[] Documented =
    [
        "oht-nav", "oht-main", "oht-sidebar", "oht-sidebar-header",
        "oht-list-stats", "oht-habits-stats", "oht-tasks-stats", "oht-notes-stats", "oht-completion-dialog",
        "oht-page-header", "oht-add-new", "oht-new-form", "oht-group-header",
        "oht-row", "oht-habit-row", "oht-task-row", "oht-note-row", "oht-row-main", "oht-row-header",
        "oht-priority", "oht-title", "oht-status", "oht-planned", "oht-done-button", "oht-content", "oht-row-calendar",
        "oht-detail-frame", "oht-detail", "oht-habit-detail", "oht-task-detail", "oht-note-detail", "oht-detail-header", "oht-delete-button",
        "oht-detail-close", "oht-close-button", "oht-detail-calendar",
        "oht-field", "oht-field-label", "oht-field-start", "oht-field-repeat", "oht-field-repeat-days", "oht-field-planned",
        "oht-field-duration", "oht-field-display", "oht-field-target", "oht-field-timer", "oht-field-category", "oht-field-color",
        "oht-field-started", "oht-field-completed", "oht-field-content",
        "oht-stat", "oht-stat-streaks", "oht-stat-time-spent", "oht-stat-elapsed", "oht-stat-repeat-interval",
        "oht-stat-average-interval", "oht-stat-ratio", "oht-stat-completed",
        "oht-chart", "oht-chart-target", "oht-chart-history", "oht-chart-year", "oht-chart-streaks", "oht-chart-frequency",
        "oht-created-updated",
        "oht-items", "oht-item", "oht-item-check", "oht-item-title", "oht-new-item",
        "oht-calendar", "oht-calendar-small", "oht-calendar-large", "oht-calendar-nav", "oht-calendar-weekdays", "oht-weekday",
        "oht-calendar-row", "oht-cell", "oht-cell-day", "oht-cell-week", "oht-cell-month", "oht-cell-year",
        "oht-cell-date", "oht-cell-value", "oht-calendar-count", "oht-completion",
        "oht-color-transparent", "oht-color-body", "oht-color-body-secondary", "oht-color-body-tertiary", "oht-color-primary",
        "oht-color-secondary", "oht-color-success", "oht-color-danger", "oht-color-warning", "oht-color-info", "oht-color-light", "oht-color-dark",
        "oht-urgency-ok", "oht-urgency-soon", "oht-urgency-late",
        "oht-done", "oht-partial", "oht-today", "oht-selected", "oht-scheduled", "oht-weekend", "oht-outside"
    ];

    // Themes.md names the colors once, after oht-color-<name>, as a list of names in backticks.
    [Test]
    public void ThemesMd_ListsExactlyTheDocumentedClasses()
    {
        string themesMd = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Themes.md"));

        string colorNames = themesMd.Split('\n').Single(line => line.Contains("The names are `"));

        HashSet<string> listed =
        [
            .. System.Text.RegularExpressions.Regex.Matches(themesMd, @"`\.?(oht-[a-z0-9-]+)").Select(x => x.Groups[1].Value).Where(x => x != "oht-color-"),
            .. System.Text.RegularExpressions.Regex.Matches(colorNames, @"`([a-z-]+)`").Select(x => $"oht-color-{x.Groups[1].Value}")
        ];

        Assert.Multiple(() =>
        {
            Assert.That(Documented.Except(listed), Is.Empty, "Documented but not in Themes.md");
            Assert.That(listed.Except(Documented), Is.Empty, "In Themes.md but not documented");
        });
    }

    private static void Collect<T>(IRenderedComponent<T> cut, HashSet<string> rendered) where T : IComponent
    {
        foreach (IElement element in cut.FindAll("[class]"))
            rendered.UnionWith(element.ClassList.Where(x => x.StartsWith("oht-")));
    }

    // Every setting that adds an element is on, and the data has every state a class names.
    [Test]
    public async Task EveryDocumentedClass_IsRendered_AndNoOtherOhtClassIs()
    {
        DateTime today = DateTime.Today;

        ClientState clientState = await StartPages(settings =>
        {
            settings.ShowPriorityDropdown = true;
            settings.ShowItemList = true;
            settings.ShowSmallCalendar = true;
            settings.ShowLargeCalendar = true;
            settings.ShowHabitStatistics = true;
            settings.ShowHabitCharts = true;
            settings.ShowCategory = true;
            settings.ShowColor = true;
            settings.ShowCreatedUpdated = true;
            settings.ShowGroupedByCategory = true;
            settings.HideCompletedTasks = false;
            settings.CompletionTimePrompt = CompletionTimePrompt.Always;
            settings.FirstDayOfWeek = DayOfWeek.Monday;
            settings.StartSidebar = nameof(Settings);
        });

        string[] colors =
        [
            "bg-transparent", "bg-body", "bg-body-secondary", "bg-body-tertiary", "bg-primary-subtle", "bg-secondary-subtle",
            "bg-success-subtle", "bg-danger-subtle", "bg-warning-subtle", "bg-info-subtle", "bg-light-subtle", "bg-dark-subtle"
        ];

        // Late was done two days ago, which is late at any time of today, so its strip has a done day.
        HabitModel late = Daily("Late", 2);
        late.TimesDone = [new TimeModel { StartedAt = today.AddDays(-2).AddHours(8), CompletedAt = today.AddDays(-2).AddHours(8), Quantity = 1 }];

        await clientState.AddUserData(
        [
            new CategoryModel { Title = "Health", Habits =
            [
                Daily("Ok", 0.5), Daily("Soon", 0.85), late,
                new HabitModel
                {
                    Title = "Stretch", RepeatPeriod = Period.Week, RepeatCount = 2, RepeatInterval = 1, RepeatWeekdays = Weekdays.Wednesday | Weekdays.Saturday,
                    DisplayMetric = DisplayMetric.Quantity, TargetQuantity = 5, CreatedAt = today.AddDays(-60), LastTimeDoneAt = today.AddHours(8),
                    Items = [new ItemModel { Title = "Mat" }],
                    TimesDone = [new TimeModel { StartedAt = today.AddHours(8), CompletedAt = today.AddHours(8), Quantity = 3 }]
                }
            ] },
            new CategoryModel { Title = "Work", Tasks =
            [
                new TaskModel { Title = "Finished", CreatedAt = today.AddDays(-3), StartedAt = today.AddDays(-2), CompletedAt = today.AddDays(-1), Items = [new ItemModel { Title = "Report" }] },
                new TaskModel { Title = "Open", CreatedAt = today.AddDays(-3), PlannedAt = today.AddDays(2),
                    Items = [new ItemModel { Title = "Passport", DoneAt = today.AddHours(-1) }, new ItemModel { Title = "Tickets" }] }
            ] },
            new CategoryModel { Title = "Ideas", Notes = [.. colors.Select(x => new NoteModel { Title = x, Content = "Text", Color = x, CreatedAt = today.AddDays(-1) })] }
        ]);

        long stretch = clientState.Habits!.Values.Single(x => x.Title == "Stretch").Id;
        long finished = clientState.Tasks!.Values.Single(x => x.Title == "Finished").Id;
        long open = clientState.Tasks!.Values.Single(x => x.Title == "Open").Id;
        long note = clientState.Notes!.Values.First().Id;

        HashSet<string> rendered = [];

        IRenderedComponent<Main> main = _app.Ctx.Render<Main>(parameters => parameters.Add(p => p.ChildContent, (RenderFragment)(builder => builder.AddMarkupContent(0, "<p>Page</p>"))));
        main.WaitForElement(".oht-sidebar-header");
        Collect(main, rendered);

        // The habit opened in place, with a day of its month calendar selected, and the completion dialog of a row's calendar.
        IRenderedComponent<Habits> habits = _app.Ctx.Render<Habits>(parameters => parameters.Add(p => p.Id, stretch));
        await habits.Find(".oht-calendar-large .oht-cell.oht-today").ClickAsync(new MouseEventArgs());
        await habits.Find(".oht-calendar-small .oht-cell").ClickAsync(new MouseEventArgs());
        habits.WaitForElement(".oht-completion-dialog");
        Collect(habits, rendered);

        IRenderedComponent<Tasks> finishedTask = _app.Ctx.Render<Tasks>(parameters => parameters.Add(p => p.Id, finished));
        Collect(finishedTask, rendered);

        IRenderedComponent<Tasks> openTask = _app.Ctx.Render<Tasks>(parameters => parameters.Add(p => p.Id, open));
        Collect(openTask, rendered);

        IRenderedComponent<Notes> notes = _app.Ctx.Render<Notes>(parameters => parameters.Add(p => p.Id, note));
        Collect(notes, rendered);

        // Selecting an item closes the new one, so the form of a new note is rendered on its own.
        _app.Get<INoteService>().NewNote = new NoteModel { Color = "bg-info-subtle" };

        IRenderedComponent<Notes> newNote = _app.Ctx.Render<Notes>();
        Collect(newNote, rendered);

        // Cells of weeks, months and years, which the calendars of the pages above draw only by day.
        clientState.Settings.ShowSmallCalendarInRepeatPeriod = true;

        foreach (Period period in new[] { Period.Week, Period.Month, Period.Year })
        {
            HabitModel periodic = new() { Title = period.ToString(), RepeatPeriod = period, RepeatCount = 1, RepeatInterval = 1, TimesDoneByDay = [] };

            Collect(_app.Ctx.Render<CalendarComponent>(parameters => parameters
                .Add(p => p.Habit, periodic)
                .Add(p => p.HabitChanged, (HabitModel? _) => { })
                .Add(p => p.ColumnWidth, 350)), rendered);
        }

        Assert.Multiple(() =>
        {
            Assert.That(Documented.Except(rendered), Is.Empty, "Documented but not rendered");
            Assert.That(rendered.Except(Documented), Is.Empty, "Rendered but not documented");
        });
    }
}
