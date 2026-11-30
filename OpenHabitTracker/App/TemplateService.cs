using Microsoft.Extensions.Localization;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.App;

public class TemplateService(ClientState clientState, IStringLocalizer loc, IStringLocalizer<TemplateCatalog> templateLoc)
{
    private const string Color = "bg-info-subtle";

    private readonly ClientState _clientState = clientState;
    private readonly IStringLocalizer _loc = loc;
    private readonly IStringLocalizer<TemplateCatalog> _templateLoc = templateLoc;

    public string Text(string key) => _templateLoc[key].Value;

    public string CategoryTitle(TemplateCategory category) => _loc[category.Title].Value;

    // Already added compares these with the translated template titles, trimmed and ignoring case.
    // A habit counts while it is outside the trash, and a task while it is outside the trash and open.
    public HashSet<string> GetAddedHabitTitles() =>
        new(((IEnumerable<HabitModel>?)_clientState.Habits?.Values ?? []).Where(x => !x.IsDeleted).Select(x => x.Title.Trim()), StringComparer.OrdinalIgnoreCase);

    public HashSet<string> GetAddedTaskTitles() =>
        new(((IEnumerable<TaskModel>?)_clientState.Tasks?.Values ?? []).Where(x => !x.IsDeleted && x.CompletedAt is null).Select(x => x.Title.Trim()), StringComparer.OrdinalIgnoreCase);

    public bool IsAdded(HabitTemplate habit, HashSet<string> addedHabitTitles) => addedHabitTitles.Contains(Text(habit.Title).Trim());

    public bool IsAdded(TaskTemplate task, HashSet<string> addedTaskTitles) => addedTaskTitles.Contains(Text(task.Title).Trim());

    // Everything is translated before the first await, so the text is in the language on screen when the add began.
    public async Task Add(IReadOnlyCollection<HabitTemplate> habits, IReadOnlyCollection<TaskTemplate> tasks, bool createCategories)
    {
        DateTime now = DateTime.Now;

        List<CategoryModel> categories = [];
        CategoryModel uncategorized = new();

        foreach (TemplateCategory template in TemplateCatalog.Categories)
        {
            List<HabitModel> habitModels = template.Habits.Where(habits.Contains).Select(x => ToModel(x, now)).ToList();
            List<TaskModel> taskModels = template.Tasks.Where(tasks.Contains).Select(x => ToModel(x, now)).ToList();

            if (habitModels.Count == 0 && taskModels.Count == 0)
                continue;

            if (createCategories)
            {
                categories.Add(new CategoryModel { Title = CategoryTitle(template), Habits = habitModels, Tasks = taskModels });
            }
            else
            {
                uncategorized.Habits.AddRange(habitModels);
                uncategorized.Tasks.AddRange(taskModels);
            }
        }

        if (uncategorized.Habits.Count > 0 || uncategorized.Tasks.Count > 0)
            categories.Add(uncategorized);

        if (categories.Count == 0)
            return;

        await _clientState.AddIntoCategories(categories);
    }

    private HabitModel ToModel(HabitTemplate template, DateTime now)
    {
        HabitModel habit = new()
        {
            Title = Text(template.Title),
            Color = Color,
            CreatedAt = now,
            UpdatedAt = now,
            RepeatCount = template.RepeatCount,
            RepeatInterval = template.RepeatInterval,
            RepeatPeriod = template.RepeatPeriod,
            RepeatWeekdays = template.Weekdays,
            RepeatMonthDays = template.MonthDays,
            DisplayMetric = template.DisplayMetric,
            Duration = template.Duration,
            TargetQuantity = template.TargetQuantity ?? 1,
            // Without a list, the first completion would reach neither the calendar cells nor the streaks.
            TimesDone = []
        };

        habit.KeepRepeatCountInStep(hadSchedule: false);

        return habit;
    }

    private TaskModel ToModel(TaskTemplate template, DateTime now) => new()
    {
        Title = Text(template.Title),
        Color = Color,
        CreatedAt = now,
        UpdatedAt = now,
        Items = template.Items.Select(x => new ItemModel { Title = Text(x) }).ToList()
    };
}
