using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;
using NUnit.Framework.Constraints;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// The calendar drawn in weeks, months and years. The cells follow today, so every expectation is worked out
// from the day before the action and from the day after it, and either is accepted.
[TestFixture]
[SetCulture("en-US")]
public class CalendarComponentPeriodTests
{
    private AppTestContext _app = null!;
    private HabitModel _habit = null!;
    private int _changes;

    private async Task StartWith(Period repeatPeriod, bool smallInPeriods = true, bool largeInPeriods = false, DisplayMetric displayMetric = DisplayMetric.Repetitions,
        int repeatCount = 1, int repeatInterval = 1, DayOfWeek firstDayOfWeek = DayOfWeek.Monday, int maxSmallCalendarDays = 0,
        CompletionTimePrompt completionTimePrompt = CompletionTimePrompt.Never, TimeOnly? plannedTime = null, TimeOnly? duration = null)
    {
        _app = new AppTestContext();

        ClientState clientState = await _app.Start(settings =>
        {
            settings.ShowSmallCalendarInRepeatPeriod = smallInPeriods;
            settings.ShowLargeCalendarInRepeatPeriod = largeInPeriods;
            settings.FirstDayOfWeek = firstDayOfWeek;
            settings.MaxSmallCalendarDays = maxSmallCalendarDays;
            settings.CompletionTimePrompt = completionTimePrompt;
        });

        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [new HabitModel
        {
            Title = "Run", DisplayMetric = displayMetric, TargetQuantity = 5, RepeatCount = repeatCount, RepeatInterval = repeatInterval, RepeatPeriod = repeatPeriod,
            PlannedTime = plannedTime, Duration = duration
        }] }]);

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

    private IRenderedComponent<CalendarComponent> RenderStrip(int columnWidth = 350, bool displayBasedOnWidth = false) =>
        _app.Ctx.Render<CalendarComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.HabitChanged, (HabitModel? _) => _changes++)
            .Add(p => p.ColumnWidth, columnWidth)
            .Add(p => p.DisplayBasedOnWidth, displayBasedOnWidth));

    private static IReadOnlyList<IElement> Cells(IRenderedComponent<CalendarComponent> cut) => cut.FindAll("button[role='gridcell']");

    // The part of the label before what was done: the period, or the day.
    private static string NameOf(IElement cell) => cell.GetAttribute("aria-label")!.Split(" — ")[0];

    private static List<string> Names(IRenderedComponent<CalendarComponent> cut) => Cells(cut).Select(NameOf).ToList();

    // The text the cell shows on its main line.
    private static List<string> Labels(IRenderedComponent<CalendarComponent> cut) => Cells(cut).Select(x => x.ChildNodes[0].TextContent.Trim()).ToList();

    private static int ActiveIndex(IRenderedComponent<CalendarComponent> cut) => Cells(cut).ToList().FindIndex(x => x.GetAttribute("tabindex") == "0");

    private static Task Press(IRenderedComponent<CalendarComponent> cut, string key) =>
        cut.Find("div[role='grid']").KeyDownAsync(new KeyboardEventArgs { Key = key });

    private async Task<List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)>> Stored() =>
        [.. (await _app.Store.GetTimes(_habit.Id)).Select(x => (x.StartedAt, x.CompletedAt, x.Quantity))];

    private static DateTime WeekStart(DateTime day, DayOfWeek firstDayOfWeek) => day.Date.AddDays(-(((int)day.DayOfWeek - (int)firstDayOfWeek + 7) % 7));

    private static DateTime PeriodOf(Period unit, DateTime day, DayOfWeek firstDayOfWeek = DayOfWeek.Monday) => unit switch
    {
        Period.Week => WeekStart(day, firstDayOfWeek),
        Period.Month => new DateTime(day.Year, day.Month, 1),
        Period.Year => new DateTime(day.Year, 1, 1),
        _ => day.Date
    };

    private static DateTime Add(Period unit, DateTime start, int count) => unit switch
    {
        Period.Week => start.AddDays(7 * count),
        Period.Month => start.AddMonths(count),
        Period.Year => start.AddYears(count),
        _ => start.AddDays(count)
    };

    // Monday weeks carry their ISO number.
    private static string NameOfPeriod(Period unit, DateTime start) => unit switch
    {
        Period.Week => $"W{ISOWeek.GetWeekOfYear(start)}, {start:dddd, MMMM d} - {start.AddDays(6):dddd, MMMM d}",
        Period.Month => start.ToString("Y"),
        Period.Year => start.ToString("yyyy"),
        _ => start.ToString("dddd, MMMM d")
    };

    private static string LabelOfPeriod(Period unit, DateTime start) => unit switch
    {
        Period.Week => $"W{ISOWeek.GetWeekOfYear(start)}",
        Period.Month => start.ToString("MMM"),
        Period.Year => start.ToString("yyyy"),
        _ => start.Day.ToString()
    };

    // The count periods of a strip that ends at the period of the day.
    private static List<string> StripOf(Period unit, DateTime today, int count, int pages = 0) =>
        [.. Enumerable.Range(1 - count + pages * count, count).Select(x => NameOfPeriod(unit, Add(unit, PeriodOf(unit, today), x)))];

    // The expectation on the day the test started, or on the day after midnight.
    private static IResolveConstraint OnEitherDay<T>(Func<DateTime, T> expected, DateTime before) =>
        Is.EqualTo(expected(before)).Or.EqualTo(expected(DateTime.Today));

    private static readonly Period[] _units = [Period.Week, Period.Month, Period.Year];

    // --- The unit ---

    [TestCase(Period.Day, false)]
    [TestCase(Period.Day, true)]
    [TestCase(Period.Week, false)]
    [TestCase(Period.Week, true)]
    [TestCase(Period.Month, false)]
    [TestCase(Period.Month, true)]
    [TestCase(Period.Year, false)]
    [TestCase(Period.Year, true)]
    public async Task Strip_PeriodAndSetting_DrawDaysOrPeriods(Period period, bool inPeriods)
    {
        DateTime before = DateTime.Today;

        await StartWith(period, smallInPeriods: inPeriods);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        Period unit = inPeriods ? period : Period.Day;

        Assert.Multiple(() =>
        {
            Assert.That(Names(cut), OnEitherDay(today => StripOf(unit, today, 7), before));
            Assert.That(Labels(cut), OnEitherDay(today => Enumerable.Range(-6, 7).Select(x => LabelOfPeriod(unit, Add(unit, PeriodOf(unit, today), x))).ToList(), before));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_LargeCalendarSettingAlone_KeepsDays(Period period)
    {
        DateTime before = DateTime.Today;

        await StartWith(period, smallInPeriods: false, largeInPeriods: true);

        Assert.That(Names(RenderStrip()), OnEitherDay(today => StripOf(Period.Day, today, 7), before));
    }

    [TestCase(Period.Week, 2)]
    [TestCase(Period.Week, 3)]
    [TestCase(Period.Month, 3)]
    [TestCase(Period.Year, 2)]
    public async Task Strip_RepeatIntervalAboveOne_DrawsEveryPeriod(Period period, int interval)
    {
        DateTime before = DateTime.Today;

        await StartWith(period, repeatInterval: interval);

        Assert.That(Names(RenderStrip()), OnEitherDay(today => StripOf(period, today, 7), before));
    }

    // The setting and the repeat period reach the strip of a row that stays on screen.
    [Test]
    public async Task Strip_SettingAndPeriodChangedWhileShown_DrawTheNewUnitWithTheTabStopOnTheFirstCell()
    {
        DateTime before = DateTime.Today;

        await StartWith(Period.Week);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        async Task<(List<string> Names, int Active)> After(Action change)
        {
            await Press(cut, "End");

            change();
            cut.Render();

            return (Names(cut), ActiveIndex(cut));
        }

        (List<string>, int) off = await After(() => _app.ClientState.Settings.ShowSmallCalendarInRepeatPeriod = false);
        (List<string>, int) on = await After(() => _app.ClientState.Settings.ShowSmallCalendarInRepeatPeriod = true);
        (List<string>, int) month = await After(() => _habit.RepeatPeriod = Period.Month);
        (List<string>, int) year = await After(() => _habit.RepeatPeriod = Period.Year);
        (List<string>, int) day = await After(() => _habit.RepeatPeriod = Period.Day);
        (List<string>, int) week = await After(() => _habit.RepeatPeriod = Period.Week);

        Assert.Multiple(() =>
        {
            Assert.That(off, OnEitherDay(today => (StripOf(Period.Day, today, 7), 0), before));
            Assert.That(on, OnEitherDay(today => (StripOf(Period.Week, today, 7), 0), before));
            Assert.That(month, OnEitherDay(today => (StripOf(Period.Month, today, 7), 0), before));
            Assert.That(year, OnEitherDay(today => (StripOf(Period.Year, today, 7), 0), before));
            Assert.That(day, OnEitherDay(today => (StripOf(Period.Day, today, 7), 0), before));
            Assert.That(week, OnEitherDay(today => (StripOf(Period.Week, today, 7), 0), before));
        });
    }

    // The rows of the habit list have no key, so one calendar can be given another habit.
    [Test]
    public async Task Strip_GivenAHabitOfAnotherPeriod_DrawsItAndStoresOnItAlone()
    {
        DateTime before = DateTime.Today;

        await StartWith(Period.Week);

        await _app.ClientState.AddUserData([new CategoryModel { Title = "Home", Habits = [new HabitModel { Title = "Clean", RepeatPeriod = Period.Month, TimesDone = [] }] }]);
        HabitModel monthly = _app.ClientState.Habits!.Values.Single(x => x.Title == "Clean");
        DateTime lastMonth = PeriodOf(Period.Month, before).AddMonths(-1);
        await _app.Get<IHabitService>().AddTimeDone(monthly, lastMonth.AddDays(3).AddHours(8));

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        cut.Render(parameters => parameters.Add(p => p.Habit, monthly));

        Assert.That(Names(cut), OnEitherDay(today => StripOf(Period.Month, today, 7), before));

        await Cells(cut)[6].ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetTimes(monthly.Id), Has.Count.EqualTo(2));
            Assert.That(await Stored(), Is.Empty);
        });
    }

    [Test]
    public async Task Strip_CompletionsNotLoadedYet_AreReadAndCounted()
    {
        DateTime before = DateTime.Today;

        await StartWith(Period.Week);

        DateTime lastWeek = PeriodOf(Period.Week, before).AddDays(-7);
        await _app.Get<IHabitService>().LoadTimesDone(_habit);
        await _app.Get<IHabitService>().AddTimeDone(_habit, lastWeek.AddHours(8));
        await _app.Get<IHabitService>().AddTimeDone(_habit, lastWeek.AddDays(6).AddHours(23));
        _habit.TimesDone = null;
        _habit.TimesDoneByDay = null;

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        IElement cell = Cells(cut).Single(x => NameOf(x) == NameOfPeriod(Period.Week, lastWeek));

        Assert.Multiple(() =>
        {
            Assert.That(cell.GetAttribute("aria-label"), Is.EqualTo($"{NameOfPeriod(Period.Week, lastWeek)} — 2 times done"));
            Assert.That(cell.QuerySelector("small")!.TextContent, Is.EqualTo("2x"));
            Assert.That(cell.ClassList, Does.Contain("bg-success-subtle"));
        });
    }

    // --- The strip ---

    [TestCaseSource(nameof(_units))]
    public async Task Strip_CurrentPeriod_IsTheLastCellAndTheOnlyOneWithTheBorder(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        Assert.That(Cells(cut).Select(x => x.ClassList.Contains("border-primary-subtle")), Is.EqualTo(new[] { false, false, false, false, false, false, true }));
        Assert.That(NameOf(Cells(cut)[6]), OnEitherDay(today => NameOfPeriod(unit, PeriodOf(unit, today)), before));
    }

    private static IEnumerable<TestCaseData> Lengths()
    {
        foreach (Period unit in _units)
        {
            yield return new TestCaseData(unit, 360, false, 0, 7);
            yield return new TestCaseData(unit, 860, true, 0, 10);
            yield return new TestCaseData(unit, 2000, false, 1, 1);
            yield return new TestCaseData(unit, 2000, false, 5, 5);
            yield return new TestCaseData(unit, 2000, false, 31, 31);
        }
    }

    [TestCaseSource(nameof(Lengths))]
    public async Task Strip_WidthAndLength_DecideHowManyPeriods(Period unit, int columnWidth, bool displayBasedOnWidth, int maxSmallCalendarDays, int count)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, maxSmallCalendarDays: maxSmallCalendarDays);

        Assert.That(Names(RenderStrip(columnWidth, displayBasedOnWidth)), OnEitherDay(today => StripOf(unit, today, count), before));
    }

    [TestCase(DayOfWeek.Sunday)]
    [TestCase(DayOfWeek.Saturday)]
    public async Task Strip_WeekStart_DecidesWhereAWeekBegins(DayOfWeek firstDayOfWeek)
    {
        DateTime before = DateTime.Today;

        await StartWith(Period.Week, firstDayOfWeek: firstDayOfWeek);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        List<string> Starts() => [.. Names(cut).Select(x => x[(x.IndexOf(", ") + 2)..x.IndexOf(" - ")])];

        List<string> Expected(DateTime today, DayOfWeek first) => [.. Enumerable.Range(-6, 7).Select(x => WeekStart(today, first).AddDays(7 * x).ToString("dddd, MMMM d"))];

        List<string> chosen = Starts();

        _app.ClientState.Settings.FirstDayOfWeek = DayOfWeek.Monday;
        cut.Render();

        List<string> monday = Starts();

        Assert.Multiple(() =>
        {
            Assert.That(chosen, OnEitherDay(today => Expected(today, firstDayOfWeek), before));
            Assert.That(monday, OnEitherDay(today => Expected(today, DayOfWeek.Monday), before));
        });
    }

    [TestCase(Period.Month)]
    [TestCase(Period.Year)]
    public async Task Strip_WeekStartChanged_LeavesMonthsAndYears(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, firstDayOfWeek: DayOfWeek.Sunday);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        _app.ClientState.Settings.FirstDayOfWeek = DayOfWeek.Wednesday;
        cut.Render();

        Assert.That(Names(cut), OnEitherDay(today => StripOf(unit, today, 7), before));
    }

    // Weeks and months of the year of the last cell are emphasized, and years always are.
    [TestCase(Period.Week, 0)]
    [TestCase(Period.Week, 1)]
    [TestCase(Period.Month, 0)]
    [TestCase(Period.Month, 1)]
    [TestCase(Period.Year, 0)]
    [TestCase(Period.Year, 1)]
    public async Task Strip_Emphasis_MarksTheYearOfTheLastCell(Period unit, int pagesBack)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, maxSmallCalendarDays: 20);

        IRenderedComponent<CalendarComponent> cut = RenderStrip(columnWidth: 1000);

        for (int page = 0; page < pagesBack; page++)
            await Press(cut, "PageUp");

        List<bool> Expected(DateTime today)
        {
            List<DateTime> starts = [.. Enumerable.Range(-19 - 20 * pagesBack, 20).Select(x => Add(unit, PeriodOf(unit, today), x))];
            int year = starts[^1].AddDays(unit == Period.Week ? 3 : 0).Year;

            return [.. starts.Select(x => unit == Period.Year || x.AddDays(unit == Period.Week ? 3 : 0).Year == year)];
        }

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut).Select(x => x.ClassList.Contains("text-secondary-emphasis")), OnEitherDay(Expected, before));
            Assert.That(Cells(cut).Select(x => x.ClassList.Contains("text-secondary-emphasis") || x.ClassList.Contains("text-secondary")), Has.All.True);
            Assert.That(Cells(cut).Select(x => x.ClassList.Contains("text-warning") || x.ClassList.Contains("text-warning-emphasis")), Has.None.True);
        });
    }

    // A strip of five pages by five periods, so no period is skipped or shown twice.
    [TestCaseSource(nameof(_units))]
    public async Task Strip_Keys_MoveTheFocusAndPageByTheStripsWidth(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, maxSmallCalendarDays: 5);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        async Task<(List<string> Names, int Active)> After(string key)
        {
            await Press(cut, key);

            return (Names(cut), ActiveIndex(cut));
        }

        (List<string>, int) end = await After("End");
        (List<string>, int) right = await After("ArrowRight");
        (List<string>, int) left = await After("ArrowLeft");
        (List<string>, int) home = await After("Home");
        (List<string>, int) leftFromTheFirst = await After("ArrowLeft");
        (List<string>, int) down = await After("ArrowDown");
        (List<string>, int) up = await After("ArrowUp");
        (List<string>, int) pageUp = await After("PageUp");
        (List<string>, int) pageDown = await After("PageDown");
        (List<string>, int) other = await After("a");

        Assert.Multiple(() =>
        {
            Assert.That(end, OnEitherDay(today => (StripOf(unit, today, 5), 4), before), "End");
            Assert.That(right, OnEitherDay(today => (StripOf(unit, today, 5, 1), 0), before), "ArrowRight from the last cell");
            Assert.That(left, OnEitherDay(today => (StripOf(unit, today, 5), 4), before), "ArrowLeft from the first cell");
            Assert.That(home, OnEitherDay(today => (StripOf(unit, today, 5), 0), before), "Home");
            Assert.That(leftFromTheFirst, OnEitherDay(today => (StripOf(unit, today, 5, -1), 4), before), "ArrowLeft from the first cell");
            Assert.That(down, OnEitherDay(today => (StripOf(unit, today, 5), 0), before), "ArrowDown");
            Assert.That(up, OnEitherDay(today => (StripOf(unit, today, 5, -1), 4), before), "ArrowUp");
            Assert.That(pageUp, OnEitherDay(today => (StripOf(unit, today, 5, -2), 0), before), "PageUp");
            Assert.That(pageDown, OnEitherDay(today => (StripOf(unit, today, 5, -1), 0), before), "PageDown");
            Assert.That(other, OnEitherDay(today => (StripOf(unit, today, 5, -1), 0), before), "another key");
        });
    }

    // The middle day of the period before the current one: the fourth day of a week, the 15th, July 1st.
    private static DateTime MiddleOfThePeriodBefore(Period unit, DateTime today) => unit switch
    {
        Period.Week => PeriodOf(unit, today).AddDays(-7 + 3),
        Period.Month => PeriodOf(unit, today).AddMonths(-1).AddDays(14),
        _ => new DateTime(today.Year - 1, 7, 1)
    };

    [TestCaseSource(nameof(_units))]
    public async Task Strip_ClickThePeriodBefore_StoresItsMiddleDayAtMidday(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), OnEitherDay(today => new[] { (MiddleOfThePeriodBefore(unit, today).AddHours(12), (DateTime?)MiddleOfThePeriodBefore(unit, today).AddHours(12), 5.0) }, before));
            Assert.That(cut.FindAll("div.mt-1"), Is.Empty);
            Assert.That(_changes, Is.EqualTo(1));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_ClickThePeriodBeforeOfAHabitWithAPlannedTime_StoresItsMiddleDayAtThatTime(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, plannedTime: new TimeOnly(18, 30));

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        DateTime Expected(DateTime today) => MiddleOfThePeriodBefore(unit, today).AddHours(18).AddMinutes(30);

        Assert.That(await Stored(), OnEitherDay(today => new[] { (Expected(today), (DateTime?)Expected(today), 5.0) }, before));
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_ClickTheCurrentPeriod_StoresNow(Period unit)
    {
        await StartWith(unit, plannedTime: new TimeOnly(0, 0));

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        DateTime from = DateTime.Now;
        await Cells(cut)[6].ClickAsync(new MouseEventArgs());
        DateTime to = DateTime.Now;

        (DateTime StartedAt, DateTime? CompletedAt, double Quantity) stored = (await Stored()).Single();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(stored.CompletedAt, Is.InRange(from, to));
            Assert.That(stored.StartedAt, Is.EqualTo(stored.CompletedAt));
            Assert.That((await _app.Store.GetHabit(_habit.Id))!.LastTimeDoneAt, Is.EqualTo(stored.CompletedAt));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_ClickAFuturePeriod_StoresNothing(Period unit)
    {
        await StartWith(unit, displayMetric: DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Press(cut, "PageDown");
        await Cells(cut)[0].ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.Empty);
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_QuantityHabit_AsksForTheQuantityAndStoresItOnTheMiddleDay(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, displayMetric: DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        Assert.That(cut.Find("#completion-modal-quantity").GetAttribute("value"), Is.EqualTo("5"));

        cut.Find("#completion-modal-quantity").Change("3");
        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), OnEitherDay(today => new[] { (MiddleOfThePeriodBefore(unit, today).AddHours(12), (DateTime?)MiddleOfThePeriodBefore(unit, today).AddHours(12), 3.0) }, before));
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(_changes, Is.EqualTo(1));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_QuantityCancelled_StoresNothing(Period unit)
    {
        await StartWith(unit, displayMetric: DisplayMetric.Quantity);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());
        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_TimeHabitWithADuration_StartsTheDurationBeforeMidday(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, displayMetric: DisplayMetric.Time, duration: new TimeOnly(0, 30));

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), OnEitherDay(today => new[] { (MiddleOfThePeriodBefore(unit, today).AddHours(11).AddMinutes(30), (DateTime?)MiddleOfThePeriodBefore(unit, today).AddHours(12), 5.0) }, before));
    }

    [TestCase(Period.Week)]
    [TestCase(Period.Month)]
    public async Task Strip_ClickThePeriodBefore_MovesTheLastTimeDoneOnlyForward(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit);

        IHabitService habitService = _app.Get<IHabitService>();
        await habitService.LoadTimesDone(_habit);

        DateTime longAgo = Add(unit, PeriodOf(unit, before), -4).AddHours(8);
        await habitService.AddTimeDone(_habit, longAgo);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        DateTime? afterTheMiddle = (await _app.Store.GetHabit(_habit.Id))!.LastTimeDoneAt;

        DateTime now = DateTime.Now;
        await habitService.AddTimeDone(_habit, now);

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(afterTheMiddle, OnEitherDay(today => (DateTime?)MiddleOfThePeriodBefore(unit, today).AddHours(12), before));
            Assert.That((await _app.Store.GetHabit(_habit.Id))!.LastTimeDoneAt, Is.EqualTo(now));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Strip_PastDaysPrompt_AsksForThePeriodBeforeAndNotForTheCurrentOne(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, completionTimePrompt: CompletionTimePrompt.PastDays);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await Cells(cut)[6].ClickAsync(new MouseEventArgs());

        bool askedForTheCurrent = cut.FindAll("#completion-modal-time").Count == 1;

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        bool askedForTheOneBefore = cut.FindAll("#completion-modal-time").Count == 1;

        await cut.Find("#completion-modal-ok").ClickAsync(new MouseEventArgs());

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That((askedForTheCurrent, askedForTheOneBefore), Is.EqualTo((false, true)));
            Assert.That(stored, Has.Count.EqualTo(2));
            Assert.That(stored[1].CompletedAt, OnEitherDay(today => (DateTime?)MiddleOfThePeriodBefore(unit, today).AddHours(12), before));
        });
    }

    // --- The detail ---

    private IRenderedComponent<CalendarComponent> RenderDetail(bool displayTimeList = false) =>
        _app.Ctx.Render<CalendarComponent>(parameters => parameters
            .Add(p => p.Habit, _habit)
            .Add(p => p.HabitChanged, (HabitModel? _) => _changes++)
            .Add(p => p.DisplayMonth, true)
            .Add(p => p.DisplayTimeList, displayTimeList));

    private static string Header(IRenderedComponent<CalendarComponent> cut) => cut.Find("div.input-group.mb-1 span.input-group-text").TextContent;

    private static List<string> ArrowLabels(IRenderedComponent<CalendarComponent> cut) => [.. cut.FindAll("div.input-group.mb-1 button").Select(x => x.GetAttribute("aria-label")!)];

    private static Task Click(IRenderedComponent<CalendarComponent> cut, string ariaLabel) =>
        cut.Find($"button[aria-label='{ariaLabel}']").ClickAsync(new MouseEventArgs());

    // The year a grid of weeks or months shows, or the last year of a grid of years.
    private static int ShownYear(IRenderedComponent<CalendarComponent> cut) => int.Parse(Header(cut).Split(" - ")[^1]);

    // Turns the pages until the grid shows the year.
    private static async Task GoToYear(IRenderedComponent<CalendarComponent> cut, Period unit, int year)
    {
        string next = unit == Period.Year ? "Next 12 years" : "Next year";
        string previous = unit == Period.Year ? "Previous 12 years" : "Previous year";
        int page = unit == Period.Year ? 12 : 1;

        while (ShownYear(cut) < year)
            await Click(cut, next);

        while (ShownYear(cut) - page >= year)
            await Click(cut, previous);
    }

    private static DateTime FirstWeek(int year) => ISOWeek.ToDateTime(year, 1, DayOfWeek.Monday);

    [TestCaseSource(nameof(_units))]
    public async Task Detail_InPeriods_DrawsTheGridOfTheYearOfTheCurrentPeriod(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, smallInPeriods: false, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        (int Count, string First, string Last, string Header) Expected(DateTime today) => unit switch
        {
            Period.Week => (56, NameOfPeriod(unit, FirstWeek(ISOWeek.GetYear(today))), NameOfPeriod(unit, FirstWeek(ISOWeek.GetYear(today)).AddDays(7 * 55)), ISOWeek.GetYear(today).ToString()),
            Period.Month => (12, NameOfPeriod(unit, new DateTime(today.Year, 1, 1)), NameOfPeriod(unit, new DateTime(today.Year, 12, 1)), today.Year.ToString()),
            _ => (12, NameOfPeriod(unit, new DateTime(today.Year - 11, 1, 1)), NameOfPeriod(unit, new DateTime(today.Year, 1, 1)), $"{today.Year - 11} - {today.Year}")
        };

        string[] arrows = unit switch
        {
            Period.Week => ["Previous 7 weeks", "Previous year", "Next year", "Next 7 weeks"],
            Period.Month => ["Previous 4 months", "Previous year", "Next year", "Next 4 months"],
            _ => ["Previous 4 years", "Previous 12 years", "Next 12 years", "Next 4 years"]
        };

        Assert.Multiple(() =>
        {
            Assert.That((Cells(cut).Count, NameOf(Cells(cut)[0]), NameOf(Cells(cut)[^1]), Header(cut)), OnEitherDay(Expected, before));
            Assert.That(cut.FindAll("[role='columnheader']"), Is.Empty);
            Assert.That(ArrowLabels(cut), Is.EqualTo(arrows));
            Assert.That(cut.FindAll("[role='row']").Select(x => x.QuerySelectorAll("[role='gridcell']").Length).Distinct(), Is.EqualTo(new[] { unit == Period.Week ? 7 : 4 }));
        });
    }

    [TestCase(Period.Week, false)]
    [TestCase(Period.Day, true)]
    public async Task Detail_SettingOffOrADailyHabit_KeepsTheMonth(Period period, bool largeInPeriods)
    {
        await StartWith(period, largeInPeriods: largeInPeriods);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut), Has.Count.EqualTo(42));
            Assert.That(cut.FindAll("[role='columnheader']"), Has.Count.EqualTo(7));
            Assert.That(ArrowLabels(cut), Is.EqualTo(new[] { "Previous week", "Previous month", "Next month", "Next week" }));
        });
    }

    [TestCase(Period.Day, "50px")]
    [TestCase(Period.Week, "50px")]
    [TestCase(Period.Month, "87.5px")]
    [TestCase(Period.Year, "87.5px")]
    public async Task Detail_CellWidth_FillsTheWidthOfSevenDays(Period period, string width)
    {
        await StartWith(period, largeInPeriods: true);

        CultureInfo saved = CultureInfo.CurrentCulture;

        try
        {
            List<string> widths = [];

            foreach (string culture in new[] { "en-US", "de-DE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);

                widths.AddRange(Cells(RenderDetail()).Select(x => x.GetAttribute("style")!.Split(';').Select(y => y.Trim()).Single(y => y.StartsWith("width:"))));
            }

            Assert.That(widths.Distinct(), Is.EqualTo(new[] { $"width: {width}" }));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Test]
    public async Task Detail_Weeks_OuterArrowsTurnAYearAndInnerArrowsARow()
    {
        await StartWith(Period.Week, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        await GoToYear(cut, Period.Week, 2026);

        (string, string) State() => (NameOf(Cells(cut)[0]), Header(cut));

        await Click(cut, "Next year");
        (string, string) nextYear = State();
        await Click(cut, "Previous year");
        (string, string) back = State();
        await Click(cut, "Next 7 weeks");
        (string, string) nextRow = State();
        await Click(cut, "Previous year");
        (string, string) previousYearFromTheRow = State();
        await Click(cut, "Previous 7 weeks");
        (string, string) previousRow = State();

        Assert.Multiple(() =>
        {
            Assert.That(nextYear, Is.EqualTo((NameOfPeriod(Period.Week, FirstWeek(2027)), "2027")));
            Assert.That(back, Is.EqualTo((NameOfPeriod(Period.Week, FirstWeek(2026)), "2026")));
            Assert.That(nextRow, Is.EqualTo((NameOfPeriod(Period.Week, FirstWeek(2026).AddDays(49)), "2026")));
            Assert.That(previousYearFromTheRow, Is.EqualTo((NameOfPeriod(Period.Week, FirstWeek(2025)), "2025")));
            Assert.That(previousRow, Is.EqualTo((NameOfPeriod(Period.Week, FirstWeek(2025).AddDays(-49)), "2025")));
        });
    }

    [Test]
    public async Task Detail_Months_OuterArrowsTurnAYearAndInnerArrowsARow()
    {
        await StartWith(Period.Month, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        await GoToYear(cut, Period.Month, 2026);

        (string, string) State() => (NameOf(Cells(cut)[0]), Header(cut));

        await Click(cut, "Next 4 months");
        (string, string) may = State();
        await Click(cut, "Next 4 months");
        (string, string) september = State();
        await Click(cut, "Next year");
        (string, string) nextYearFromTheRow = State();
        await Click(cut, "Previous 4 months");
        (string, string) previousRow = State();

        Assert.Multiple(() =>
        {
            Assert.That(may, Is.EqualTo(("May 2026", "2026")));
            Assert.That(september, Is.EqualTo(("September 2026", "2027")));
            Assert.That(nextYearFromTheRow, Is.EqualTo(("January 2028", "2028")));
            Assert.That(previousRow, Is.EqualTo(("September 2027", "2028")));
        });
    }

    [Test]
    public async Task Detail_Years_OuterArrowsTurnTwelveYearsAndInnerArrowsFour()
    {
        await StartWith(Period.Year, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        int year = ShownYear(cut);

        (string, string) State() => (NameOf(Cells(cut)[0]), Header(cut));

        await Click(cut, "Next 12 years");
        (string, string) next = State();
        await Click(cut, "Previous 4 years");
        (string, string) previousRow = State();
        await Click(cut, "Previous 12 years");
        (string, string) previous = State();

        Assert.Multiple(() =>
        {
            Assert.That(next, Is.EqualTo(($"{year + 1}", $"{year + 1} - {year + 12}")));
            Assert.That(previousRow, Is.EqualTo(($"{year - 3}", $"{year - 3} - {year + 8}")));
            Assert.That(previous, Is.EqualTo(($"{year - 15}", $"{year - 15} - {year - 4}")));
        });
    }

    private static List<bool> Emphasized(IRenderedComponent<CalendarComponent> cut) => [.. Cells(cut).Select(x => x.ClassList.Contains("text-secondary-emphasis"))];

    // 2026 has 53 Monday weeks and 2027 has 52, so the last row holds three and four weeks of the next year.
    [TestCase(2026, 53)]
    [TestCase(2027, 52)]
    public async Task Detail_Weeks_EmphasizeTheWeeksOfTheShownYear(int year, int weeks)
    {
        await StartWith(Period.Week, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        await GoToYear(cut, Period.Week, year);

        Assert.That(Emphasized(cut), Is.EqualTo(Enumerable.Range(0, 56).Select(x => x < weeks)));
    }

    // A grid that starts in September shows the next year, as a month grid shows the next month after the 14th.
    [Test]
    public async Task Detail_ShiftedMonths_EmphasizeTheShownYear()
    {
        await StartWith(Period.Month, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        await GoToYear(cut, Period.Month, 2026);

        await Click(cut, "Next 4 months");

        List<bool> may = Emphasized(cut);

        await Click(cut, "Next 4 months");

        Assert.Multiple(() =>
        {
            Assert.That(may, Is.EqualTo(Enumerable.Range(0, 12).Select(x => x < 8)));
            Assert.That(Emphasized(cut), Is.EqualTo(Enumerable.Range(0, 12).Select(x => x >= 4)));
            Assert.That(Header(cut), Is.EqualTo("2027"));
        });
    }

    [Test]
    public async Task Detail_Years_AreAllEmphasized()
    {
        await StartWith(Period.Year, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        Assert.That(Emphasized(cut), Has.All.True);
    }

    [TestCaseSource(nameof(_units))]
    public async Task Detail_CurrentPeriod_CarriesTheBorder(Period unit)
    {
        DateTime before = DateTime.Today;

        await StartWith(unit, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        Assert.That(Cells(cut).Where(x => x.ClassList.Contains("border-primary-subtle")).Select(NameOf), OnEitherDay(today => new[] { NameOfPeriod(unit, PeriodOf(unit, today)) }, before));
    }

    // --- The keyboard of the detail ---

    private static string ActiveName(IRenderedComponent<CalendarComponent> cut) => NameOf(Cells(cut).Single(x => x.GetAttribute("tabindex") == "0"));

    // Moves the focus to the first cell without leaving the grid.
    private static async Task ToFirstCell(IRenderedComponent<CalendarComponent> cut, int columns)
    {
        await Press(cut, "Home");

        while (ActiveIndex(cut) >= columns)
            await Press(cut, "ArrowUp");
    }

    // Moves the focus to the last cell without leaving the grid.
    private static async Task ToLastCell(IRenderedComponent<CalendarComponent> cut, int columns)
    {
        await Press(cut, "End");

        while (ActiveIndex(cut) < Cells(cut).Count - 1)
            await Press(cut, "ArrowDown");
    }

    private async Task<IRenderedComponent<CalendarComponent>> DetailOf2026(Period unit)
    {
        await StartWith(unit, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        await GoToYear(cut, unit, unit == Period.Year ? ShownYear(cut) : 2026);

        return cut;
    }

    [Test]
    public async Task Detail_WeekKeys_MoveByWeeksAndOpenTheYearThatHoldsTheNext()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(Period.Week);

        async Task<(string, string)> After(string key)
        {
            await Press(cut, key);

            return (ActiveName(cut), Header(cut));
        }

        string Week(DateTime start) => NameOfPeriod(Period.Week, start);

        (string, string) right = await After("ArrowRight");
        (string, string) down = await After("ArrowDown");
        (string, string) up = await After("ArrowUp");
        (string, string) left = await After("ArrowLeft");
        (string, string) leftFromTheFirst = await After("ArrowLeft");

        await GoToYear(cut, Period.Week, 2026);
        await ToFirstCell(cut, 7);
        (string, string) upFromTheFirst = await After("ArrowUp");

        await GoToYear(cut, Period.Week, 2026);
        await ToLastCell(cut, 7);
        (string, string) last = (ActiveName(cut), Header(cut));
        (string, string) rightFromTheLast = await After("ArrowRight");

        await GoToYear(cut, Period.Week, 2026);
        await ToLastCell(cut, 7);
        (string, string) downFromTheLast = await After("ArrowDown");

        Assert.Multiple(() =>
        {
            Assert.That(right, Is.EqualTo((Week(FirstWeek(2026).AddDays(7)), "2026")));
            Assert.That(down, Is.EqualTo((Week(FirstWeek(2026).AddDays(56)), "2026")));
            Assert.That(up, Is.EqualTo((Week(FirstWeek(2026).AddDays(7)), "2026")));
            Assert.That(left, Is.EqualTo((Week(FirstWeek(2026)), "2026")));
            Assert.That(leftFromTheFirst, Is.EqualTo((Week(new DateTime(2025, 12, 22)), "2025")));
            Assert.That(upFromTheFirst, Is.EqualTo((Week(new DateTime(2025, 11, 10)), "2025")));
            Assert.That(last, Is.EqualTo((Week(new DateTime(2027, 1, 18)), "2026")));
            Assert.That(rightFromTheLast, Is.EqualTo((Week(new DateTime(2027, 1, 25)), "2027")));
            Assert.That(downFromTheLast, Is.EqualTo((Week(new DateTime(2027, 3, 8)), "2027")));
        });
    }

    [Test]
    public async Task Detail_MonthKeys_MoveByMonthsAndOpenTheYearThatHoldsTheNext()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(Period.Month);

        async Task<(string, string)> After(string key)
        {
            await Press(cut, key);

            return (ActiveName(cut), Header(cut));
        }

        (string, string) leftFromTheFirst = await After("ArrowLeft");
        (string, string) rightFromTheLast = await After("ArrowRight");

        await GoToYear(cut, Period.Month, 2026);
        await ToFirstCell(cut, 4);
        (string, string) upFromTheFirst = await After("ArrowUp");

        await GoToYear(cut, Period.Month, 2026);
        await ToLastCell(cut, 4);
        (string, string) last = (ActiveName(cut), Header(cut));
        (string, string) downFromTheLast = await After("ArrowDown");

        Assert.Multiple(() =>
        {
            Assert.That(leftFromTheFirst, Is.EqualTo(("December 2025", "2025")));
            Assert.That(rightFromTheLast, Is.EqualTo(("January 2026", "2026")));
            Assert.That(upFromTheFirst, Is.EqualTo(("September 2025", "2025")));
            Assert.That(last, Is.EqualTo(("December 2026", "2026")));
            Assert.That(downFromTheLast, Is.EqualTo(("April 2027", "2027")));
        });
    }

    [Test]
    public async Task Detail_YearKeys_MoveByYearsAndOpenTheTwelveYearsThatHoldTheNext()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(Period.Year);
        int year = ShownYear(cut);

        async Task<(string, string)> After(string key)
        {
            await Press(cut, key);

            return (ActiveName(cut), Header(cut));
        }

        (string, string) leftFromTheFirst = await After("ArrowLeft");
        (string, string) rightFromTheLast = await After("ArrowRight");
        (string, string) upFromTheFirst = await After("ArrowUp");
        await ToLastCell(cut, 4);
        (string, string) downFromTheLast = await After("ArrowDown");

        Assert.Multiple(() =>
        {
            Assert.That(leftFromTheFirst, Is.EqualTo(($"{year - 12}", $"{year - 23} - {year - 12}")));
            Assert.That(rightFromTheLast, Is.EqualTo(($"{year - 11}", $"{year - 11} - {year}")));
            Assert.That(upFromTheFirst, Is.EqualTo(($"{year - 15}", $"{year - 23} - {year - 12}")));
            Assert.That(downFromTheLast, Is.EqualTo(($"{year - 8}", $"{year - 11} - {year}")));
        });
    }

    // The keys open the year aligned at its week 1, also from a grid shifted by rows.
    [Test]
    public async Task Detail_WeekKeyPastTheEdgeOfAShiftedGrid_OpensTheYearAligned()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(Period.Week);

        await Click(cut, "Next 7 weeks");
        await Press(cut, "ArrowLeft");

        Assert.Multiple(() =>
        {
            Assert.That(ActiveName(cut), Is.EqualTo(NameOfPeriod(Period.Week, FirstWeek(2026).AddDays(42))));
            Assert.That(NameOf(Cells(cut)[0]), Is.EqualTo(NameOfPeriod(Period.Week, FirstWeek(2026))));
            Assert.That(Header(cut), Is.EqualTo("2026"));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Detail_HomeAndEnd_GoToTheEndsOfTheRow(Period unit)
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(unit);

        int columns = unit == Period.Week ? 7 : 4;
        int rows = unit == Period.Week ? 8 : 3;

        await Press(cut, "End");
        int endOfTheFirst = ActiveIndex(cut);
        await Press(cut, "Home");
        int homeOfTheFirst = ActiveIndex(cut);

        for (int row = 1; row < rows; row++)
            await Press(cut, "ArrowDown");

        await Press(cut, "End");
        int endOfTheLast = ActiveIndex(cut);
        await Press(cut, "Home");
        int homeOfTheLast = ActiveIndex(cut);

        Assert.That((endOfTheFirst, homeOfTheFirst, endOfTheLast, homeOfTheLast), Is.EqualTo((columns - 1, 0, rows * columns - 1, (rows - 1) * columns)));
    }

    // 2026 has a week 53 and 2027 has not.
    [Test]
    public async Task Detail_WeekPages_KeepTheWeekNumber()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(Period.Week);

        await ToLastCell(cut, 7);
        for (int column = 0; column < 3; column++)
            await Press(cut, "ArrowLeft");

        string week53 = ActiveName(cut);

        await Press(cut, "PageDown");
        (string, string) next = (ActiveName(cut), Header(cut));
        await Press(cut, "PageUp");
        (string, string) back = (ActiveName(cut), Header(cut));

        Assert.Multiple(() =>
        {
            Assert.That(week53, Is.EqualTo(NameOfPeriod(Period.Week, new DateTime(2026, 12, 28))));
            Assert.That(next, Is.EqualTo((NameOfPeriod(Period.Week, new DateTime(2027, 12, 27)), "2027")));
            Assert.That(back, Is.EqualTo((NameOfPeriod(Period.Week, new DateTime(2026, 12, 21)), "2026")));
        });
    }

    [Test]
    public async Task Detail_MonthAndYearPages_KeepThePosition()
    {
        IRenderedComponent<CalendarComponent> months = await DetailOf2026(Period.Month);

        await ToLastCell(months, 4);
        await Press(months, "PageDown");
        (string, string) december = (ActiveName(months), Header(months));
        await Press(months, "PageUp");
        await Press(months, "PageUp");
        (string, string) decemberBefore = (ActiveName(months), Header(months));

        _app.Dispose();

        IRenderedComponent<CalendarComponent> years = await DetailOf2026(Period.Year);
        int year = ShownYear(years);

        await Press(years, "ArrowRight");
        await Press(years, "PageDown");
        (string, string) nextYears = (ActiveName(years), Header(years));

        Assert.Multiple(() =>
        {
            Assert.That(december, Is.EqualTo(("December 2027", "2027")));
            Assert.That(decemberBefore, Is.EqualTo(("December 2025", "2025")));
            Assert.That(nextYears, Is.EqualTo(($"{year + 2}", $"{year + 1} - {year + 12}")));
        });
    }

    [TestCaseSource(nameof(_units))]
    public async Task Detail_OtherKey_MovesNothing(Period unit)
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(unit);

        string before = ActiveName(cut);

        await Press(cut, "a");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(ActiveName(cut), Is.EqualTo(before));
            await _app.JsInterop.DidNotReceive().FocusElement(Arg.Any<ElementReference>());
        });
    }

    // --- The unit of the detail changed while it is shown ---

    [Test]
    public async Task Detail_PeriodAndSettingChangedWhileShown_StartOverWithNothingSelected()
    {
        DateTime before = DateTime.Today;

        await StartWith(Period.Week, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        async Task<(int Count, string First, int Active, int Selected)> After(Action change)
        {
            await Cells(cut)[5].ClickAsync(new MouseEventArgs());

            change();
            cut.Render();

            return (Cells(cut).Count, NameOf(Cells(cut)[0]), ActiveIndex(cut), Cells(cut).Count(x => x.ClassList.Contains("border-success-subtle")));
        }

        (int, string, int, int) month = await After(() => _habit.RepeatPeriod = Period.Month);
        (int, string, int, int) year = await After(() => _habit.RepeatPeriod = Period.Year);
        (int, string, int, int) off = await After(() => _app.ClientState.Settings.ShowLargeCalendarInRepeatPeriod = false);

        Assert.Multiple(() =>
        {
            Assert.That(month, OnEitherDay(today => (12, $"January {today.Year}", 0, 0), before));
            Assert.That(year, OnEitherDay(today => (12, $"{today.Year - 11}", 0, 0), before));
            Assert.That((off.Item1, off.Item3, off.Item4), Is.EqualTo((42, 0, 0)));
        });
    }

    [Test]
    public async Task Detail_WeekStartChangedInWeeks_StartsOverWithNothingSelected()
    {
        DateTime before = DateTime.Today;

        await StartWith(Period.Week, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        _app.ClientState.Settings.FirstDayOfWeek = DayOfWeek.Sunday;
        cut.Render();

        Assert.Multiple(() =>
        {
            Assert.That(Cells(cut).Count(x => x.ClassList.Contains("border-success-subtle")), Is.Zero);
            Assert.That(NameOf(Cells(cut)[0])[(NameOf(Cells(cut)[0]).IndexOf(", ") + 2)..NameOf(Cells(cut)[0]).IndexOf(" - ")],
                OnEitherDay(today => WeekStart(new DateTime(WeekStart(today, DayOfWeek.Sunday).AddDays(3).Year, 1, 4), DayOfWeek.Sunday).ToString("dddd, MMMM d"), before));
        });
    }

    [Test]
    public async Task Detail_WeekStartChangedInMonths_KeepsTheGridAndTheSelection()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf2026(Period.Month);

        await Click(cut, "Next 4 months");
        await Cells(cut)[5].ClickAsync(new MouseEventArgs());

        _app.ClientState.Settings.FirstDayOfWeek = DayOfWeek.Sunday;
        cut.Render();

        Assert.Multiple(() =>
        {
            Assert.That(NameOf(Cells(cut)[0]), Is.EqualTo("May 2026"));
            Assert.That(Cells(cut).Where(x => x.ClassList.Contains("border-success-subtle")).Select(NameOf), Is.EqualTo(new[] { "October 2026" }));
        });
    }

    // --- Text that has to fit in 50 pixels ---

    private static string? StyleOf(IElement cell, int child) => cell.Children[child].GetAttribute("style");

    // Twelve months hold both six letter names, "maalis" and "marras".
    [Test]
    [SetCulture("fi-FI")]
    public async Task Strip_AMonthNameLongerThanFiveLetters_TakesTheSmallFont()
    {
        await StartWith(Period.Month);

        IRenderedComponent<CalendarComponent> cut = RenderStrip(columnWidth: 600);

        Assert.Multiple(() =>
        {
            Assert.That(Labels(cut).Where(x => x.Length > 5), Is.EquivalentTo(new[] { "maalis", "marras" }));
            Assert.That(Cells(cut).Where(x => StyleOf(x, 0) == "font-size: 0.65rem;").Select(x => x.Children[0].TextContent), Is.EquivalentTo(new[] { "maalis", "marras" }));
            Assert.That(Cells(cut).Count(x => StyleOf(x, 0) is null), Is.EqualTo(10));
        });
    }

    [Test]
    [SetCulture("fi-FI")]
    public async Task Detail_TheWideCellsOfMonthsKeepTheirFont()
    {
        await StartWith(Period.Month, largeInPeriods: true);

        IRenderedComponent<CalendarComponent> cut = RenderDetail(true);

        Assert.That(Cells(cut).Select(x => StyleOf(x, 0)), Is.All.Null);
    }

    [Test]
    public async Task Strip_AStatusLongerThanFiveCharacters_TakesTheSmallFont()
    {
        await StartWith(Period.Year, displayMetric: DisplayMetric.Quantity);
        await _app.Store.AddTime(new TimeEntity { HabitId = _habit.Id, StartedAt = DateTime.Now, CompletedAt = DateTime.Now, Quantity = 1234.5 });
        await _app.Store.AddTime(new TimeEntity { HabitId = _habit.Id, StartedAt = DateTime.Now.AddYears(-1), CompletedAt = DateTime.Now.AddYears(-1), Quantity = 2.5 });

        IRenderedComponent<CalendarComponent> cut = RenderStrip();
        IReadOnlyList<IElement> cells = Cells(cut);

        Assert.Multiple(() =>
        {
            Assert.That(cells[^1].Children[1].TextContent, Is.EqualTo("(1234.5)"));
            Assert.That(StyleOf(cells[^1], 1), Is.EqualTo("font-size: 0.65rem;"));
            Assert.That(cells[^2].Children[1].TextContent, Is.EqualTo("(2.5)"));
            Assert.That(StyleOf(cells[^2], 1), Is.Null);
        });
    }

    // --- Selecting a period ---

    // Week 10 of 2025, from Monday March 3 to Sunday March 9, is in the past whenever the test runs.
    private static readonly DateTime _week10 = new(2025, 3, 3);

    private async Task<IRenderedComponent<CalendarComponent>> DetailOf(Period unit, int year, DisplayMetric displayMetric = DisplayMetric.Repetitions, bool displayTimeList = true, params TimeModel[] stored)
    {
        await StartWith(unit, largeInPeriods: true, displayMetric: displayMetric);

        foreach (TimeModel time in stored)
            await _app.Store.AddTime(new TimeEntity { HabitId = _habit.Id, StartedAt = time.StartedAt, CompletedAt = time.CompletedAt, Quantity = time.Quantity });

        IRenderedComponent<CalendarComponent> cut = RenderDetail(displayTimeList);
        // A grid of years ends at the year it shows, and only has to be turned when the year is not among its twelve.
        int shown = ShownYear(cut);
        await GoToYear(cut, unit, unit != Period.Year ? year : year >= shown - 11 && year <= shown ? shown : year + 11);

        return cut;
    }

    private static TimeModel Entry(DateTime startedAt, DateTime? completedAt = null, double quantity = 1) => new() { StartedAt = startedAt, CompletedAt = completedAt ?? startedAt, Quantity = quantity };

    private static IElement CellNamed(IRenderedComponent<CalendarComponent> cut, string name) => Cells(cut).Single(x => NameOf(x) == name);

    private static string Count(IRenderedComponent<CalendarComponent> cut) => cut.Find("div.mt-1 span").TextContent;

    private static List<string> Dates(IRenderedComponent<CalendarComponent> cut) => [.. cut.FindAll("input[aria-label='Date']").Select(x => x.GetAttribute("value")!)];

    private static List<string> Selected(IRenderedComponent<CalendarComponent> cut) => [.. Cells(cut).Where(x => x.ClassList.Contains("border-success-subtle")).Select(NameOf)];

    [Test]
    public async Task Detail_ClickAPeriod_SelectsItPagingKeepsItAndASecondClickClearsIt()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025);

        string week = NameOfPeriod(Period.Week, _week10);

        await CellNamed(cut, week).ClickAsync(new MouseEventArgs());

        List<string> selected = Selected(cut);

        await Click(cut, "Next year");

        (List<string>, int) paged = (Selected(cut), cut.FindAll("div.mt-1").Count);

        await Click(cut, "Previous year");

        List<string> back = Selected(cut);

        await CellNamed(cut, week).ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(selected, Is.EqualTo(new[] { week }));
            Assert.That(paged, Is.EqualTo((new List<string>(), 1)));
            Assert.That(back, Is.EqualTo(new[] { week }));
            Assert.That(Selected(cut), Is.Empty);
            Assert.That(cut.FindAll("div.mt-1"), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    private static readonly object[] _periodsOf2025 =
    [
        new object[] { Period.Week, new DateTime(2025, 3, 3), new DateTime(2025, 3, 9) },
        new object[] { Period.Month, new DateTime(2025, 3, 1), new DateTime(2025, 3, 31) },
        new object[] { Period.Year, new DateTime(2025, 1, 1), new DateTime(2025, 12, 31) }
    ];

    [TestCaseSource(nameof(_periodsOf2025))]
    public async Task Detail_SelectedPeriod_CountsAndListsItsFirstAndLastDayAndNotItsNeighbors(Period unit, DateTime first, DateTime last)
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf(unit, 2025, stored:
        [
            Entry(first.AddMinutes(-1)),
            Entry(first),
            Entry(last.AddHours(23).AddMinutes(59)),
            Entry(last.AddDays(1))
        ]);

        await CellNamed(cut, NameOfPeriod(unit, first)).ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(Count(cut), Is.EqualTo("2"));
            Assert.That(Dates(cut), Is.EqualTo(new[] { first.ToString("yyyy-MM-dd"), last.ToString("yyyy-MM-dd") }));
            Assert.That(cut.FindAll("input[aria-label='From']").Select(x => x.GetAttribute("value")), Is.EqualTo(new[] { "00:00:00", "23:59:00" }));
        });
    }

    [TestCaseSource(nameof(_periodsOf2025))]
    public async Task Detail_IncreaseTwiceAndDecreaseThreeTimes_StoreAtTheMiddleAndRemoveTheLast(Period unit, DateTime first, DateTime last)
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf(unit, 2025);

        DateTime middle = unit switch
        {
            Period.Week => first.AddDays(3).AddHours(12),
            Period.Month => first.AddDays(14).AddHours(12),
            _ => new DateTime(2025, 7, 1, 12, 0, 0)
        };

        string name = NameOfPeriod(unit, first);

        await CellNamed(cut, name).ClickAsync(new MouseEventArgs());

        List<(string Count, string Cell, int Stored)> states = [];

        async Task Record(string button)
        {
            await Click(cut, button);
            states.Add((Count(cut), CellNamed(cut, name).GetAttribute("aria-label")!, (await Stored()).Count));
        }

        await Record("Increase");
        await Record("Increase");

        List<(DateTime, DateTime?, double)> twice = await Stored();

        await Record("Decrease");
        await Record("Decrease");
        await Record("Decrease");

        Assert.Multiple(() =>
        {
            Assert.That(twice, Is.EqualTo(new[] { (middle, (DateTime?)middle, 5.0), (middle, (DateTime?)middle, 5.0) }));
            Assert.That(states, Is.EqualTo(new[]
            {
                ("1", $"{name} — 1 times done", 1),
                ("2", $"{name} — 2 times done", 2),
                ("1", $"{name} — 1 times done", 1),
                ("0", $"{name} — 0 times done", 0),
                ("0", $"{name} — 0 times done", 0)
            }));
            Assert.That(_changes, Is.EqualTo(4));
        });
    }

    // After + on a past period - takes back the one just added, not the one with the latest start.
    [Test]
    public async Task Detail_IncreaseThenDecrease_LeavesALaterCompletionOfThePeriod()
    {
        DateTime saturday = _week10.AddDays(5).AddHours(8);

        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, stored: [Entry(saturday)]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");
        await Click(cut, "Decrease");

        Assert.That(await Stored(), Is.EqualTo(new[] { (saturday, (DateTime?)saturday, 1.0) }));
    }

    [TestCase(DisplayMetric.Repetitions)]
    [TestCase(DisplayMetric.Quantity)]
    public async Task Detail_IncreaseOnAFutureWeek_NeitherAsksNorStores(DisplayMetric displayMetric)
    {
        await StartWith(Period.Week, largeInPeriods: true, displayMetric: displayMetric);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();
        await Click(cut, "Next year");

        await Cells(cut)[9].ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.Empty);
            Assert.That(cut.FindAll("[role='dialog']"), Is.Empty);
            Assert.That(_changes, Is.Zero);
        });
    }

    // Ordered by start, and two with the same start in the order they were added.
    [Test]
    public async Task Detail_TimeList_IsOrderedByStartAndDeletesTheEntryOfItsRow()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, DisplayMetric.Quantity, stored:
        [
            Entry(_week10.AddDays(5).AddHours(9), quantity: 1),
            Entry(_week10.AddHours(9), quantity: 2),
            Entry(_week10.AddDays(2).AddHours(9), quantity: 3),
            Entry(_week10.AddDays(1).AddHours(10), quantity: 4),
            Entry(_week10.AddDays(1).AddHours(10), quantity: 5)
        ]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        List<string> quantities = [.. cut.FindAll("input[aria-label='Quantity']").Select(x => x.GetAttribute("value")!)];
        List<string> dates = Dates(cut);

        await cut.FindAll("button[aria-label='Delete']")[2].ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(quantities, Is.EqualTo(new[] { "2", "4", "5", "3", "1" }));
            Assert.That(dates, Is.EqualTo(new[] { "2025-03-03", "2025-03-04", "2025-03-04", "2025-03-05", "2025-03-08" }));
            Assert.That((await Stored()).Select(x => x.Quantity).Order(), Is.EqualTo(new[] { 1.0, 2.0, 3.0, 4.0 }));
        });
    }

    [Test]
    public async Task Detail_WithoutTheTimeList_CountsARunningEntry()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, displayTimeList: false, stored:
        [
            new TimeModel { StartedAt = _week10.AddDays(1).AddHours(8), CompletedAt = null, Quantity = 1 },
            Entry(_week10.AddDays(2).AddHours(8))
        ]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        Assert.Multiple(() =>
        {
            Assert.That(Count(cut), Is.EqualTo("2"));
            Assert.That(cut.FindAll("input[aria-label='From']"), Is.Empty);
            Assert.That(cut.FindAll("input[aria-label='Date']"), Is.Empty);
        });
    }

    // An entry across midnight keeps its length, and a running entry stays open.
    [Test]
    public async Task Detail_DateChangedInThePeriod_MovesTheWholeEntry()
    {
        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, stored:
        [
            Entry(_week10.AddDays(2).AddHours(23).AddMinutes(30), _week10.AddDays(3).AddMinutes(30)),
            new TimeModel { StartedAt = _week10.AddDays(3).AddHours(8), CompletedAt = null, Quantity = 1 }
        ]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        cut.FindAll("input[aria-label='Date']")[0].Change("2025-03-03");
        List<(DateTime, DateTime?, double)> first = await Stored();

        cut.FindAll("input[aria-label='Date']")[0].Change("2025-03-09");
        List<(DateTime, DateTime?, double)> last = await Stored();

        cut.FindAll("input[aria-label='Date']")[0].Change("2025-03-07");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(first[0], Is.EqualTo((new DateTime(2025, 3, 3, 23, 30, 0), (DateTime?)new DateTime(2025, 3, 4, 0, 30, 0), 1.0)));
            Assert.That(last[0], Is.EqualTo((new DateTime(2025, 3, 9, 23, 30, 0), (DateTime?)new DateTime(2025, 3, 10, 0, 30, 0), 1.0)));
            Assert.That(await Stored(), Is.EquivalentTo(new[]
            {
                (new DateTime(2025, 3, 9, 23, 30, 0), (DateTime?)new DateTime(2025, 3, 10, 0, 30, 0), 1.0),
                (new DateTime(2025, 3, 7, 8, 0, 0), (DateTime?)null, 1.0)
            }));
            Assert.That(Dates(cut), Is.EqualTo(new[] { "2025-03-07", "2025-03-09" }));
            Assert.That(_changes, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task Detail_NewestEntryMovedBack_MovesTheLastTimeDoneBack()
    {
        DateTime saturday = _week10.AddDays(5).AddHours(12);
        DateTime tuesday = _week10.AddDays(1).AddHours(12);

        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, stored: [Entry(tuesday), Entry(saturday)]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        cut.FindAll("input[aria-label='Date']")[1].Change("2025-03-03");

        Assert.That((await _app.Store.GetHabit(_habit.Id))!.LastTimeDoneAt, Is.EqualTo(tuesday));
    }

    [Test]
    public async Task Detail_DateInAnotherPeriod_MovesTheEntryThere()
    {
        DateTime wednesday = _week10.AddDays(2).AddHours(12);

        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, stored: [Entry(wednesday)]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        cut.Find("input[aria-label='Date']").Change("2025-03-12");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (wednesday.AddDays(7), (DateTime?)wednesday.AddDays(7), 1.0) }));
            Assert.That(Count(cut), Is.EqualTo("0"));
            Assert.That(Dates(cut), Is.Empty);
            Assert.That(CellNamed(cut, NameOfPeriod(Period.Week, _week10.AddDays(7))).GetAttribute("aria-label"), Does.EndWith("— 1 times done"));
        });
    }

    [Test]
    public async Task Detail_EmptyDateOrADateAfterToday_StoresNothing()
    {
        DateTime wednesday = _week10.AddDays(2).AddHours(12);

        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, stored: [Entry(wednesday)]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        cut.Find("input[aria-label='Date']").Change("");
        cut.Find("input[aria-label='Date']").Change(DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (wednesday, (DateTime?)wednesday, 1.0) }));
            Assert.That(Dates(cut), Is.EqualTo(new[] { "2025-03-05" }));
            Assert.That(_changes, Is.Zero);
        });
    }

    [Test]
    public async Task Detail_FromAndTo_KeepTheDateOfTheirEntry()
    {
        DateTime thursday = _week10.AddDays(3);

        IRenderedComponent<CalendarComponent> cut = await DetailOf(Period.Week, 2025, stored: [Entry(thursday.AddHours(9), thursday.AddHours(10))]);

        await CellNamed(cut, NameOfPeriod(Period.Week, _week10)).ClickAsync(new MouseEventArgs());

        cut.Find("input[aria-label='From']").Change("08:30");
        cut.Find("input[aria-label='to']").Change("11:00");

        Assert.That(await Stored(), Is.EqualTo(new[] { (thursday.AddHours(8).AddMinutes(30), (DateTime?)thursday.AddHours(11), 1.0) }));
    }

    [Test]
    public async Task Detail_DayGrid_HasNoDateInput()
    {
        await StartWith(Period.Week, largeInPeriods: false);

        IRenderedComponent<CalendarComponent> cut = RenderDetail(displayTimeList: true);

        await cut.Find("button.border-primary-subtle").ClickAsync(new MouseEventArgs());
        await Click(cut, "Increase");

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("input[aria-label='From']"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("input[aria-label='Date']"), Is.Empty);
        });
    }

    // --- References ---

    private async Task<string?> PressAndReadTheFocusedReference(IRenderedComponent<CalendarComponent> cut, string key)
    {
        ElementReference focused = default;
        _app.JsInterop.FocusElement(Arg.Do<ElementReference>(x => focused = x)).Returns(ValueTask.CompletedTask);

        await Press(cut, key);

        return focused.Id;
    }

    // Walks the row to its end and back: every cell has a reference of its own, and the same one on the way back.
    private async Task CheckTheReferencesOfTheRow(IRenderedComponent<CalendarComponent> cut, int length)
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

    // A strip of seven days and one of seven weeks have the same shape, and each cell keeps a reference of its own through the change.
    [Test]
    public async Task Strip_UnitChangedWhileShown_FocusesTheCellsOfTheNewUnit()
    {
        await StartWith(Period.Week, smallInPeriods: false);

        IRenderedComponent<CalendarComponent> cut = RenderStrip();

        await CheckTheReferencesOfTheRow(cut, 7);

        foreach (Action change in new Action[]
        {
            () => _app.ClientState.Settings.ShowSmallCalendarInRepeatPeriod = true,
            () => _habit.RepeatPeriod = Period.Month,
            () => _habit.RepeatPeriod = Period.Year,
            () => _app.ClientState.Settings.ShowSmallCalendarInRepeatPeriod = false
        })
        {
            change();
            cut.Render();

            await CheckTheReferencesOfTheRow(cut, 7);
        }

        await _app.JsInterop.Received(1).PreventScrollKeys(Arg.Any<ElementReference>());
    }

    // From the 6 rows of a month to the 8 rows of a year of weeks the rows of 7 stay, and the cells are created again because a day cell is not a period cell.
    [Test]
    public async Task Detail_UnitChangedWhileShown_FocusesTheCellsOfTheNewUnit()
    {
        await StartWith(Period.Week, largeInPeriods: false);

        IRenderedComponent<CalendarComponent> cut = RenderDetail();

        await CheckTheReferencesOfTheRow(cut, 7);

        foreach ((Action Change, int Length) step in new (Action, int)[]
        {
            (() => _app.ClientState.Settings.ShowLargeCalendarInRepeatPeriod = true, 7),
            (() => _habit.RepeatPeriod = Period.Month, 4),
            (() => _habit.RepeatPeriod = Period.Year, 4),
            (() => _habit.RepeatPeriod = Period.Week, 7),
            (() => _app.ClientState.Settings.ShowLargeCalendarInRepeatPeriod = false, 7)
        })
        {
            step.Change();
            cut.Render();

            await CheckTheReferencesOfTheRow(cut, step.Length);
        }

        await _app.JsInterop.Received(1).PreventScrollKeys(Arg.Any<ElementReference>());
    }
}
