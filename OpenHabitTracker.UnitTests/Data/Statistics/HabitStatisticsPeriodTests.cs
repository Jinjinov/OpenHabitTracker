using System.Globalization;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Data.Statistics;

namespace OpenHabitTracker.UnitTests.Data.Statistics;

// The arithmetic of a calendar drawn in weeks, months and years. 2026-11-23 is a Monday.
[TestFixture]
[SetCulture("en-US")]
public class HabitStatisticsPeriodTests
{
    private static DateTime D(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) => new(year, month, day, hour, minute, second);

    private static HabitModel Habit(Period period, DisplayMetric metric = DisplayMetric.Repetitions, int count = 1, int interval = 1,
        TimeOnly? duration = null, double targetQuantity = 1, Weekdays weekdays = Weekdays.None, int monthDays = 0, params TimeModel[] times)
    {
        HabitModel habit = new()
        {
            Id = 1,
            Title = "Test",
            RepeatCount = count,
            RepeatInterval = interval,
            RepeatPeriod = period,
            RepeatWeekdays = weekdays,
            RepeatMonthDays = monthDays,
            DisplayMetric = metric,
            Duration = duration,
            TargetQuantity = targetQuantity,
            CreatedAt = D(2020, 1, 6),
            TimesDone = times.ToList()
        };

        habit.RefreshTimesDoneByDay();

        return habit;
    }

    private static TimeModel Done(DateTime startedAt, DateTime? completedAt = null, double quantity = 1) =>
        new() { HabitId = 1, StartedAt = startedAt, CompletedAt = completedAt ?? startedAt, Quantity = quantity };

    private static TimeModel Running(DateTime startedAt) => new() { HabitId = 1, StartedAt = startedAt, CompletedAt = null, Quantity = 1 };

    private static (string Background, string Label, int Count, double Quantity, TimeSpan TotalTime) Values(DayStatus status) =>
        (status.Background, status.Label, status.Count, status.Quantity, status.TotalTime);

    private const string Success = "bg-success-subtle";
    private const string Warning = "bg-warning-subtle";
    private const string Empty = "bg-body-tertiary";

    // --- GetStatisticsPeriod and AddPeriods ---

    [TestCase(Period.Day, StatisticsPeriod.Day)]
    [TestCase(Period.Week, StatisticsPeriod.Week)]
    [TestCase(Period.Month, StatisticsPeriod.Month)]
    [TestCase(Period.Year, StatisticsPeriod.Year)]
    public void GetStatisticsPeriod_IsTheSamePeriod(Period unit, StatisticsPeriod expected)
    {
        Assert.That(HabitStatistics.GetStatisticsPeriod(unit), Is.EqualTo(expected));
    }

    [Test]
    public void GetStatisticsPeriod_UndefinedPeriod_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HabitStatistics.GetStatisticsPeriod((Period)9));
    }

    [TestCase(Period.Day, 2026, 3, 4, 0, 2026, 3, 4)]
    [TestCase(Period.Day, 2026, 3, 4, 1, 2026, 3, 5)]
    [TestCase(Period.Day, 2026, 3, 4, -1, 2026, 3, 3)]
    [TestCase(Period.Day, 2026, 3, 4, 60, 2026, 5, 3)]
    [TestCase(Period.Week, 2026, 12, 28, 0, 2026, 12, 28)]
    [TestCase(Period.Week, 2026, 12, 28, 1, 2027, 1, 4)]
    [TestCase(Period.Week, 2026, 12, 28, -1, 2026, 12, 21)]
    [TestCase(Period.Week, 2026, 12, 28, 60, 2028, 2, 21)]
    [TestCase(Period.Month, 2026, 1, 1, 0, 2026, 1, 1)]
    [TestCase(Period.Month, 2026, 1, 1, 1, 2026, 2, 1)]
    [TestCase(Period.Month, 2026, 1, 1, -1, 2025, 12, 1)]
    [TestCase(Period.Month, 2026, 1, 1, 60, 2031, 1, 1)]
    [TestCase(Period.Year, 2024, 1, 1, 0, 2024, 1, 1)]
    [TestCase(Period.Year, 2024, 1, 1, 1, 2025, 1, 1)]
    [TestCase(Period.Year, 2024, 1, 1, -1, 2023, 1, 1)]
    [TestCase(Period.Year, 2024, 1, 1, 60, 2084, 1, 1)]
    public void AddPeriods_MovesTheStartByThatManyPeriods(Period unit, int year, int month, int day, int count, int resultYear, int resultMonth, int resultDay)
    {
        Assert.That(HabitStatistics.AddPeriods(D(year, month, day), unit, count), Is.EqualTo(D(resultYear, resultMonth, resultDay)));
    }

    [Test]
    public void AddPeriods_UndefinedPeriod_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HabitStatistics.AddPeriods(D(2026, 1, 1), (Period)9, 1));
    }

    // --- Week numbers ---

    [Test]
    public void GetWeekNumber_MondayWeeks_AreTheIsoWeeksOfEveryDayFrom2020To2039()
    {
        List<string> mismatches = [];

        for (DateTime day = D(2020, 1, 1); day < D(2040, 1, 1); day = day.AddDays(1))
        {
            DateTime weekStart = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

            int number = HabitStatistics.GetWeekNumber(weekStart, DayOfWeek.Monday);
            int year = HabitStatistics.GetPeriodYear(Period.Week, weekStart);

            if (number != ISOWeek.GetWeekOfYear(day) || year != ISOWeek.GetYear(day))
                mismatches.Add($"{day:yyyy-MM-dd}: W{number} of {year}");
        }

        Assert.That(mismatches, Is.Empty);
    }

    private static IEnumerable<DayOfWeek> WeekStarts() => Enum.GetValues<DayOfWeek>();

    [TestCaseSource(nameof(WeekStarts))]
    public void GetFirstWeekStart_EveryYearFrom2000To2050_HoldsJanuaryFourAndNumbersItsWeeksWithoutAGap(DayOfWeek firstDayOfWeek)
    {
        List<string> errors = [];

        for (int year = 2000; year <= 2050; year++)
        {
            DateTime first = HabitStatistics.GetFirstWeekStart(year, firstDayOfWeek);
            DateTime next = HabitStatistics.GetFirstWeekStart(year + 1, firstDayOfWeek);

            if (first.DayOfWeek != firstDayOfWeek || first > D(year, 1, 4) || first.AddDays(7) <= D(year, 1, 4) || first.TimeOfDay != TimeSpan.Zero)
                errors.Add($"{year}: week 1 starts {first:yyyy-MM-dd}");

            int expected = 1;

            for (DateTime week = first; week < next; week = week.AddDays(7), expected++)
            {
                if (HabitStatistics.GetWeekNumber(week, firstDayOfWeek) != expected || HabitStatistics.GetPeriodYear(Period.Week, week) != year)
                    errors.Add($"{year}: {week:yyyy-MM-dd} is W{HabitStatistics.GetWeekNumber(week, firstDayOfWeek)} of {HabitStatistics.GetPeriodYear(Period.Week, week)}, not W{expected}");
            }

            int weeks = expected - 1;

            if (weeks is not (52 or 53))
                errors.Add($"{year}: {weeks} weeks");
        }

        Assert.That(errors, Is.Empty);
    }

    private static readonly object[] _namedWeeks =
    [
        new object[] { DayOfWeek.Monday, 2025, 12, 29, 1, 2026 },
        new object[] { DayOfWeek.Monday, 2026, 12, 28, 53, 2026 },
        new object[] { DayOfWeek.Monday, 2020, 12, 28, 53, 2020 },
        new object[] { DayOfWeek.Sunday, 2025, 12, 28, 53, 2025 },
        new object[] { DayOfWeek.Sunday, 2026, 12, 27, 52, 2026 },
        new object[] { DayOfWeek.Saturday, 2024, 12, 28, 53, 2024 },
        new object[] { DayOfWeek.Saturday, 2021, 1, 2, 1, 2021 }
    ];

    [TestCaseSource(nameof(_namedWeeks))]
    public void GetWeekNumber_NamedWeek_HasItsNumberAndYear(DayOfWeek firstDayOfWeek, int year, int month, int day, int number, int weekYear)
    {
        Assert.That((HabitStatistics.GetWeekNumber(D(year, month, day), firstDayOfWeek), HabitStatistics.GetPeriodYear(Period.Week, D(year, month, day))), Is.EqualTo((number, weekYear)));
    }

    // fa-IR formats with the Persian calendar, and the numbers must not follow it.
    [TestCase("en-US")]
    [TestCase("de-DE")]
    [TestCase("fa-IR")]
    public void GetWeekNumber_InAnyCulture_IsTheSame(string culture)
    {
        CultureInfo saved = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            Assert.Multiple(() =>
            {
                foreach (object[] week in _namedWeeks)
                {
                    DateTime start = D((int)week[1], (int)week[2], (int)week[3]);

                    Assert.That(HabitStatistics.GetWeekNumber(start, (DayOfWeek)week[0]), Is.EqualTo(week[4]), $"{start:yyyy-MM-dd}");
                    Assert.That(HabitStatistics.GetPeriodYear(Period.Week, start), Is.EqualTo(week[5]), $"{start:yyyy-MM-dd}");
                }
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestCase(Period.Day, 2026, 12, 31, 2026)]
    [TestCase(Period.Month, 2026, 1, 1, 2026)]
    [TestCase(Period.Month, 2026, 12, 1, 2026)]
    [TestCase(Period.Year, 2026, 1, 1, 2026)]
    [TestCase(Period.Week, 2025, 12, 29, 2026)]
    [TestCase(Period.Week, 2026, 12, 28, 2026)]
    [TestCase(Period.Week, 2027, 12, 27, 2027)]
    public void GetPeriodYear_IsTheYearThePeriodBelongsTo(Period unit, int year, int month, int day, int expected)
    {
        Assert.That(HabitStatistics.GetPeriodYear(unit, D(year, month, day)), Is.EqualTo(expected));
    }

    // --- GetCompletionTime ---

    // A period, the one before it and the one after it, with the first and the last tick of the period as now.
    private static readonly object[] _periods =
    [
        new object[] { Period.Day, D(2026, 3, 3), D(2026, 3, 4), D(2026, 3, 5), D(2026, 3, 3, 12) },
        new object[] { Period.Week, D(2026, 11, 16), D(2026, 11, 23), D(2026, 11, 30), D(2026, 11, 19, 12) },
        new object[] { Period.Month, D(2026, 1, 1), D(2026, 2, 1), D(2026, 3, 1), D(2026, 1, 15, 12) },
        new object[] { Period.Year, D(2025, 1, 1), D(2026, 1, 1), D(2027, 1, 1), D(2025, 7, 1, 12) }
    ];

    private static IEnumerable<DateTime> NowsIn(DateTime start, DateTime next) => [start, start.AddHours(15).AddMinutes(20).AddSeconds(31).AddTicks(1234567), next.AddTicks(-1)];

    [TestCaseSource(nameof(_periods))]
    public void GetCompletionTime_ThePeriodOfNow_IsNowToTheTick(Period unit, DateTime previous, DateTime current, DateTime next, DateTime previousMiddle)
    {
        Assert.Multiple(() =>
        {
            foreach (DateTime now in NowsIn(current, next))
            {
                Assert.That(HabitStatistics.GetCompletionTime(unit, current, null, now), Is.EqualTo(now), $"{now:O}");
                Assert.That(HabitStatistics.GetCompletionTime(unit, current, new TimeOnly(18, 0), now), Is.EqualTo(now), $"{now:O}, planned");
            }
        });
    }

    [TestCaseSource(nameof(_periods))]
    public void GetCompletionTime_ThePeriodBefore_IsItsMiddleDayAtMidday(Period unit, DateTime previous, DateTime current, DateTime next, DateTime previousMiddle)
    {
        Assert.Multiple(() =>
        {
            foreach (DateTime now in NowsIn(current, next))
                Assert.That(HabitStatistics.GetCompletionTime(unit, previous, null, now), Is.EqualTo(previousMiddle), $"{now:O}");
        });
    }

    [TestCaseSource(nameof(_periods))]
    public void GetCompletionTime_TheNextPeriod_IsNull(Period unit, DateTime previous, DateTime current, DateTime next, DateTime previousMiddle)
    {
        Assert.Multiple(() =>
        {
            foreach (DateTime now in NowsIn(current, next))
                Assert.That(HabitStatistics.GetCompletionTime(unit, next, null, now), Is.Null, $"{now:O}");
        });
    }

    [TestCase(Period.Week, 2019, 7, 1, 2019, 7, 4)]
    [TestCase(Period.Month, 2019, 7, 1, 2019, 7, 15)]
    [TestCase(Period.Year, 2019, 1, 1, 2019, 7, 1)]
    public void GetCompletionTime_PeriodYearsAgo_IsItsMiddleDayAtMidday(Period unit, int year, int month, int day, int middleYear, int middleMonth, int middleDay)
    {
        Assert.That(HabitStatistics.GetCompletionTime(unit, D(year, month, day), null, D(2026, 11, 25, 9)), Is.EqualTo(D(middleYear, middleMonth, middleDay, 12)));
    }

    // The fourth day of a week is the one that decides its number.
    [TestCase(2026, 11, 22, 2026, 11, 25)]
    [TestCase(2026, 11, 23, 2026, 11, 26)]
    [TestCase(2026, 11, 21, 2026, 11, 24)]
    [TestCase(2025, 12, 29, 2026, 1, 1)]
    public void GetCompletionTime_PastWeek_IsItsFourthDay(int year, int month, int day, int middleYear, int middleMonth, int middleDay)
    {
        Assert.That(HabitStatistics.GetCompletionTime(Period.Week, D(year, month, day), null, D(2027, 6, 1)), Is.EqualTo(D(middleYear, middleMonth, middleDay, 12)));
    }

    [TestCase(2026)]
    [TestCase(2028)]
    public void GetCompletionTime_PastFebruary_IsThe15th(int year)
    {
        Assert.That(HabitStatistics.GetCompletionTime(Period.Month, D(year, 2, 1), null, D(2029, 1, 1)), Is.EqualTo(D(year, 2, 15, 12)));
    }

    [TestCase(Period.Week, 2026, 11, 16, 2026, 11, 19, 18, 30)]
    [TestCase(Period.Week, 2026, 11, 16, 2026, 11, 19, 0, 0)]
    [TestCase(Period.Week, 2025, 12, 29, 2026, 1, 1, 23, 59)]
    [TestCase(Period.Month, 2026, 10, 1, 2026, 10, 15, 18, 30)]
    [TestCase(Period.Month, 2026, 10, 1, 2026, 10, 15, 0, 0)]
    [TestCase(Period.Year, 2025, 1, 1, 2025, 7, 1, 18, 30)]
    [TestCase(Period.Year, 2025, 1, 1, 2025, 7, 1, 23, 59)]
    public void GetCompletionTime_PastPeriodOfAHabitWithAPlannedTime_IsThePlannedTimeOnItsMiddleDay(Period unit, int year, int month, int day, int middleYear, int middleMonth, int middleDay, int hour, int minute)
    {
        Assert.That(HabitStatistics.GetCompletionTime(unit, D(year, month, day), new TimeOnly(hour, minute), D(2026, 11, 25, 9)), Is.EqualTo(D(middleYear, middleMonth, middleDay, hour, minute)));
    }

    [TestCaseSource(nameof(_periods))]
    public void GetCompletionTime_ThePeriodOfNowOfAHabitWithAPlannedTimeLaterThanNow_IsNow(Period unit, DateTime previous, DateTime current, DateTime next, DateTime previousMiddle)
    {
        Assert.That(HabitStatistics.GetCompletionTime(unit, current, new TimeOnly(23, 59), current.AddHours(1)), Is.EqualTo(current.AddHours(1)));
    }

    [Test]
    public void GetCompletionTime_UndefinedPeriod_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HabitStatistics.GetCompletionTime((Period)9, D(2020, 1, 1), null, D(2026, 1, 1)));
    }

    // --- AsksForTime ---

    [TestCaseSource(nameof(_periods))]
    public void AsksForTime_ForEachValue_AsksOnlyWhereTheValueSays(Period unit, DateTime previous, DateTime current, DateTime next, DateTime previousMiddle)
    {
        Assert.Multiple(() =>
        {
            foreach (DateTime now in NowsIn(current, next))
            {
                Assert.That(new[] { previous, current, next }.Select(start => HabitStatistics.AsksForTime(CompletionTimePrompt.Never, unit, start, now)), Is.EqualTo(new[] { false, false, false }), $"never, {now:O}");
                Assert.That(new[] { previous, current, next }.Select(start => HabitStatistics.AsksForTime(CompletionTimePrompt.PastDays, unit, start, now)), Is.EqualTo(new[] { true, false, false }), $"past days, {now:O}");
                Assert.That(new[] { previous, current, next }.Select(start => HabitStatistics.AsksForTime(CompletionTimePrompt.Always, unit, start, now)), Is.EqualTo(new[] { true, true, true }), $"always, {now:O}");
            }
        });
    }

    // --- GetChosenTime ---

    // Now is 15:20:31 and some ticks on Wednesday 2026-11-25.
    private static readonly DateTime _now = D(2026, 11, 25, 15, 20, 31).AddTicks(1234567);

    private static readonly object[] _pastPeriods =
    [
        new object[] { Period.Week, D(2026, 11, 16), D(2026, 11, 22) },
        new object[] { Period.Month, D(2026, 10, 1), D(2026, 10, 31) },
        new object[] { Period.Year, D(2025, 1, 1), D(2025, 12, 31) }
    ];

    [TestCaseSource(nameof(_pastPeriods))]
    public void GetChosenTime_DayOfThePeriod_IsThatDayAndTime(Period unit, DateTime first, DateTime last)
    {
        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetChosenTime(unit, first, first, new TimeOnly(0, 0), _now), Is.EqualTo(first));
            Assert.That(HabitStatistics.GetChosenTime(unit, first, first.AddDays(1), new TimeOnly(9, 15), _now), Is.EqualTo(first.AddDays(1).AddHours(9).AddMinutes(15)));
            Assert.That(HabitStatistics.GetChosenTime(unit, first, last, new TimeOnly(23, 59), _now), Is.EqualTo(last.AddHours(23).AddMinutes(59)));
            Assert.That(HabitStatistics.GetChosenTime(unit, first, last.AddHours(7), new TimeOnly(8, 0), _now), Is.EqualTo(last.AddHours(8)), "a day with a time of day");
        });
    }

    [TestCaseSource(nameof(_pastPeriods))]
    public void GetChosenTime_DayOutsideThePeriod_IsNull(Period unit, DateTime first, DateTime last)
    {
        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetChosenTime(unit, first, first.AddDays(-1), new TimeOnly(23, 59), _now), Is.Null);
            Assert.That(HabitStatistics.GetChosenTime(unit, first, last.AddDays(1), new TimeOnly(0, 0), _now), Is.Null);
        });
    }

    [TestCaseSource(nameof(_pastPeriods))]
    public void GetChosenTime_EmptyDayOrTime_IsNull(Period unit, DateTime first, DateTime last)
    {
        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetChosenTime(unit, first, null, new TimeOnly(9, 0), _now), Is.Null);
            Assert.That(HabitStatistics.GetChosenTime(unit, first, first, null, _now), Is.Null);
            Assert.That(HabitStatistics.GetChosenTime(unit, first, null, null, _now), Is.Null);
        });
    }

    [TestCase(Period.Week, 2026, 11, 23)]
    [TestCase(Period.Month, 2026, 11, 1)]
    [TestCase(Period.Year, 2026, 1, 1)]
    public void GetChosenTime_CurrentPeriod_RecordsNothingLaterThanNow(Period unit, int year, int month, int day)
    {
        DateTime start = D(year, month, day);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetChosenTime(unit, start, D(2026, 11, 25), new TimeOnly(15, 20), _now), Is.EqualTo(D(2026, 11, 25, 15, 20)));
            Assert.That(HabitStatistics.GetChosenTime(unit, start, D(2026, 11, 25), new TimeOnly(15, 21), _now), Is.Null);
            Assert.That(HabitStatistics.GetChosenTime(unit, start, D(2026, 11, 26), new TimeOnly(0, 0), _now), Is.Null);
            Assert.That(HabitStatistics.GetChosenTime(unit, start, D(2026, 11, 24), new TimeOnly(23, 59), _now), Is.EqualTo(D(2026, 11, 24, 23, 59)));
        });
    }

    // --- GetPeriodStatus ---

    private static IEnumerable<DisplayMetric> Metrics() => Enum.GetValues<DisplayMetric>();

    [TestCaseSource(nameof(Metrics))]
    public void GetPeriodStatus_Day_IsTheStatusOfTheDay(DisplayMetric metric)
    {
        HabitModel habit = Habit(Period.Day, metric, count: 2, duration: new TimeOnly(0, 30), targetQuantity: 5, times:
        [
            Done(D(2026, 3, 2, 8), D(2026, 3, 2, 8, 20), quantity: 3),
            Done(D(2026, 3, 2, 9), D(2026, 3, 2, 9, 15), quantity: 2.5),
            Done(D(2026, 3, 3, 8), D(2026, 3, 3, 8, 10), quantity: 1)
        ]);

        Assert.Multiple(() =>
        {
            foreach (DateTime day in new[] { D(2026, 3, 1), D(2026, 3, 2), D(2026, 3, 3), D(2026, 3, 3, 17) })
                Assert.That(Values(HabitStatistics.GetPeriodStatus(habit, Period.Day, day, DayOfWeek.Monday)), Is.EqualTo(Values(HabitStatistics.GetDayStatus(habit, day, DayOfWeek.Monday))), $"{day:O}");
        });
    }

    private static readonly object[] _boundaries =
    [
        new object[] { Period.Week, D(2026, 11, 23) },
        new object[] { Period.Week, D(2026, 12, 28) },
        new object[] { Period.Month, D(2028, 2, 1) },
        new object[] { Period.Month, D(2026, 12, 1) },
        new object[] { Period.Year, D(2026, 1, 1) }
    ];

    [TestCaseSource(nameof(_boundaries))]
    public void GetPeriodStatus_CountsTheEntriesFromTheFirstToTheLastSecondOfThePeriod(Period unit, DateTime start)
    {
        DateTime next = HabitStatistics.AddPeriods(start, unit, 1);

        HabitModel habit = Habit(unit, count: 5, times: [Done(start.AddSeconds(-1)), Done(start), Done(next.AddSeconds(-1)), Done(next)]);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetPeriodStatus(habit, unit, start, DayOfWeek.Monday).Count, Is.EqualTo(2));
            Assert.That(HabitStatistics.GetPeriodStatus(habit, unit, start, DayOfWeek.Monday).Label, Is.EqualTo("2x"));
            Assert.That(HabitStatistics.GetPeriodStatus(habit, unit, HabitStatistics.AddPeriods(start, unit, -1), DayOfWeek.Monday).Count, Is.EqualTo(1));
            Assert.That(HabitStatistics.GetPeriodStatus(habit, unit, next, DayOfWeek.Monday).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public void GetPeriodStatus_February29_CountsInFebruary()
    {
        HabitModel habit = Habit(Period.Month, times: [Done(D(2028, 2, 29, 23, 59, 59))]);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetPeriodStatus(habit, Period.Month, D(2028, 2, 1), DayOfWeek.Monday).Count, Is.EqualTo(1));
            Assert.That(HabitStatistics.GetPeriodStatus(habit, Period.Month, D(2028, 3, 1), DayOfWeek.Monday).Count, Is.EqualTo(0));
        });
    }

    // An entry belongs to the day it started on, as in the day cells.
    [TestCase(Period.Week, 2026, 11, 23)]
    [TestCase(Period.Month, 2026, 11, 1)]
    [TestCase(Period.Year, 2026, 1, 1)]
    public void GetPeriodStatus_EntryOverTheEndOfThePeriod_CountsInItsOwnPeriodAlone(Period unit, int year, int month, int day)
    {
        DateTime next = HabitStatistics.AddPeriods(D(year, month, day), unit, 1);

        HabitModel habit = Habit(unit, DisplayMetric.Time, times: [Done(next.AddMinutes(-30), next.AddMinutes(30))]);

        Assert.Multiple(() =>
        {
            Assert.That(Values(HabitStatistics.GetPeriodStatus(habit, unit, D(year, month, day), DayOfWeek.Monday)), Is.EqualTo((Success, "1:00", 1, 1.0, TimeSpan.FromHours(1))));
            Assert.That(Values(HabitStatistics.GetPeriodStatus(habit, unit, next, DayOfWeek.Monday)), Is.EqualTo((Empty, "", 0, 0.0, TimeSpan.Zero)));
        });
    }

    private static readonly object[] _units = [Period.Week, Period.Month, Period.Year];

    private static DateTime StartOf(Period unit) => unit switch
    {
        Period.Week => D(2026, 11, 23),
        Period.Month => D(2026, 11, 1),
        _ => D(2026, 1, 1)
    };

    [TestCaseSource(nameof(_units))]
    public void GetPeriodStatus_Repetitions_ComparesTheCountWithTheCountOfOnePeriod(Period unit)
    {
        DateTime start = StartOf(unit);

        DayStatus Status(int entries) =>
            HabitStatistics.GetPeriodStatus(Habit(unit, count: 2, times: [.. Enumerable.Range(0, entries).Select(x => Done(start.AddDays(x).AddHours(8), quantity: 1.5))]), unit, start, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(Values(Status(0)), Is.EqualTo((Empty, "", 0, 0.0, TimeSpan.Zero)));
            Assert.That(Values(Status(1)), Is.EqualTo((Warning, "", 1, 1.5, TimeSpan.Zero)));
            Assert.That(Values(Status(2)), Is.EqualTo((Success, "2x", 2, 3.0, TimeSpan.Zero)));
            Assert.That(Values(Status(3)), Is.EqualTo((Success, "3x", 3, 4.5, TimeSpan.Zero)));
        });
    }

    [TestCaseSource(nameof(_units))]
    public void GetPeriodStatus_StoredCountOfZero_AsksForOne(Period unit)
    {
        DateTime start = StartOf(unit);

        Assert.That(HabitStatistics.GetPeriodStatus(Habit(unit, count: 0, times: [Done(start.AddHours(8))]), unit, start, DayOfWeek.Monday).Background, Is.EqualTo(Success));
    }

    // The cell shows what happened, so a timer that runs is an entry, and it has no time yet.
    [TestCaseSource(nameof(_units))]
    public void GetPeriodStatus_RunningTimerAlone_CountsOneWithNoLabel(Period unit)
    {
        DateTime start = StartOf(unit);

        Assert.Multiple(() =>
        {
            Assert.That(Values(HabitStatistics.GetPeriodStatus(Habit(unit, times: [Running(start.AddHours(8))]), unit, start, DayOfWeek.Monday)), Is.EqualTo((Success, "", 1, 1.0, TimeSpan.Zero)));
            Assert.That(Values(HabitStatistics.GetPeriodStatus(Habit(unit, DisplayMetric.Time, duration: new TimeOnly(0, 30), times: [Running(start.AddHours(8))]), unit, start, DayOfWeek.Monday)), Is.EqualTo((Warning, "", 1, 1.0, TimeSpan.Zero)));
        });
    }

    [Test]
    public void GetPeriodStatus_ThreeEveryTwoWeeks_AsksForOneAndAHalfInAWeek()
    {
        DateTime start = StartOf(Period.Week);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetPeriodStatus(Habit(Period.Week, count: 3, interval: 2, times: [Done(start.AddHours(8))]), Period.Week, start, DayOfWeek.Monday).Background, Is.EqualTo(Warning));
            Assert.That(HabitStatistics.GetPeriodStatus(Habit(Period.Week, count: 3, interval: 2, times: [Done(start.AddHours(8)), Done(start.AddDays(2))]), Period.Week, start, DayOfWeek.Monday).Background, Is.EqualTo(Success));
        });
    }

    [Test]
    public void GetPeriodStatus_OnceEveryThreeMonths_AsksForOneInAMonth()
    {
        DateTime start = StartOf(Period.Month);

        Assert.That(HabitStatistics.GetPeriodStatus(Habit(Period.Month, interval: 3, times: [Done(start.AddDays(4))]), Period.Month, start, DayOfWeek.Monday).Background, Is.EqualTo(Success));
    }

    // The TSV import can store an interval of 0.
    [Test]
    public void GetPeriodStatus_IntervalOfZero_ReadsAsOne()
    {
        DateTime start = StartOf(Period.Week);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetPeriodStatus(Habit(Period.Week, count: 2, interval: 0, times: [Done(start)]), Period.Week, start, DayOfWeek.Monday).Background, Is.EqualTo(Warning));
            Assert.That(HabitStatistics.GetPeriodStatus(Habit(Period.Week, count: 2, interval: 0, times: [Done(start), Done(start.AddDays(1))]), Period.Week, start, DayOfWeek.Monday).Background, Is.EqualTo(Success));
        });
    }

    // A day cell counts the same calendar week as the week cell that holds it.
    [Test]
    public void GetPeriodStatus_TwiceAWeekDoneOnceAWeek_IsAWarningInEveryWeek()
    {
        DateTime[] wednesdays = [D(2026, 11, 4, 8), D(2026, 11, 11, 8), D(2026, 11, 18, 8)];

        HabitModel habit = Habit(Period.Week, count: 2, times: [.. wednesdays.Select(x => Done(x))]);

        Assert.Multiple(() =>
        {
            Assert.That(wednesdays.Select(x => HabitStatistics.GetPeriodStatus(habit, Period.Week, x.Date.AddDays(-2), DayOfWeek.Monday).Background), Is.EqualTo(new[] { Warning, Warning, Warning }));
            Assert.That(wednesdays.Select(x => HabitStatistics.GetDayStatus(habit, x.Date, DayOfWeek.Monday).Background), Is.EqualTo(new[] { Warning, Warning, Warning }));
        });
    }

    [Test]
    public void GetPeriodStatus_Time_ComparesTheTotalWithTheDurationOfOnePeriod()
    {
        DateTime start = StartOf(Period.Week).AddHours(8);

        DayStatus Status(int count, TimeOnly? duration, params TimeSpan[] lengths) =>
            HabitStatistics.GetPeriodStatus(Habit(Period.Week, DisplayMetric.Time, count: count, duration: duration, times: [.. lengths.Select((x, i) => Done(start.AddDays(i), start.AddDays(i) + x))]), Period.Week, StartOf(Period.Week), DayOfWeek.Monday);

        TimeOnly hour = new(1, 0);

        Assert.Multiple(() =>
        {
            Assert.That(Values(Status(1, hour, new TimeSpan(0, 59, 59))), Is.EqualTo((Warning, "0:59", 1, 1.0, new TimeSpan(0, 59, 59))));
            Assert.That(Values(Status(1, hour, TimeSpan.FromHours(1))), Is.EqualTo((Success, "1:00", 1, 1.0, TimeSpan.FromHours(1))));
            Assert.That(Values(Status(1, hour, new TimeSpan(1, 0, 1))), Is.EqualTo((Success, "1:00", 1, 1.0, new TimeSpan(1, 0, 1))));
            Assert.That(Status(2, new TimeOnly(0, 30), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(29)).Background, Is.EqualTo(Warning));
            Assert.That(Status(2, new TimeOnly(0, 30), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30)).Background, Is.EqualTo(Success));
            Assert.That(Values(Status(1, null, TimeSpan.FromSeconds(5))), Is.EqualTo((Success, "", 1, 1.0, TimeSpan.FromSeconds(5))));
        });
    }

    [Test]
    public void GetPeriodStatus_TimeOfAHundredHours_ReadsAsHoursAndMinutes()
    {
        DateTime start = StartOf(Period.Month);

        HabitModel habit = Habit(Period.Month, DisplayMetric.Time, times: [.. Enumerable.Range(0, 5).Select(x => Done(start.AddDays(x), start.AddDays(x).AddHours(20)))]);

        Assert.That(HabitStatistics.GetPeriodStatus(habit, Period.Month, start, DayOfWeek.Monday).Label, Is.EqualTo("100:00"));
    }

    [Test]
    public void GetPeriodStatus_Quantity_ComparesTheSumWithTheTargetOfOnePeriod()
    {
        DateTime start = StartOf(Period.Month);

        DayStatus Status(int count, int interval, double target, params double[] quantities) =>
            HabitStatistics.GetPeriodStatus(Habit(Period.Month, DisplayMetric.Quantity, count: count, interval: interval, targetQuantity: target, times: [.. quantities.Select((x, i) => Done(start.AddDays(i), quantity: x))]), Period.Month, start, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(Values(Status(1, 1, 10, 4, 5)), Is.EqualTo((Warning, "(9)", 2, 9.0, TimeSpan.Zero)));
            Assert.That(Values(Status(1, 1, 10, 4, 6)), Is.EqualTo((Success, "(10)", 2, 10.0, TimeSpan.Zero)));
            Assert.That(Values(Status(1, 1, 10, 11)), Is.EqualTo((Success, "(11)", 1, 11.0, TimeSpan.Zero)));
            Assert.That(Values(Status(3, 1, 0.1, 0.1, 0.1, 0.1)), Is.EqualTo((Success, "(0.3)", 3, 0.3, TimeSpan.Zero)));
            Assert.That(Values(Status(1, 1, 0, 0)), Is.EqualTo((Success, "(0)", 1, 0.0, TimeSpan.Zero)));
            Assert.That(Values(Status(1, 1, 10, 0)), Is.EqualTo((Warning, "(0)", 1, 0.0, TimeSpan.Zero)));
        });
    }

    // A period never asks for less than one completion's worth.
    [Test]
    public void GetPeriodStatus_QuantityOnceEveryTwoWeeks_AsksForTheWholeTargetInAWeek()
    {
        DateTime start = StartOf(Period.Week);

        DayStatus Status(double quantity) =>
            HabitStatistics.GetPeriodStatus(Habit(Period.Week, DisplayMetric.Quantity, interval: 2, targetQuantity: 10, times: [Done(start.AddHours(8), quantity: quantity)]), Period.Week, start, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(Status(5).Background, Is.EqualTo(Warning));
            Assert.That(Status(10).Background, Is.EqualTo(Success));
        });
    }

    [Test]
    public void GetPeriodStatus_ScheduledWeek_AsksForItsScheduledDays()
    {
        Weekdays monWedFri = Weekdays.Monday | Weekdays.Wednesday | Weekdays.Friday;
        DateTime start = StartOf(Period.Week);

        DayStatus Status(int entries) =>
            HabitStatistics.GetPeriodStatus(Habit(Period.Week, weekdays: monWedFri, times: [.. Enumerable.Range(0, entries).Select(x => Done(start.AddDays(x).AddHours(8)))]), Period.Week, start, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(Status(2).Background, Is.EqualTo(Warning));
            Assert.That(Status(3).Background, Is.EqualTo(Success));
        });
    }

    // Every second week from the week of 2020-01-06, 359 weeks before the week of 2026-11-23, which is off.
    [Test]
    public void GetPeriodStatus_ScheduledEverySecondWeek_AsksForOneInTheWeekOff()
    {
        DateTime off = StartOf(Period.Week);
        DateTime on = off.AddDays(7);

        HabitModel Scheduled(params TimeModel[] times) => Habit(Period.Week, interval: 2, weekdays: Weekdays.Monday | Weekdays.Thursday, times: times);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetPeriodStatus(Scheduled(Done(on.AddHours(8))), Period.Week, on, DayOfWeek.Monday).Background, Is.EqualTo(Warning));
            Assert.That(HabitStatistics.GetPeriodStatus(Scheduled(Done(on.AddHours(8)), Done(on.AddDays(3))), Period.Week, on, DayOfWeek.Monday).Background, Is.EqualTo(Success));
            Assert.That(HabitStatistics.GetPeriodStatus(Scheduled(Done(off.AddHours(8))), Period.Week, off, DayOfWeek.Monday).Background, Is.EqualTo(Success));
        });
    }

    [Test]
    public void GetPeriodStatus_ScheduledMonth_AsksForItsScheduledDays()
    {
        DateTime start = StartOf(Period.Month);

        HabitModel Scheduled(params TimeModel[] times) => Habit(Period.Month, monthDays: 1 | (1 << 14), times: times);

        Assert.Multiple(() =>
        {
            Assert.That(HabitStatistics.GetPeriodStatus(Scheduled(Done(start.AddHours(8))), Period.Month, start, DayOfWeek.Monday).Background, Is.EqualTo(Warning));
            Assert.That(HabitStatistics.GetPeriodStatus(Scheduled(Done(start.AddHours(8)), Done(start.AddDays(20))), Period.Month, start, DayOfWeek.Monday).Background, Is.EqualTo(Success));
        });
    }

    [TestCaseSource(nameof(_units))]
    public void GetPeriodStatus_NothingInThePeriod_IsEmpty(Period unit)
    {
        DateTime start = StartOf(unit);
        DateTime next = HabitStatistics.AddPeriods(start, unit, 1);

        HabitModel neighbors = Habit(unit, times: [Done(start.AddTicks(-1)), Done(next)]);
        HabitModel notLoaded = Habit(unit);
        notLoaded.TimesDoneByDay = null;

        Assert.Multiple(() =>
        {
            Assert.That(Values(HabitStatistics.GetPeriodStatus(Habit(unit), unit, start, DayOfWeek.Monday)), Is.EqualTo((Empty, "", 0, 0.0, TimeSpan.Zero)));
            Assert.That(Values(HabitStatistics.GetPeriodStatus(neighbors, unit, start, DayOfWeek.Monday)), Is.EqualTo((Empty, "", 0, 0.0, TimeSpan.Zero)));
            Assert.That(Values(HabitStatistics.GetPeriodStatus(notLoaded, unit, start, DayOfWeek.Monday)), Is.EqualTo((Empty, "", 0, 0.0, TimeSpan.Zero)));
        });
    }
}
