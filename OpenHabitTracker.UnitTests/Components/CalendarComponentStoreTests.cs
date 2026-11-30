using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// Every day picked here is a whole week or month away from today, so the tests hold on any date.
[TestFixture]
[SetCulture("en-US")]
public class CalendarComponentStoreTests
{
    private AppTestContext _app = null!;
    private HabitModel _habit = null!;
    private int _changes;

    // Never by default, which records without asking, as every day cell did before the setting existed.
    private async Task StartWith(DisplayMetric displayMetric = DisplayMetric.Repetitions, DayOfWeek firstDayOfWeek = DayOfWeek.Monday, int maxSmallCalendarDays = 0,
        CompletionTimePrompt completionTimePrompt = CompletionTimePrompt.Never, TimeOnly? plannedTime = null, TimeOnly? duration = null)
    {
        _app = new AppTestContext();

        ClientState clientState = await _app.Start(settings =>
        {
            settings.FirstDayOfWeek = firstDayOfWeek;
            settings.MaxSmallCalendarDays = maxSmallCalendarDays;
            settings.CompletionTimePrompt = completionTimePrompt;
        });

        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [new HabitModel { Title = "Run", DisplayMetric = displayMetric, TargetQuantity = 5, RepeatCount = 1, RepeatInterval = 1, RepeatPeriod = Period.Day, PlannedTime = plannedTime, Duration = duration }] }]);

        await _app.Get<IHabitService>().Initialize();

        _habit = clientState.Habits!.Values.Single();
        _habit.TimesDone = null;
        _habit.TimesDoneByDay = null;
        _changes = 0;
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private IRenderedComponent<CalendarComponent> RenderMonth(bool displayTimeList = false) =>
        _app.Ctx.Render<CalendarComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.HabitChanged, (HabitModel? _) => _changes++)
            .Add(p => p.DisplayMonth, true)
            .Add(p => p.DisplayTimeList, displayTimeList));

    private IRenderedComponent<CalendarComponent> RenderStrip(int columnWidth = 350, bool displayBasedOnWidth = false) =>
        _app.Ctx.Render<CalendarComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.HabitChanged, (HabitModel? _) => _changes++)
            .Add(p => p.ColumnWidth, columnWidth)
            .Add(p => p.DisplayBasedOnWidth, displayBasedOnWidth));

    private static IReadOnlyList<IElement> Cells(IRenderedComponent<CalendarComponent> cut) => cut.FindAll("button[role='gridcell']");

    private static string Day(DateTime day) => day.ToString("dddd, MMMM d");

    private static string DayOf(IElement cell) => cell.GetAttribute("aria-label")!.Split(" — ")[0];

    private static IElement CellOf(IRenderedComponent<CalendarComponent> cut, DateTime day) => Cells(cut).Single(x => DayOf(x) == Day(day));

    private static string ActiveDay(IRenderedComponent<CalendarComponent> cut) => DayOf(Cells(cut).Single(x => x.GetAttribute("tabindex") == "0"));

    private static DateTime WeekStart(DateTime day, DayOfWeek firstDayOfWeek) => day.AddDays(-(((int)day.DayOfWeek - (int)firstDayOfWeek + 7) % 7));

    private static DateTime FirstOfMonth(int monthsFromNow) => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(monthsFromNow);

    private async Task<IReadOnlyList<TimeEntity>> StoredTimes() => await _app.Store.GetTimes(_habit.Id);

    private static Task Click(IRenderedComponent<CalendarComponent> cut, string ariaLabel) =>
        cut.Find($"button[aria-label='{ariaLabel}']").ClickAsync(new MouseEventArgs());

    private static Task Press(IRenderedComponent<CalendarComponent> cut, string key) =>
        cut.Find("div[role='grid']").KeyDownAsync(new KeyboardEventArgs { Key = key });

    [TestCase(DayOfWeek.Monday, new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" })]
    [TestCase(DayOfWeek.Sunday, new[] { "Su", "Mo", "Tu", "We", "Th", "Fr", "Sa" })]
    public async Task Month_StartsTheWeekOnTheFirstDayOfWeekAndNamesTheMonth(DayOfWeek firstDayOfWeek, string[] headers)
    {
        await StartWith(firstDayOfWeek: firstDayOfWeek);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[role='columnheader']").Select(x => x.TextContent), Is.EqualTo(headers));
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(DateTime.Today.ToString("MMMM")));
            Assert.That(DayOf(Cells(cut)[0]), Is.EqualTo(Day(WeekStart(FirstOfMonth(0), firstDayOfWeek))));
            Assert.That(DayOf(Cells(cut)[41]), Is.EqualTo(Day(WeekStart(FirstOfMonth(0), firstDayOfWeek).AddDays(41))));
        });
    }

    [Test]
    public async Task Month_NextAndPreviousMonth_ShowThatMonth()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Next month");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(FirstOfMonth(1).ToString("MMMM")));
            Assert.That(DayOf(Cells(cut)[0]), Is.EqualTo(Day(WeekStart(FirstOfMonth(1), DayOfWeek.Monday))));
        });

        await Click(cut, "Previous month");
        await Click(cut, "Previous month");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(FirstOfMonth(-1).ToString("MMMM")));
            Assert.That(DayOf(Cells(cut)[0]), Is.EqualTo(Day(WeekStart(FirstOfMonth(-1), DayOfWeek.Monday))));
        });
    }

    [Test]
    public async Task Month_NextAndPreviousWeek_ShiftByExactlySevenDays()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();
        DateTime start = WeekStart(FirstOfMonth(0), DayOfWeek.Monday);

        await Click(cut, "Next week");

        Assert.That(DayOf(Cells(cut)[0]), Is.EqualTo(Day(start.AddDays(7))));

        await Click(cut, "Previous week");
        await Click(cut, "Previous week");

        Assert.That(DayOf(Cells(cut)[0]), Is.EqualTo(Day(start.AddDays(-7))));
    }

    // --- scheduled days ---

    private static List<(DateTime Day, bool Bold, string Label)> Marks(IRenderedComponent<CalendarComponent> cut, DateTime firstCell) =>
        Cells(cut).Select((x, i) => (firstCell.AddDays(i), x.ClassList.Contains("fw-bold"), x.GetAttribute("aria-label")!)).ToList();

    [Test]
    public async Task Month_ScheduledDays_AreBoldAndSaySoBeforeTheStartAndInTheFutureToo()
    {
        await StartWith();
        _habit.RepeatPeriod = Period.Week;
        _habit.RepeatWeekdays = Weekdays.Monday;
        _habit.StartAt = DateTime.Today.AddDays(60);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        List<(DateTime Day, bool Bold, string Label)> marks = Marks(cut, WeekStart(FirstOfMonth(0), DayOfWeek.Monday));

        Assert.Multiple(() =>
        {
            Assert.That(marks.Where(x => x.Bold).Select(x => x.Day.DayOfWeek), Is.EqualTo(Enumerable.Repeat(DayOfWeek.Monday, 6)));
            Assert.That(marks.Where(x => !x.Bold).Select(x => x.Label), Has.None.EndsWith(", scheduled"));
            Assert.That(marks.Where(x => x.Bold).Select(x => x.Label), Is.EqualTo(marks.Where(x => x.Bold).Select(x => $"{Day(x.Day)} — 0 times done, scheduled")));
        });
    }

    [Test]
    public async Task Month_EverySecondWeek_IsBoldInTheCountedWeeksOnly()
    {
        await StartWith();
        DateTime anchor = WeekStart(FirstOfMonth(0), DayOfWeek.Monday);
        _habit.RepeatPeriod = Period.Week;
        _habit.RepeatInterval = 2;
        _habit.RepeatWeekdays = Weekdays.Monday | Weekdays.Thursday;
        _habit.StartAt = anchor;

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        List<(DateTime Day, bool Bold, string Label)> marks = Marks(cut, anchor);

        Assert.That(marks.Where(x => x.Bold).Select(x => x.Day), Is.EqualTo(new[] { 0, 3, 14, 17, 28, 31 }.Select(x => anchor.AddDays(x))));
    }

    [Test]
    public async Task Strip_ScheduledDay_IsBoldAndADoneOneSaysBoth()
    {
        await StartWith();
        _habit.RepeatPeriod = Period.Week;
        _habit.RepeatWeekdays = Weekdays.Monday;

        DateTime lastMonday = WeekStart(DateTime.Today, DayOfWeek.Monday);
        await _app.Get<IHabitService>().AddTimeDone(_habit, lastMonday.AddMinutes(1));
        _habit.TimesDoneByDay = null;

        IRenderedComponent<CalendarComponent> cut = RenderStrip(350);

        List<(DateTime Day, bool Bold, string Label)> marks = Marks(cut, DateTime.Today.AddDays(-6));

        Assert.Multiple(() =>
        {
            Assert.That(marks.Count(x => x.Bold), Is.EqualTo(1));
            Assert.That(marks.Single(x => x.Bold).Day, Is.EqualTo(lastMonday));
            Assert.That(CellOf(cut, lastMonday).GetAttribute("aria-label"), Is.EqualTo($"{Day(lastMonday)} — 1 times done, scheduled"));
        });
    }

    [Test]
    public async Task Month_ScheduledDayOfAQuantityHabit_SaysSo()
    {
        await StartWith(DisplayMetric.Quantity);
        _habit.RepeatPeriod = Period.Week;
        _habit.RepeatWeekdays = Weekdays.Monday;

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        DateTime monday = WeekStart(FirstOfMonth(0), DayOfWeek.Monday).AddDays(7);

        Assert.That(CellOf(cut, monday).GetAttribute("aria-label"), Is.EqualTo($"{Day(monday)} — 0 Quantity, scheduled"));
    }

    [Test]
    public async Task Month_WithoutScheduledDays_NothingIsBold()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        Assert.That(Cells(cut).Where(x => x.ClassList.Contains("fw-bold")), Is.Empty);
    }

    [Test]
    public async Task Month_MarksTodayWeekendsAndTheDaysOfOtherMonths()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        DateTime fifteenth = FirstOfMonth(0).AddDays(14);
        string fifteenthColor = fifteenth.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "text-warning-emphasis" : "text-secondary-emphasis";

        // the last cell always falls in the next month, and the week ends on a Sunday
        Assert.Multiple(() =>
        {
            Assert.That(CellOf(cut, DateTime.Today).ClassList, Does.Contain("border-primary-subtle"));
            Assert.That(CellOf(cut, fifteenth).ClassList, Does.Contain(fifteenthColor));
            Assert.That(Cells(cut)[41].ClassList, Does.Contain("text-warning"));
            Assert.That(Cells(cut)[40].ClassList, Does.Contain("text-warning"));
            Assert.That(Cells(cut)[39].ClassList, Does.Contain("text-secondary"));
        });
    }

    [Test]
    public async Task Month_ClickADay_SelectsItAndShowsItsCountAndASecondClickClosesIt()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Previous month");
        await Cells(cut)[10].ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut)[10].ClassList, Does.Contain("border-success-subtle"));
            Assert.That(cut.Find("div.mt-1 span").TextContent, Is.EqualTo("0"));
            Assert.That(_changes, Is.Zero);
        });

        await Cells(cut)[10].ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("div.mt-1"), Is.Empty);
            Assert.That(Cells(cut)[10].ClassList, Does.Not.Contain("border-success-subtle"));
        });
    }

    [Test]
    public async Task Month_IncreaseAndDecreaseOnAPastDay_StoreAtNoonAndRemoveTheLast()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Previous month");
        DateTime day = WeekStart(FirstOfMonth(-1), DayOfWeek.Monday).AddDays(10);
        await CellOf(cut, day).ClickAsync(new MouseEventArgs());

        await Click(cut, "Increase");
        await Click(cut, "Increase");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await StoredTimes()).Select(x => x.CompletedAt), Is.EqualTo(new DateTime?[] { day.AddHours(12), day.AddHours(12) }));
            Assert.That(cut.Find("div.mt-1 span").TextContent, Is.EqualTo("2"));
            Assert.That(CellOf(cut, day).GetAttribute("aria-label"), Is.EqualTo($"{Day(day)} — 2 times done"));
            Assert.That(CellOf(cut, day).QuerySelector("small")!.TextContent, Is.EqualTo("2x"));
            Assert.That(_changes, Is.EqualTo(2));
        });

        await Click(cut, "Decrease");
        await Click(cut, "Decrease");
        await Click(cut, "Decrease");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await StoredTimes(), Is.Empty);
            Assert.That(cut.Find("div.mt-1 span").TextContent, Is.EqualTo("0"));
            Assert.That(_changes, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task Month_IncreaseOnAFutureDay_StoresNothing()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Next month");
        await Cells(cut)[20].ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await StoredTimes(), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    [Test]
    public async Task Month_IncreaseToday_StoresTheCurrentTime()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await CellOf(cut, DateTime.Today).ClickAsync(new MouseEventArgs());

        DateTime before = DateTime.Now;
        await Click(cut, "Increase");
        DateTime after = DateTime.Now;

        Assert.That((await StoredTimes()).Single().CompletedAt, Is.InRange(before, after));
    }

    [Test]
    public async Task Month_TimesAlreadyStored_AreReadForTheHabit()
    {
        await StartWith();
        DateTime day = DateTime.Today.AddDays(-40);
        await _app.Get<IHabitService>().LoadTimesDone(_habit);
        await _app.Get<IHabitService>().AddTimeDone(_habit, day.AddHours(8));
        await _app.Get<IHabitService>().AddTimeDone(_habit, day.AddHours(9));
        _habit.TimesDone = null;
        _habit.TimesDoneByDay = null;

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Previous month");
        if (Cells(cut).All(x => DayOf(x) != Day(day)))
            await Click(cut, "Previous month");

        Assert.That(CellOf(cut, day).GetAttribute("aria-label"), Is.EqualTo($"{Day(day)} — 2 times done"));
    }

    [Test]
    public async Task TimeList_DeleteChangeAndRejectStartAfterEnd()
    {
        await StartWith(DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderMonth(displayTimeList: true);

        await Click(cut, "Previous month");
        DateTime day = WeekStart(FirstOfMonth(-1), DayOfWeek.Monday).AddDays(10);
        await CellOf(cut, day).ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");
        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        cut.Find("input[aria-label='Quantity']").Change("7.5");
        cut.Find("input[aria-label='From']").Change("13:00");

        TimeEntity stored = (await StoredTimes()).Single();

        Assert.Multiple(() =>
        {
            Assert.That(stored.Quantity, Is.EqualTo(7.5));
            Assert.That(stored.StartedAt, Is.EqualTo(day.AddHours(12)));
        });

        cut.Find("input[aria-label='From']").Change("11:00");

        Assert.That((await StoredTimes()).Single().StartedAt, Is.EqualTo(day.AddHours(11)));

        await Click(cut, "Delete");

        // the habit page renders the calendar again on HabitChanged
        cut.Render();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await StoredTimes(), Is.Empty);
            Assert.That(cut.FindAll("input[aria-label='From']"), Is.Empty);
        });
    }

    [Test]
    public async Task Strip_EndsTodayAndFitsTheWidth()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> narrow = RenderStrip(columnWidth: 360);
        IRenderedComponent<CalendarComponent> wide = RenderStrip(columnWidth: 860, displayBasedOnWidth: true);

        Assert.Multiple(() =>
        {
            Assert.That(Cells(narrow).Select(DayOf), Is.EqualTo(Enumerable.Range(-6, 7).Select(x => Day(DateTime.Today.AddDays(x)))));
            Assert.That(Cells(wide), Has.Count.EqualTo(10));
            Assert.That(DayOf(Cells(wide)[9]), Is.EqualTo(Day(DateTime.Today)));
            Assert.That(narrow.FindAll("[role='columnheader']"), Is.Empty);
            Assert.That(narrow.FindAll("button[aria-label='Next month']"), Is.Empty);
        });
    }

    [Test]
    public async Task Strip_ClickAPastDay_StoresAtNoonWithoutSelectingIt()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await StoredTimes()).Select(x => (x.StartedAt, x.CompletedAt)), Is.EqualTo(new[] { (DateTime.Today.AddDays(-6).AddHours(12), (DateTime?)DateTime.Today.AddDays(-6).AddHours(12)) }));
            Assert.That(cut.FindAll("div.mt-1"), Is.Empty);
            Assert.That(_changes, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Strip_QuantityHabit_AsksForTheQuantityStartingAtTheTarget()
    {
        await StartWith(DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        Assert.That(cut.Find("#completion-modal-quantity").GetAttribute("value"), Is.EqualTo("5"));

        cut.Find("#completion-modal-quantity").Change("3");
        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await StoredTimes()).Select(x => (x.CompletedAt, x.Quantity)), Is.EqualTo(new[] { ((DateTime?)DateTime.Today.AddDays(-6).AddHours(12), 3.0) }));
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(_changes, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Strip_QuantityCancelled_StoresNothing()
    {
        await StartWith(DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());
        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await StoredTimes(), Is.Empty);
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    [Test]
    public async Task Month_QuantityOnAFutureDay_DoesNotAsk()
    {
        await StartWith(DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Next month");
        await Cells(cut)[20].ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");

        Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
    }

    // Page Down and Page Up keep the day of the month, and a day the month does not have becomes its last day.
    [Test]
    public async Task Keys_PageDownAndPageUp_TurnTheMonthAndKeepTheDayOfTheMonth()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        DateTime fifteenth = FirstOfMonth(0).AddDays(14);
        await CellOf(cut, fifteenth).ClickAsync(new MouseEventArgs());
        await Press(cut, "PageDown");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(FirstOfMonth(1).ToString("MMMM")));
            Assert.That(ActiveDay(cut), Is.EqualTo(Day(FirstOfMonth(1).AddDays(14))));
        });

        await Press(cut, "PageUp");
        await Press(cut, "PageUp");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(FirstOfMonth(-1).ToString("MMMM")));
            Assert.That(ActiveDay(cut), Is.EqualTo(Day(FirstOfMonth(-1).AddDays(14))));
        });
    }

    [Test]
    public async Task Keys_PageDownFromTheLastDayOfAMonth_LandsOnTheLastDayOfAShorterMonth()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        DateTime focused = FirstOfMonth(1).AddDays(-1);
        await CellOf(cut, focused).ClickAsync(new MouseEventArgs());

        // a year of pages meets 28, 29, 30 and 31 day months
        for (int month = 1; month <= 12; month++)
        {
            await Press(cut, "PageDown");

            DateTime shown = FirstOfMonth(month);
            focused = shown.AddDays(Math.Min(focused.Day, DateTime.DaysInMonth(shown.Year, shown.Month)) - 1);

            Assert.That(ActiveDay(cut), Is.EqualTo(Day(focused)), shown.ToString("MMMM yyyy"));
        }
    }

    // The keys move by date, so at the edge of the view they open the month that holds the next day.
    [Test]
    public async Task Keys_LeftOrUpFromTheFirstCell_OpenThePreviousMonthOnTheDayBefore()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();
        DateTime first = WeekStart(FirstOfMonth(0), DayOfWeek.Monday);

        await Press(cut, "ArrowLeft");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(FirstOfMonth(-1).ToString("MMMM")));
            Assert.That(ActiveDay(cut), Is.EqualTo(Day(first.AddDays(-1))));
        });

        await Press(cut, "ArrowUp");

        Assert.That(ActiveDay(cut), Is.EqualTo(Day(first.AddDays(-8))));
    }

    [Test]
    public async Task Keys_RightOrDownFromTheLastCell_OpenTheNextMonthOnTheDayAfter()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();
        DateTime last = WeekStart(FirstOfMonth(0), DayOfWeek.Monday).AddDays(41);

        await Press(cut, "End");

        for (int row = 0; row < 5; row++)
            await Press(cut, "ArrowDown");

        Assert.That(ActiveDay(cut), Is.EqualTo(Day(last)));

        await Press(cut, "ArrowRight");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("span.input-group-text").TextContent, Is.EqualTo(FirstOfMonth(1).ToString("MMMM")));
            Assert.That(ActiveDay(cut), Is.EqualTo(Day(last.AddDays(1))));
        });

        await Press(cut, "ArrowDown");

        Assert.That(ActiveDay(cut), Is.EqualTo(Day(last.AddDays(8))));
    }

    [Test]
    public async Task Keys_OtherKey_IsIgnored()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Press(cut, "a");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(ActiveDay(cut), Is.EqualTo(DayOf(Cells(cut)[0])));
            await _app.JsInterop.DidNotReceive().FocusElement(Arg.Any<ElementReference>());
        });
    }

    private async Task<string?> PressAndReadTheFocusedReference(IRenderedComponent<CalendarComponent> cut, string key)
    {
        ElementReference focused = default;
        _app.JsInterop.FocusElement(Arg.Do<ElementReference>(x => focused = x)).Returns(ValueTask.CompletedTask);

        await Press(cut, key);

        return focused.Id;
    }

    // Walks the first row to its end and back: every cell has a reference of its own, and the same one on the way back.
    private async Task CheckTheReferencesOfTheFirstRow(IRenderedComponent<CalendarComponent> cut, int length)
    {
        List<string?> forward = [await PressAndReadTheFocusedReference(cut, "Home")];

        for (int i = 1; i < length; i++)
            forward.Add(await PressAndReadTheFocusedReference(cut, "ArrowRight"));

        List<string?> back = [await PressAndReadTheFocusedReference(cut, "End")];

        for (int i = 1; i < length; i++)
            back.Add(await PressAndReadTheFocusedReference(cut, "ArrowLeft"));

        Assert.Multiple(() =>
        {
            Assert.That(forward, Has.None.Null.And.None.Empty);
            Assert.That(forward, Is.Unique);
            Assert.That(Enumerable.Reverse(back), Is.EqualTo(forward));
        });
    }

    // A reference is set only when its element is created, so a cell kept on screen must not lose it when the strip changes its length.
    [TestCase(350, 500)]
    [TestCase(500, 350)]
    [TestCase(350, 900)]
    [TestCase(50, 350)]
    public async Task Keys_AfterTheColumnWidthChanged_FocusTheCells(int before, int after)
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderStrip(columnWidth: before);

        await CheckTheReferencesOfTheFirstRow(cut, before / 50);

        cut.Render(parameters => parameters.Add(p => p.ColumnWidth, after));

        Assert.That(Cells(cut), Has.Count.EqualTo(after / 50));

        await CheckTheReferencesOfTheFirstRow(cut, after / 50);

        cut.Render(parameters => parameters.Add(p => p.ColumnWidth, before));

        await CheckTheReferencesOfTheFirstRow(cut, before / 50);
    }

    [TestCase(0, 5, 5)]
    [TestCase(5, 0, 7)]
    [TestCase(3, 6, 6)]
    public async Task Keys_AfterTheSmallCalendarLengthChanged_FocusTheCells(int before, int after, int length)
    {
        await StartWith(maxSmallCalendarDays: before);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        _app.ClientState.Settings.MaxSmallCalendarDays = after;
        cut.Render();

        Assert.That(Cells(cut), Has.Count.EqualTo(length));

        await CheckTheReferencesOfTheFirstRow(cut, length);
    }

    [Test]
    public async Task Keys_InTheMonthAfterItIsTurned_FocusTheCells()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await CheckTheReferencesOfTheFirstRow(cut, 7);
        await Click(cut, "Next month");
        await CheckTheReferencesOfTheFirstRow(cut, 7);
    }

    [Test]
    public async Task Render_StripOfAnotherLength_PreventsScrollKeysOnTheSameGridOnce()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderStrip(columnWidth: 350);

        string GridReference() => cut.Find("div[role='grid']").GetAttribute("blazor:elementReference")!;

        cut.Render(parameters => parameters.Add(p => p.ColumnWidth, 500));

        Assert.That(Cells(cut), Has.Count.EqualTo(10));

        // a new grid element would carry the reference of its creation and have no key handler
        await Assert.MultipleAsync(async () =>
        {
            Assert.That(GridReference(), Is.Empty);
            await _app.JsInterop.Received(1).PreventScrollKeys(Arg.Any<ElementReference>());
        });
    }

    [Test]
    public async Task Render_PreventsScrollKeysOnTheGridOnce()
    {
        await StartWith();

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Next month");
        await Press(cut, "ArrowRight");

        await _app.JsInterop.Received(1).PreventScrollKeys(Arg.Any<ElementReference>());
    }

    // A strip pages by its own width, so no day is skipped or shown twice.
    [Test]
    public async Task Keys_LeftFromTheFirstDayOfAFiveDayStrip_FocusesTheDayBefore()
    {
        await StartWith(maxSmallCalendarDays: 5);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        Assert.That(ActiveDay(cut), Is.EqualTo(Day(DateTime.Today.AddDays(-4))));

        await Press(cut, "ArrowLeft");

        Assert.Multiple(() =>
        {
            Assert.That(ActiveDay(cut), Is.EqualTo(Day(DateTime.Today.AddDays(-5))));
            Assert.That(Cells(cut).Select(DayOf), Is.EqualTo(Enumerable.Range(-9, 5).Select(x => Day(DateTime.Today.AddDays(x)))));
        });

        await Press(cut, "ArrowRight");

        Assert.That(ActiveDay(cut), Is.EqualTo(Day(DateTime.Today.AddDays(-4))));
    }

    [TestCase(5)]
    [TestCase(10)]
    public async Task Keys_PageUpAndPageDownInAStrip_MoveByTheStripsWidth(int days)
    {
        await StartWith(maxSmallCalendarDays: days);

        IRenderedComponent<CalendarComponent> cut = RenderStrip(columnWidth: 900, displayBasedOnWidth: true);
        DateTime first = DateTime.Today.AddDays(1 - days);

        await Press(cut, "PageUp");

        Assert.That(Cells(cut).Select(DayOf), Is.EqualTo(Enumerable.Range(0, days).Select(x => Day(first.AddDays(x - days)))));

        await Press(cut, "PageDown");

        Assert.That(Cells(cut).Select(DayOf), Is.EqualTo(Enumerable.Range(0, days).Select(x => Day(first.AddDays(x)))));
    }

    // The completion time setting, through the strip and through the + of the month.

    private static bool IsAsking(IRenderedComponent<CalendarComponent> cut) => cut.FindAll("#completion-modal-time").Count == 1;

    private static Task Ok(IRenderedComponent<CalendarComponent> cut) => cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

    private async Task<List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)>> Stored() =>
        (await StoredTimes()).Select(x => (x.StartedAt, x.CompletedAt, x.Quantity)).ToList();

    // A day of the previous month, selected under the month grid.
    private static async Task<DateTime> SelectAPastDay(IRenderedComponent<CalendarComponent> cut)
    {
        await Click(cut, "Previous month");

        DateTime day = WeekStart(FirstOfMonth(-1), DayOfWeek.Monday).AddDays(10);
        await CellOf(cut, day).ClickAsync(new MouseEventArgs());

        return day;
    }

    [TestCase(CompletionTimePrompt.Never, false)]
    [TestCase(CompletionTimePrompt.PastDays, true)]
    [TestCase(CompletionTimePrompt.Always, true)]
    public async Task Strip_ClickAPastDay_AsksWhereTheSettingSaysAndStoresTheChosenTime(CompletionTimePrompt prompt, bool asks)
    {
        await StartWith(completionTimePrompt: prompt);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();
        DateTime day = DateTime.Today.AddDays(-6);

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        Assert.That(IsAsking(cut), Is.EqualTo(asks));

        DateTime expected = day.AddHours(12);

        if (asks)
        {
            Assert.That(_changes, Is.Zero);

            cut.Find("#completion-modal-time").Change("09:15");
            await Ok(cut);

            expected = day.AddHours(9).AddMinutes(15);
        }

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
            Assert.That(_changes, Is.EqualTo(1));
            Assert.That(Cells(cut)[0].GetAttribute("aria-label"), Is.EqualTo($"{Day(day)} — 1 times done"));
        });
    }

    [TestCase(CompletionTimePrompt.Never, false)]
    [TestCase(CompletionTimePrompt.PastDays, false)]
    [TestCase(CompletionTimePrompt.Always, true)]
    public async Task Strip_ClickToday_AsksOnlyWhenAlwaysAndStoresNow(CompletionTimePrompt prompt, bool asks)
    {
        await StartWith(completionTimePrompt: prompt);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        DateTime before = DateTime.Now;
        await Cells(cut)[6].ClickAsync(new MouseEventArgs());

        Assert.That(IsAsking(cut), Is.EqualTo(asks));

        if (asks)
            await Ok(cut);

        DateTime after = DateTime.Now;

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That(stored[0].CompletedAt, Is.InRange(before, after));
            Assert.That(_changes, Is.EqualTo(1));
        });
    }

    [TestCase(CompletionTimePrompt.Never, false)]
    [TestCase(CompletionTimePrompt.PastDays, true)]
    [TestCase(CompletionTimePrompt.Always, true)]
    public async Task Month_IncreaseOnAPastDay_AsksWhereTheSettingSaysAndShowsTheNewRow(CompletionTimePrompt prompt, bool asks)
    {
        await StartWith(completionTimePrompt: prompt);

        IRenderedComponent<CalendarComponent> cut = RenderMonth(displayTimeList: true);
        DateTime day = await SelectAPastDay(cut);

        await Click(cut, "Increase");

        Assert.That(IsAsking(cut), Is.EqualTo(asks));

        DateTime expected = day.AddHours(12);

        if (asks)
        {
            cut.Find("#completion-modal-time").Change("07:05");
            await Ok(cut);

            expected = day.AddHours(7).AddMinutes(5);
        }

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
            Assert.That(cut.Find("div.mt-1 span").TextContent, Is.EqualTo("1"));
            Assert.That(cut.FindAll("input[aria-label='From']").Select(x => x.GetAttribute("value")), Is.EqualTo(new[] { expected.ToString("HH:mm:ss") }));
            Assert.That(CellOf(cut, day).GetAttribute("aria-label"), Is.EqualTo($"{Day(day)} — 1 times done"));
            Assert.That(_changes, Is.EqualTo(1));
        });
    }

    [TestCase(CompletionTimePrompt.Never, false)]
    [TestCase(CompletionTimePrompt.PastDays, false)]
    [TestCase(CompletionTimePrompt.Always, true)]
    public async Task Month_IncreaseToday_AsksOnlyWhenAlwaysAndStoresNow(CompletionTimePrompt prompt, bool asks)
    {
        await StartWith(completionTimePrompt: prompt);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await CellOf(cut, DateTime.Today).ClickAsync(new MouseEventArgs());

        DateTime before = DateTime.Now;
        await Click(cut, "Increase");

        Assert.That(IsAsking(cut), Is.EqualTo(asks));

        if (asks)
            await Ok(cut);

        DateTime after = DateTime.Now;

        Assert.That((await Stored()).Single().CompletedAt, Is.InRange(before, after));
    }

    [TestCase(CompletionTimePrompt.Never)]
    [TestCase(CompletionTimePrompt.PastDays)]
    [TestCase(CompletionTimePrompt.Always)]
    public async Task Month_IncreaseOnAFutureDay_NeitherAsksNorStores(CompletionTimePrompt prompt)
    {
        await StartWith(DisplayMetric.Quantity, completionTimePrompt: prompt);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();

        await Click(cut, "Next month");
        await Cells(cut)[20].ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(await Stored(), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    [Test]
    public async Task Strip_QuantityHabitOnPastDays_AsksForBothOnAPastDayAndForTheQuantityAloneToday()
    {
        await StartWith(DisplayMetric.Quantity, completionTimePrompt: CompletionTimePrompt.PastDays);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#completion-modal-time"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("#completion-modal-quantity"), Has.Count.EqualTo(1));
        });

        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());
        await Cells(cut)[6].ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#completion-modal-time"), Is.Empty);
            Assert.That(cut.FindAll("#completion-modal-quantity"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Strip_NeverWithAPlannedTime_StoresAPastDayAtThePlannedTimeAndTodayAtNow()
    {
        await StartWith(plannedTime: new TimeOnly(18, 0));

        IRenderedComponent<CalendarComponent> cut = RenderStrip();
        DateTime day = DateTime.Today.AddDays(-6);

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        DateTime before = DateTime.Now;
        await Cells(cut)[6].ClickAsync(new MouseEventArgs());
        DateTime after = DateTime.Now;

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(stored[0], Is.EqualTo((day.AddHours(18), (DateTime?)day.AddHours(18), 5.0)));
            Assert.That(stored[1].CompletedAt, Is.InRange(before, after));
            Assert.That(stored, Has.Count.EqualTo(2));
        });
    }

    // The start is the duration before the completion, and never before the start of its day.
    [Test]
    public async Task Strip_NeverWithAPlannedTimeShorterThanTheDuration_StartsAtMidnight()
    {
        await StartWith(DisplayMetric.Time, plannedTime: new TimeOnly(0, 10), duration: new TimeOnly(0, 30));

        IRenderedComponent<CalendarComponent> cut = RenderStrip();
        DateTime day = DateTime.Today.AddDays(-6);

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (day, (DateTime?)day.AddMinutes(10), 5.0) }));
    }

    [Test]
    public async Task Month_ChosenTimes_MoveTheLastTimeDoneOnlyForward()
    {
        await StartWith(completionTimePrompt: CompletionTimePrompt.Always);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();
        DateTime day = await SelectAPastDay(cut);

        async Task<DateTime?> AddAt(string time)
        {
            await Click(cut, "Increase");
            cut.Find("#completion-modal-time").Change(time);
            await Ok(cut);

            return (await _app.Store.GetHabit(_habit.Id))!.LastTimeDoneAt;
        }

        DateTime? first = await AddAt("10:00");
        DateTime? earlier = await AddAt("08:00");
        DateTime? later = await AddAt("11:00");

        Assert.That(new[] { first, earlier, later }, Is.EqualTo(new DateTime?[] { day.AddHours(10), day.AddHours(10), day.AddHours(11) }));
    }

    // The rows of a list can give this calendar another habit while the dialog is open.
    [Test]
    public async Task Strip_HabitChangedWhileTheDialogIsOpen_StoresOnTheHabitItWasOpenedFor()
    {
        await StartWith(completionTimePrompt: CompletionTimePrompt.Always);

        await _app.ClientState.AddUserData([new CategoryModel { Title = "Home", Habits = [new HabitModel { Title = "Read", RepeatCount = 1, RepeatInterval = 1, RepeatPeriod = Period.Day }] }]);
        HabitModel other = _app.ClientState.Habits!.Values.Single(x => x.Title == "Read");

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        cut.Render(parameters => parameters.Add(p => p.Habit, other));

        await Ok(cut);

        DateTime expected = DateTime.Today.AddDays(-6).AddHours(12);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
            Assert.That(await _app.Store.GetTimes(other.Id), Is.Empty);
        });
    }

    [Test]
    public async Task Month_CancelledDialog_LeavesTheCellAndTheCountAsTheyWere()
    {
        await StartWith(completionTimePrompt: CompletionTimePrompt.Always);

        IRenderedComponent<CalendarComponent> cut = RenderMonth();
        DateTime day = await SelectAPastDay(cut);

        await Click(cut, "Increase");
        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.Empty);
            Assert.That(cut.Find("div.mt-1 span").TextContent, Is.EqualTo("0"));
            Assert.That(CellOf(cut, day).GetAttribute("aria-label"), Is.EqualTo($"{Day(day)} — 0 times done"));
            Assert.That(_changes, Is.Zero);
        });
    }

    // The list keeps the order the completions were added in, and - takes back the last one added.
    [Test]
    public async Task Month_ATimeChosenOutOfOrder_IsListedLastAndDecreaseRemovesIt()
    {
        await StartWith(completionTimePrompt: CompletionTimePrompt.Always);

        IRenderedComponent<CalendarComponent> cut = RenderMonth(displayTimeList: true);
        DateTime day = await SelectAPastDay(cut);

        foreach (string time in new[] { "22:00", "09:15" })
        {
            await Click(cut, "Increase");
            cut.Find("#completion-modal-time").Change(time);
            await Ok(cut);
        }

        Assert.That(cut.FindAll("input[aria-label='From']").Select(x => x.GetAttribute("value")), Is.EqualTo(new[] { "22:00:00", "09:15:00" }));

        await Click(cut, "Decrease");

        Assert.That(await Stored(), Is.EqualTo(new[] { (day.AddHours(22), (DateTime?)day.AddHours(22), 5.0) }));
    }
}
