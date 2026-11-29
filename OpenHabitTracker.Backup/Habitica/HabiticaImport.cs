using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using System.Text.Json;

namespace OpenHabitTracker.Backup.Habitica;

// Reads the user data that habitica.com/export/userdata.json downloads.
// To-dos become tasks, dailies become habits with their schedule, and habits, which are counters with no schedule,
// become daily habits with their up presses as completions. The reminders of to-dos and dailies give their times.
// Rewards, notes and difficulty, which only sets rewards in the game, are left out, and the first tag becomes the category.
public class HabiticaImport
{
    private static readonly string[] _weekdays = ["m", "t", "w", "th", "f", "s", "su"];

    public async Task<ImportedData> ReadDataFile(Stream stream)
    {
        using JsonDocument document = await JsonDocument.ParseAsync(stream);

        // The API wraps the same user data in "data".
        JsonElement user = document.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Object ? data : document.RootElement;

        // Every date is the UTC instant of a local time; timezoneOffset is in minutes, -60 for UTC+1, and a day
        // starts at dayStart hours.
        TimeSpan offset = TimeSpan.Zero;
        TimeSpan dayStart = TimeSpan.Zero;

        if (user.TryGetProperty("preferences", out JsonElement preferences))
        {
            if (Int(preferences, "timezoneOffset") is int minutes)
                offset = TimeSpan.FromMinutes(-minutes);

            if (Int(preferences, "dayStart") is int hours)
                dayStart = TimeSpan.FromHours(hours);
        }

        Dictionary<string, string> tagNames = [];

        if (user.TryGetProperty("tags", out JsonElement tags) && tags.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement tag in tags.EnumerateArray())
            {
                if (String(tag, "id") is string id && String(tag, "name") is string name)
                    tagNames[id] = name;
            }
        }

        DateTime now = DateTime.Now;

        CategoryModel uncategorized = new();
        Dictionary<string, CategoryModel> categoriesByTag = [];
        List<CategoryModel> categories = [uncategorized];

        CategoryModel CategoryOf(JsonElement task)
        {
            if (!task.TryGetProperty("tags", out JsonElement taskTags) || taskTags.ValueKind != JsonValueKind.Array)
                return uncategorized;

            string? tagId = taskTags.EnumerateArray().Select(x => x.GetString()).FirstOrDefault(x => x is not null && tagNames.ContainsKey(x));

            if (tagId is null)
                return uncategorized;

            if (!categoriesByTag.TryGetValue(tagId, out CategoryModel? category))
            {
                category = new() { Title = tagNames[tagId] };

                categoriesByTag[tagId] = category;
                categories.Add(category);
            }

            return category;
        }

        DateTime Local(DateTime utc) => DateTime.SpecifyKind(utc + offset, DateTimeKind.Unspecified);

        DateTime LocalDay(DateTime utc) => (Local(utc) - dayStart).Date;

        if (!user.TryGetProperty("tasks", out JsonElement tasks))
            throw new InvalidDataException("The file has no tasks");

        foreach (JsonElement todo in Array(tasks, "todos"))
        {
            TaskModel task = new()
            {
                Title = (String(todo, "text") ?? string.Empty).Trim(),
                Items = Checklist(todo, now),
                CreatedAt = Date(todo, "createdAt") is DateTime created ? Local(created) : now,
                UpdatedAt = Date(todo, "updatedAt") is DateTime updated ? Local(updated) : now
            };

            // A to-do is due on its date at the time of its earliest reminder on that day, or on its date alone.
            // Without a date, its earliest reminder is when it is planned.
            List<DateTime> reminders = ReminderClockTimes(todo).Order().ToList();

            if (Date(todo, "date") is DateTime due)
            {
                DateTime dueDay = Local(due).Date;

                task.PlannedAt = reminders.Where(reminder => reminder.Date == dueDay).Select(reminder => (DateTime?)reminder).FirstOrDefault() ?? dueDay + TaskModel.DateOnlySentinel;
            }
            else if (reminders.Count > 0)
            {
                task.PlannedAt = reminders[0];
            }

            // Without dateCompleted, the todo's last change, or else the import, stands in for the completion.
            if (todo.TryGetProperty("completed", out JsonElement completed) && completed.ValueKind == JsonValueKind.True)
                task.CompletedAt = Date(todo, "dateCompleted") is DateTime dateCompleted ? Local(dateCompleted) : task.UpdatedAt;

            CategoryOf(todo).Tasks.Add(task);
        }

        foreach (JsonElement daily in Array(tasks, "dailys"))
        {
            (int repeatCount, int repeatInterval, Period repeatPeriod) = DailyFrequency(daily);

            HabitModel habit = NewHabit(daily, now, Local);

            habit.RepeatCount = repeatCount;
            habit.RepeatInterval = repeatInterval;
            habit.RepeatPeriod = repeatPeriod;
            habit.StartAt = Date(daily, "startDate") is DateTime startDate ? Local(startDate).Date : null;

            SetDays(habit, daily);
            habit.Items = Checklist(daily, null);

            // A daily reminds at a time of day, and the first one is the time of the habit.
            habit.PlannedTime = ReminderClockTimes(daily).Select(moment => (TimeOnly?)TimeOnly.FromDateTime(moment)).Min();
            habit.TimesDone = History(daily)
                .Where(entry => entry.TryGetProperty("completed", out JsonElement done) && done.ValueKind == JsonValueKind.True)
                .Select(entry => Date(entry, "date"))
                .OfType<DateTime>()
                .Select(date => Completion(LocalDay(date)))
                .ToList();

            Finish(habit);

            CategoryOf(daily).Habits.Add(habit);
        }

        foreach (JsonElement counter in Array(tasks, "habits"))
        {
            HabitModel habit = NewHabit(counter, now, Local);

            // Each up press of a day is a completion of that day.
            habit.TimesDone = History(counter)
                .Where(entry => Date(entry, "date") is not null && Int(entry, "scoredUp") is not null)
                .SelectMany(entry => Enumerable.Repeat(LocalDay(Date(entry, "date")!.Value), Int(entry, "scoredUp")!.Value))
                .Select(Completion)
                .ToList();

            Finish(habit);

            CategoryOf(counter).Habits.Add(habit);
        }

        MergeOptions options = new() { MatchCompletionsByDay = true };

        return new ImportedData(categories, options);
    }

    private static HabitModel NewHabit(JsonElement task, DateTime now, Func<DateTime, DateTime> local)
    {
        return new HabitModel
        {
            Title = (String(task, "text") ?? string.Empty).Trim(),
            CreatedAt = Date(task, "createdAt") is DateTime created ? local(created) : now,
            UpdatedAt = Date(task, "updatedAt") is DateTime updated ? local(updated) : now
        };
    }

    private static void Finish(HabitModel habit)
    {
        habit.TimesDone = habit.TimesDone!.OrderBy(x => x.StartedAt).ToList();

        habit.LastTimeDoneAt = habit.TimesDone.LastOrDefault()?.CompletedAt;
    }

    // The days a daily is due on, read in the order Habitica's shouldDo reads them: weeks of the month win over
    // days of the month. weeksOfMonth counts the weekday from 0, and its fifth occurrence becomes the last.
    // A day number Habitica skips in a shorter month is the last day of it here. Every X weeks is counted in
    // Monday weeks from the start, where Habitica counts blocks of seven days from it.
    private static void SetDays(HabitModel habit, JsonElement daily)
    {
        Weekdays weekdays = Weekdays.None;

        if (daily.TryGetProperty("repeat", out JsonElement repeat) && repeat.ValueKind == JsonValueKind.Object)
        {
            for (int i = 0; i < _weekdays.Length; i++)
            {
                if (repeat.TryGetProperty(_weekdays[i], out JsonElement on) && on.ValueKind == JsonValueKind.True)
                    weekdays |= (Weekdays)(1 << i);
            }
        }

        switch (String(daily, "frequency"))
        {
            case "weekly":
                habit.RepeatWeekdays = weekdays;
                break;
            case "monthly":
                MonthWeeks monthWeeks = MonthWeeks.None;

                foreach (int week in Numbers(daily, "weeksOfMonth"))
                {
                    if (week is >= 0 and <= 3)
                        monthWeeks |= (MonthWeeks)(1 << week);
                    else if (week == 4)
                        monthWeeks |= MonthWeeks.Last;
                }

                if (Array(daily, "weeksOfMonth").Any())
                {
                    habit.RepeatMonthWeeks = monthWeeks;
                    habit.RepeatWeekdays = weekdays;
                }
                else
                {
                    habit.RepeatMonthDays = Numbers(daily, "daysOfMonth").Where(day => day is >= 1 and <= 31).Aggregate(0, (days, day) => days | (1 << (day - 1)));
                }
                break;
            case "yearly":
                if (habit.StartAt is DateTime startAt)
                {
                    habit.RepeatMonths = (Months)(1 << (startAt.Month - 1));
                    habit.RepeatMonthDays = 1 << (startAt.Day - 1);
                }
                break;
        }

        habit.KeepRepeatCountInStep(hadSchedule: false);
    }

    private static IEnumerable<int> Numbers(JsonElement element, string name) =>
        Array(element, name).Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _)).Select(x => x.GetInt32());

    // A rule without a single day it can name stays a count per week, month or year.
    private static (int RepeatCount, int RepeatInterval, Period RepeatPeriod) DailyFrequency(JsonElement daily)
    {
        int everyX = Int(daily, "everyX") is int x ? Math.Max(1, x) : 1;

        int weekdays = daily.TryGetProperty("repeat", out JsonElement repeat) && repeat.ValueKind == JsonValueKind.Object
            ? _weekdays.Count(day => repeat.TryGetProperty(day, out JsonElement on) && on.ValueKind == JsonValueKind.True)
            : 7;

        int daysOfMonth = Array(daily, "daysOfMonth").Count();
        int weeksOfMonth = Array(daily, "weeksOfMonth").Count();

        return String(daily, "frequency") switch
        {
            "weekly" => (Math.Max(1, weekdays), everyX, Period.Week),
            "monthly" => (Math.Max(1, daysOfMonth > 0 ? daysOfMonth : weeksOfMonth * weekdays), everyX, Period.Month),
            "yearly" => (1, everyX, Period.Year),
            _ => (1, everyX, Period.Day)
        };
    }

    private static List<ItemModel> Checklist(JsonElement task, DateTime? doneAt)
    {
        return Array(task, "checklist")
            .Select(item => new ItemModel
            {
                Title = (String(item, "text") ?? string.Empty).Trim(),
                DoneAt = doneAt is not null && item.TryGetProperty("completed", out JsonElement completed) && completed.ValueKind == JsonValueKind.True ? doneAt : null
            })
            .ToList();
    }

    // A completion that only has a day is recorded at midday, because midnight belongs ambiguously to two days.
    private static TimeModel Completion(DateTime day)
    {
        DateTime midday = day.Date.AddHours(12);

        return new TimeModel { StartedAt = midday, CompletedAt = midday };
    }

    private static IEnumerable<JsonElement> History(JsonElement task) => Array(task, "history");

    private static IEnumerable<JsonElement> Array(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];
    }

    private static string? String(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    // TryGetInt32 throws on a value that is not a number, so a number written as text counts as missing.
    private static int? Int(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : null;
    }

    // A reminder's time is written as it was set on the clock, with a Z although it is not UTC: 18:30 set at UTC+1 is
    // 18:30:00.000Z, and a to-do's carries the seconds of the moment it was set, which the minute leaves out.
    // A time it cannot read is left out.
    private static IEnumerable<DateTime> ReminderClockTimes(JsonElement task)
    {
        return Array(task, "reminders")
            .Select(reminder => reminder.TryGetProperty("time", out JsonElement time) && time.ValueKind == JsonValueKind.String && time.TryGetDateTimeOffset(out DateTimeOffset moment) ? moment.DateTime : (DateTime?)null)
            .OfType<DateTime>()
            .Select(moment => new DateTime(moment.Year, moment.Month, moment.Day, moment.Hour, moment.Minute, 0));
    }

    // Dates are ISO strings, and history dates are milliseconds.
    private static DateTime? Date(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
            return null;

        if (value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out DateTimeOffset date))
            return date.UtcDateTime;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long milliseconds))
            return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;

        return null;
    }
}
