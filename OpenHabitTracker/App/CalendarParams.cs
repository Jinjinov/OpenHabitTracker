using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Statistics;

namespace OpenHabitTracker.App;

public class CalendarParams
{
    public DateTime CalendarStart { get; set; }

    public DateTime FirstDayOfMonth { get; set; }

    private static DateTime GetFirstDayOfMonth(DateTime day)
    {
        return new DateTime(day.Year, day.Month, 1);
    }

    public static DateTime GetFirstDayOfWeek(DayOfWeek firstDayOfWeek, DateTime day)
    {
        int diff = -((7 + (day.DayOfWeek - firstDayOfWeek)) % 7);
        return day.AddDays(diff).Date;
    }

    public void SetCalendarStartByDaysFromToday(int days)
    {
        FirstDayOfMonth = GetFirstDayOfMonth(DateTime.Today);
        CalendarStart = DateTime.Today.AddDays(days);
    }

    public void SetCalendarStartByFirstDayOfWeek(DayOfWeek firstDayOfWeek, DateTime day)
    {
        FirstDayOfMonth = GetFirstDayOfMonth(day);
        CalendarStart = GetFirstDayOfWeek(firstDayOfWeek, day);
    }

    public void SetCalendarStartByFirstDayOfMonth(DayOfWeek firstDayOfWeek, DateTime day)
    {
        FirstDayOfMonth = GetFirstDayOfMonth(day);
        CalendarStart = GetFirstDayOfWeek(firstDayOfWeek, FirstDayOfMonth);
    }

    public void SetCalendarStartToNextMonth(DayOfWeek firstDayOfWeek)
    {
        FirstDayOfMonth = FirstDayOfMonth.AddMonths(1);
        CalendarStart = GetFirstDayOfWeek(firstDayOfWeek, FirstDayOfMonth);
    }

    public void SetCalendarStartToPreviousMonth(DayOfWeek firstDayOfWeek)
    {
        FirstDayOfMonth = FirstDayOfMonth.AddMonths(-1);
        CalendarStart = GetFirstDayOfWeek(firstDayOfWeek, FirstDayOfMonth);
    }

    public void ShiftCalendarByDays(int days)
    {
        CalendarStart = CalendarStart.AddDays(days);
        FirstDayOfMonth = GetFirstDayOfMonth(CalendarStart);
        if (CalendarStart.Day > 14)
            FirstDayOfMonth = FirstDayOfMonth.AddMonths(1);
    }

    public void SetCalendarStartToNextWeek()
    {
        ShiftCalendarByDays(7);
    }

    public void SetCalendarStartToPreviousWeek()
    {
        ShiftCalendarByDays(-7);
    }

    // The year a grid of weeks or months shows, or the last year of a grid of years.
    public int Year { get; private set; }

    // A move never puts the first cell outside these years, because DateTime ends at the year 9999
    // and a held PageUp in a grid of years reaches the year 1 within seconds.
    private static readonly DateTime _firstAllowed = new(2, 1, 1);
    private static readonly DateTime _lastAllowed = new(9900, 12, 31);

    // A grid of weeks or months starts at week 1 or January of the year that holds the day,
    // which for a week is its week-numbering year, and a grid of years ends at that year.
    public void SetCalendarStartByYearOf(Period unit, DayOfWeek firstDayOfWeek, DateTime day)
    {
        if (unit == Period.Week)
        {
            int year = HabitStatistics.GetPeriodYear(Period.Week, HabitStatistics.GetBucketStart(day, StatisticsPeriod.Week, firstDayOfWeek));

            CalendarStart = HabitStatistics.GetFirstWeekStart(year, firstDayOfWeek);
            Year = year;
        }
        else if (unit == Period.Month)
        {
            CalendarStart = new DateTime(day.Year, 1, 1);
            Year = day.Year;
        }
        else
        {
            CalendarStart = new DateTime(day.Year - 11, 1, 1);
            Year = day.Year;
        }
    }

    // A strip of count periods ends at the period that holds the day.
    public void SetCalendarStartByLastPeriod(Period unit, DayOfWeek firstDayOfWeek, DateTime day, int count)
    {
        DateTime last = HabitStatistics.GetBucketStart(day, HabitStatistics.GetStatisticsPeriod(unit), firstDayOfWeek);

        CalendarStart = HabitStatistics.AddPeriods(last, unit, 1 - Math.Max(1, count));
        Year = HabitStatistics.GetPeriodYear(unit, last);
    }

    // A row of a grid, or a page of a strip. The shown year is the year of the first cell, or the next one
    // once the first cell is past the middle of its year, the way the month grid shows the next month once
    // it starts after the 14th. False when the move would leave the years a grid can show.
    public bool ShiftCalendarByPeriods(Period unit, DayOfWeek firstDayOfWeek, int count)
    {
        if (TryAddPeriods(CalendarStart, unit, count) is not DateTime start)
            return false;

        CalendarStart = start;

        Year = unit switch
        {
            Period.Week => HabitStatistics.GetPeriodYear(Period.Week, start) + (HabitStatistics.GetWeekNumber(start, firstDayOfWeek) > 26 ? 1 : 0),
            Period.Month => start.Year + (start.Month > 6 ? 1 : 0),
            _ => start.Year + 11
        };

        return true;
    }

    // A page of a grid: a year of weeks or months, starting at its week 1 or January again, or 12 years.
    // False when the move would leave the years a grid can show.
    public bool ShiftCalendarByPages(Period unit, DayOfWeek firstDayOfWeek, int pages)
    {
        if (unit == Period.Year)
        {
            if (TryAddPeriods(CalendarStart, Period.Year, 12L * pages) is not DateTime start)
                return false;

            CalendarStart = start;
            Year = start.Year + 11;

            return true;
        }

        long year = Year + (long)pages;

        if (year < _firstAllowed.Year || year > _lastAllowed.Year)
            return false;

        DateTime first = unit == Period.Week ? HabitStatistics.GetFirstWeekStart((int)year, firstDayOfWeek) : new DateTime((int)year, 1, 1);

        if (first < _firstAllowed)
            return false;

        CalendarStart = first;
        Year = (int)year;

        return true;
    }

    // Null when the result would fall outside the years a grid can show, worked out before DateTime would throw.
    private static DateTime? TryAddPeriods(DateTime start, Period unit, long count)
    {
        DateTime? result;

        switch (unit)
        {
            case Period.Week:
                long days = start.Ticks / TimeSpan.TicksPerDay + 7 * count;
                result = days >= _firstAllowed.Ticks / TimeSpan.TicksPerDay && days <= _lastAllowed.Ticks / TimeSpan.TicksPerDay ? new DateTime(days * TimeSpan.TicksPerDay) : null;
                break;
            case Period.Month:
                long months = start.Year * 12L + start.Month - 1 + count;
                result = months / 12 >= _firstAllowed.Year && months / 12 <= _lastAllowed.Year ? new DateTime((int)(months / 12), (int)(months % 12) + 1, 1) : null;
                break;
            case Period.Year:
                long year = start.Year + count;
                result = year >= _firstAllowed.Year && year <= _lastAllowed.Year ? new DateTime((int)year, 1, 1) : null;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(unit));
        }

        return result;
    }
}
