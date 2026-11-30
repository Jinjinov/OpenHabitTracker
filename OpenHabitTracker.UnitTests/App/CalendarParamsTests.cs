using OpenHabitTracker.App;
using OpenHabitTracker.Data;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class CalendarParamsTests
{
    // 2026-03-04 is a Wednesday.
    private static readonly DateTime _wednesday = new(2026, 3, 4, 17, 45, 0);

    [TestCase(DayOfWeek.Monday, 2026, 3, 2)]
    [TestCase(DayOfWeek.Sunday, 2026, 3, 1)]
    [TestCase(DayOfWeek.Saturday, 2026, 2, 28)]
    [TestCase(DayOfWeek.Wednesday, 2026, 3, 4)]
    [TestCase(DayOfWeek.Thursday, 2026, 2, 26)]
    public void GetFirstDayOfWeek_ReturnsTheMidnightOfTheWeekStart(DayOfWeek firstDayOfWeek, int year, int month, int day)
    {
        DateTime result = CalendarParams.GetFirstDayOfWeek(firstDayOfWeek, _wednesday);

        Assert.That(result, Is.EqualTo(new DateTime(year, month, day)));
    }

    [Test]
    public void GetFirstDayOfWeek_AcrossTheYearBoundary_ReturnsTheDayInThePreviousYear()
    {
        // 2027-01-01 is a Friday.
        DateTime result = CalendarParams.GetFirstDayOfWeek(DayOfWeek.Monday, new DateTime(2027, 1, 1));

        Assert.That(result, Is.EqualTo(new DateTime(2026, 12, 28)));
    }

    [Test]
    public void SetCalendarStartByFirstDayOfWeek_StartsOnTheWeekOfTheDayAndShowsItsMonth()
    {
        CalendarParams sut = new();

        sut.SetCalendarStartByFirstDayOfWeek(DayOfWeek.Monday, new DateTime(2026, 3, 1));

        Assert.Multiple(() =>
        {
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(2026, 2, 23)));
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(2026, 3, 1)));
        });
    }

    [TestCase(DayOfWeek.Monday, 2026, 2, 23)]
    [TestCase(DayOfWeek.Sunday, 2026, 3, 1)]
    public void SetCalendarStartByFirstDayOfMonth_StartsOnTheWeekOfTheFirstOfTheMonth(DayOfWeek firstDayOfWeek, int year, int month, int day)
    {
        CalendarParams sut = new();

        sut.SetCalendarStartByFirstDayOfMonth(firstDayOfWeek, new DateTime(2026, 3, 20));

        Assert.Multiple(() =>
        {
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(year, month, day)));
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(2026, 3, 1)));
        });
    }

    [Test]
    public void SetCalendarStartToNextMonth_FromDecember_MovesIntoJanuaryOfTheNextYear()
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByFirstDayOfMonth(DayOfWeek.Monday, new DateTime(2026, 12, 10));

        sut.SetCalendarStartToNextMonth(DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(2027, 1, 1)));
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(2026, 12, 28)));
        });
    }

    [Test]
    public void SetCalendarStartToPreviousMonth_FromJanuary_MovesIntoDecemberOfThePreviousYear()
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByFirstDayOfMonth(DayOfWeek.Sunday, new DateTime(2027, 1, 15));

        sut.SetCalendarStartToPreviousMonth(DayOfWeek.Sunday);

        Assert.Multiple(() =>
        {
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(2026, 12, 1)));
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(2026, 11, 29)));
        });
    }

    [Test]
    public void SetCalendarStartToNextMonth_ThenPrevious_ReturnsToTheSameView()
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByFirstDayOfMonth(DayOfWeek.Monday, new DateTime(2028, 2, 29));
        DateTime start = sut.CalendarStart;
        DateTime month = sut.FirstDayOfMonth;

        sut.SetCalendarStartToNextMonth(DayOfWeek.Monday);
        sut.SetCalendarStartToPreviousMonth(DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(sut.CalendarStart, Is.EqualTo(start));
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(month));
        });
    }

    // A grid that starts in the second half of a month shows mostly the next month.
    [TestCase(2026, 3, 7, 2026, 3, 14, 2026, 3, 1)]
    [TestCase(2026, 3, 8, 2026, 3, 15, 2026, 4, 1)]
    [TestCase(2026, 12, 20, 2026, 12, 27, 2027, 1, 1)]
    public void SetCalendarStartToNextWeek_MovesSevenDaysAndPicksTheMonthMostOfTheGridIsIn(
        int year, int month, int day, int startYear, int startMonth, int startDay, int monthYear, int monthMonth, int monthDay)
    {
        CalendarParams sut = new() { CalendarStart = new DateTime(year, month, day) };

        sut.SetCalendarStartToNextWeek();

        Assert.Multiple(() =>
        {
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(startYear, startMonth, startDay)));
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(monthYear, monthMonth, monthDay)));
        });
    }

    [Test]
    public void SetCalendarStartToPreviousWeek_IntoThePreviousMonth_MovesSevenDaysBack()
    {
        CalendarParams sut = new() { CalendarStart = new DateTime(2026, 3, 2) };

        sut.SetCalendarStartToPreviousWeek();

        Assert.Multiple(() =>
        {
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(2026, 2, 23)));
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(2026, 3, 1)));
        });
    }

    // --- Grids and strips of weeks, months and years ---

    private static (DateTime Start, int Year) State(CalendarParams sut) => (sut.CalendarStart, sut.Year);

    // A week belongs to the year of its fourth day, so the first days of January can open the year before.
    [TestCase(DayOfWeek.Monday, 2026, 1, 1, 2025, 12, 29, 2026)]
    [TestCase(DayOfWeek.Monday, 2027, 1, 1, 2025, 12, 29, 2026)]
    [TestCase(DayOfWeek.Monday, 2026, 6, 15, 2025, 12, 29, 2026)]
    [TestCase(DayOfWeek.Sunday, 2026, 1, 1, 2024, 12, 29, 2025)]
    [TestCase(DayOfWeek.Sunday, 2027, 1, 1, 2026, 1, 4, 2026)]
    [TestCase(DayOfWeek.Sunday, 2026, 6, 15, 2026, 1, 4, 2026)]
    [TestCase(DayOfWeek.Saturday, 2026, 1, 1, 2025, 1, 4, 2025)]
    [TestCase(DayOfWeek.Saturday, 2027, 1, 1, 2026, 1, 3, 2026)]
    [TestCase(DayOfWeek.Saturday, 2026, 6, 15, 2026, 1, 3, 2026)]
    public void SetCalendarStartByYearOf_Weeks_StartsAtWeekOneOfTheWeekNumberingYear(DayOfWeek firstDayOfWeek, int year, int month, int day, int startYear, int startMonth, int startDay, int shownYear)
    {
        CalendarParams sut = new();

        sut.SetCalendarStartByYearOf(Period.Week, firstDayOfWeek, new DateTime(year, month, day, 17, 45, 0));

        Assert.That(State(sut), Is.EqualTo((new DateTime(startYear, startMonth, startDay), shownYear)));
    }

    [TestCase(2026, 1, 1)]
    [TestCase(2026, 12, 31)]
    public void SetCalendarStartByYearOf_Months_StartsAtJanuary(int year, int month, int day)
    {
        CalendarParams sut = new();

        sut.SetCalendarStartByYearOf(Period.Month, DayOfWeek.Monday, new DateTime(year, month, day));

        Assert.That(State(sut), Is.EqualTo((new DateTime(2026, 1, 1), 2026)));
    }

    [Test]
    public void SetCalendarStartByYearOf_Years_EndsAtTheYear()
    {
        CalendarParams sut = new();

        sut.SetCalendarStartByYearOf(Period.Year, DayOfWeek.Monday, new DateTime(2026, 6, 15));

        Assert.That(State(sut), Is.EqualTo((new DateTime(2015, 1, 1), 2026)));
    }

    private static readonly object[] _strips =
    [
        new object[] { Period.Week, 1, new DateTime(2026, 12, 28), 2026 },
        new object[] { Period.Week, 5, new DateTime(2026, 11, 30), 2026 },
        new object[] { Period.Week, 20, new DateTime(2026, 8, 17), 2026 },
        new object[] { Period.Month, 1, new DateTime(2027, 1, 1), 2027 },
        new object[] { Period.Month, 5, new DateTime(2026, 9, 1), 2027 },
        new object[] { Period.Month, 20, new DateTime(2025, 6, 1), 2027 },
        new object[] { Period.Year, 1, new DateTime(2027, 1, 1), 2027 },
        new object[] { Period.Year, 5, new DateTime(2023, 1, 1), 2027 },
        new object[] { Period.Year, 20, new DateTime(2008, 1, 1), 2027 }
    ];

    // The period that holds the day is the Monday week of 2026-12-28, January 2027, or 2027,
    // asked for on its first and on its last day.
    [TestCaseSource(nameof(_strips))]
    public void SetCalendarStartByLastPeriod_EndsAtThePeriodOfTheDay(Period unit, int count, DateTime start, int year)
    {
        (DateTime First, DateTime Last) period = unit switch
        {
            Period.Week => (new DateTime(2026, 12, 28), new DateTime(2027, 1, 3, 23, 59, 59)),
            Period.Month => (new DateTime(2027, 1, 1), new DateTime(2027, 1, 31, 23, 59, 59)),
            _ => (new DateTime(2027, 1, 1), new DateTime(2027, 12, 31, 23, 59, 59))
        };

        CalendarParams first = new();
        CalendarParams last = new();

        first.SetCalendarStartByLastPeriod(unit, DayOfWeek.Monday, period.First, count);
        last.SetCalendarStartByLastPeriod(unit, DayOfWeek.Monday, period.Last, count);

        Assert.Multiple(() =>
        {
            Assert.That(State(first), Is.EqualTo((start, year)));
            Assert.That(State(last), Is.EqualTo((start, year)));
        });
    }

    [TestCase(Period.Week, 7)]
    [TestCase(Period.Month, 4)]
    [TestCase(Period.Year, 4)]
    public void ShiftCalendarByPeriods_ARowAndBack_ReturnsToTheSameGrid(Period unit, int row)
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByYearOf(unit, DayOfWeek.Monday, new DateTime(2026, 6, 15));
        (DateTime, int) before = State(sut);

        bool forward = sut.ShiftCalendarByPeriods(unit, DayOfWeek.Monday, row);
        (DateTime, int) shifted = State(sut);
        bool back = sut.ShiftCalendarByPeriods(unit, DayOfWeek.Monday, -row);

        Assert.Multiple(() =>
        {
            Assert.That((forward, back), Is.EqualTo((true, true)));
            Assert.That(shifted, Is.Not.EqualTo(before));
            Assert.That(State(sut), Is.EqualTo(before));
        });
    }

    // The Monday weeks of 2026 start on 2025-12-29, so week 26 starts on 2026-06-22 and week 27 on 2026-06-29.
    [TestCase(Period.Week, 25, 2026, 6, 22, 2026)]
    [TestCase(Period.Week, 26, 2026, 6, 29, 2027)]
    [TestCase(Period.Month, 5, 2026, 6, 1, 2026)]
    [TestCase(Period.Month, 6, 2026, 7, 1, 2027)]
    [TestCase(Period.Year, 4, 2019, 1, 1, 2030)]
    public void ShiftCalendarByPeriods_FirstCellPastTheMiddleOfItsYear_ShowsTheNextYear(Period unit, int count, int year, int month, int day, int shownYear)
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByYearOf(unit, DayOfWeek.Monday, new DateTime(2026, 6, 15));

        sut.ShiftCalendarByPeriods(unit, DayOfWeek.Monday, count);

        Assert.That(State(sut), Is.EqualTo((new DateTime(year, month, day), shownYear)));
    }

    // 2026 has 53 Monday weeks and 2027 has 52.
    [Test]
    public void ShiftCalendarByPages_Weeks_StartsAtWeekOneOfTheNextOrPreviousYear()
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByYearOf(Period.Week, DayOfWeek.Monday, new DateTime(2026, 6, 15));

        sut.ShiftCalendarByPages(Period.Week, DayOfWeek.Monday, 1);
        (DateTime, int) next = State(sut);

        sut.ShiftCalendarByPages(Period.Week, DayOfWeek.Monday, -1);
        (DateTime, int) back = State(sut);

        sut.ShiftCalendarByPeriods(Period.Week, DayOfWeek.Monday, 7);
        sut.ShiftCalendarByPages(Period.Week, DayOfWeek.Monday, 1);
        (DateTime, int) fromAnEarlyRow = State(sut);

        sut.SetCalendarStartByYearOf(Period.Week, DayOfWeek.Monday, new DateTime(2026, 6, 15));
        sut.ShiftCalendarByPeriods(Period.Week, DayOfWeek.Monday, 28);
        sut.ShiftCalendarByPages(Period.Week, DayOfWeek.Monday, -1);
        (DateTime, int) fromALateRow = State(sut);

        Assert.Multiple(() =>
        {
            Assert.That(next, Is.EqualTo((new DateTime(2027, 1, 4), 2027)));
            Assert.That(back, Is.EqualTo((new DateTime(2025, 12, 29), 2026)));
            Assert.That(fromAnEarlyRow, Is.EqualTo((new DateTime(2027, 1, 4), 2027)));
            Assert.That(fromALateRow, Is.EqualTo((new DateTime(2025, 12, 29), 2026)));
        });
    }

    [Test]
    public void ShiftCalendarByPages_MonthsAndYears_MoveAYearAndTwelveYears()
    {
        CalendarParams months = new();
        months.SetCalendarStartByYearOf(Period.Month, DayOfWeek.Monday, new DateTime(2026, 6, 15));
        months.ShiftCalendarByPeriods(Period.Month, DayOfWeek.Monday, 8);
        months.ShiftCalendarByPages(Period.Month, DayOfWeek.Monday, -1);

        CalendarParams years = new();
        years.SetCalendarStartByYearOf(Period.Year, DayOfWeek.Monday, new DateTime(2026, 6, 15));
        years.ShiftCalendarByPages(Period.Year, DayOfWeek.Monday, 1);

        Assert.Multiple(() =>
        {
            Assert.That(State(months), Is.EqualTo((new DateTime(2026, 1, 1), 2026)));
            Assert.That(State(years), Is.EqualTo((new DateTime(2027, 1, 1), 2038)));
        });
    }

    // 0003-01-04 is a Saturday, so the Monday week 1 of the year 3 starts on 0002-12-30.
    private static readonly object[] _edges =
    [
        new object[] { Period.Week, new DateTime(3, 6, 15), -1, -52 },
        new object[] { Period.Week, new DateTime(9900, 6, 15), 1, 60 },
        new object[] { Period.Month, new DateTime(2, 6, 15), -1, -1 },
        new object[] { Period.Month, new DateTime(9900, 6, 15), 1, 12 },
        new object[] { Period.Year, new DateTime(13, 6, 15), -1, -1 },
        new object[] { Period.Year, new DateTime(9911, 6, 15), 1, 1 }
    ];

    [TestCaseSource(nameof(_edges))]
    public void Shift_PastTheFirstOrTheLastYear_IsRefusedAndChangesNothing(Period unit, DateTime day, int pages, int periods)
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByYearOf(unit, DayOfWeek.Monday, day);
        (DateTime, int) before = State(sut);

        List<bool> moved = [];

        for (int i = 0; i < 3; i++)
        {
            moved.Add(sut.ShiftCalendarByPages(unit, DayOfWeek.Monday, pages));
            moved.Add(sut.ShiftCalendarByPeriods(unit, DayOfWeek.Monday, periods));
        }

        Assert.Multiple(() =>
        {
            Assert.That(moved, Has.All.False);
            Assert.That(State(sut), Is.EqualTo(before));
        });
    }

    [TestCase(-51, 2, 1, 7)]
    public void ShiftCalendarByPeriods_ToTheFirstAllowedYear_Moves(int periods, int year, int month, int day)
    {
        CalendarParams sut = new();
        sut.SetCalendarStartByYearOf(Period.Week, DayOfWeek.Monday, new DateTime(3, 6, 15));

        Assert.Multiple(() =>
        {
            Assert.That(sut.ShiftCalendarByPeriods(Period.Week, DayOfWeek.Monday, periods), Is.True);
            Assert.That(sut.CalendarStart, Is.EqualTo(new DateTime(year, month, day)));
        });
    }

    [Test]
    public void SetCalendarStartByDaysFromToday_StartsThatManyDaysFromTodayAndShowsThisMonth()
    {
        CalendarParams sut = new();

        DateTime before = DateTime.Today;
        sut.SetCalendarStartByDaysFromToday(-6);
        DateTime after = DateTime.Today;

        // the method reads the clock itself, so a run across midnight may resolve against either day
        Assert.Multiple(() =>
        {
            Assert.That(sut.CalendarStart, Is.EqualTo(before.AddDays(-6)).Or.EqualTo(after.AddDays(-6)));
            Assert.That(sut.FirstDayOfMonth, Is.EqualTo(new DateTime(before.Year, before.Month, 1)).Or.EqualTo(new DateTime(after.Year, after.Month, 1)));
        });
    }
}
