using System.Globalization;
using System.Reflection;
using System.Text.Json;
using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Data.Statistics;
using OpenHabitTracker.Services;
using OpenHabitTracker.UnitTests.Components;

namespace OpenHabitTracker.UnitTests.App;

// ClientState.AddIntoCategories and the TemplateService over it, on a real store.
// The plain localizer of AppTestContext gives every category title as its key.
[TestFixture]
[SetUICulture("en")]
[SetCulture("en-US")]
public class TemplateServiceTests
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

    private static IEnumerable<HabitTemplate> AllHabits => TemplateCatalog.Categories.SelectMany(x => x.Habits);

    private static IEnumerable<TaskTemplate> AllTasks => TemplateCatalog.Categories.SelectMany(x => x.Tasks);

    private static HabitTemplate HabitOf(string title) => AllHabits.Single(x => x.Title == title);

    private static TaskTemplate TaskOf(string title) => AllTasks.Single(x => x.Title == title);

    private static TemplateCategory CategoryOf(object template) =>
        TemplateCatalog.Categories.Single(x => x.Habits.Contains(template) || x.Tasks.Contains(template));

    private static IEnumerable<TestCaseData> HabitCases() => AllHabits.Select(x => new TestCaseData(x.Title).SetArgDisplayNames(x.Title));

    private static IEnumerable<TestCaseData> TaskCases() => AllTasks.Select(x => new TestCaseData(x.Title).SetArgDisplayNames(x.Title));

    private TemplateService Service => _app.Get<TemplateService>();

    private async Task<string> CategoryTitleOf(long categoryId) =>
        categoryId == 0 ? "" : (await _app.Store.GetCategories()).Single(x => x.Id == categoryId).Title;

    private static DateTime Next(DayOfWeek dayOfWeek)
    {
        DateTime day = DateTime.Today;

        while (day.DayOfWeek != dayOfWeek)
            day = day.AddDays(1);

        return day;
    }

    // ClientState.AddIntoCategories

    [Test]
    public async Task AddIntoCategories_CategoryInTheStoreButNotInTheLoadedLists_IsReused()
    {
        ClientState clientState = await _app.Start();
        await clientState.LoadCategories();

        CategoryEntity health = new() { Title = "Health", UserId = clientState.User.Id };
        await _app.Store.AddCategory(health);

        await clientState.AddIntoCategories([new CategoryModel { Title = "Health", Habits = [new HabitModel { Title = "Run", TimesDone = [] }] }]);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetCategories()).Select(x => x.Id), Is.EqualTo(new[] { health.Id }));
            Assert.That((await _app.Store.GetHabits()).Single().CategoryId, Is.EqualTo(health.Id));
        });
    }

    [Test]
    public async Task AddIntoCategories_NothingLoadedBefore_ListsHoldTheOldAndTheNewContentOnce()
    {
        ClientState clientState = await _app.Start();
        await _app.Store.AddCategory(new CategoryEntity { Title = "Work", UserId = clientState.User.Id });
        long workId = (await _app.Store.GetCategories()).Single().Id;
        await _app.Store.AddHabit(new HabitEntity { Title = "Old", CategoryId = workId, CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now });

        HabitModel added = new() { Title = "New", TimesDone = [] };

        await clientState.AddIntoCategories([new CategoryModel { Title = "Work", Habits = [added] }]);

        CategoryModel work = clientState.Categories!.Values.Single();

        Assert.Multiple(() =>
        {
            Assert.That(clientState.Habits!.Values.Select(x => x.Title), Is.EquivalentTo(new[] { "Old", "New" }));
            Assert.That(work.Habits.Select(x => x.Title), Is.EquivalentTo(new[] { "Old", "New" }));
            Assert.That(work.Habits.Count(x => x == added), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AddIntoCategories_EqualItems_AreAllAddedAndTheExistingContentIsUnchanged()
    {
        ClientState clientState = await _app.Start();
        await clientState.AddUserData([new CategoryModel { Title = "Work", Tasks = [new TaskModel { Title = "Pack", Items = [new ItemModel { Title = "a" }] }] }]);
        long existingTaskId = clientState.Tasks!.Values.Single().Id;

        await clientState.AddIntoCategories(
        [
            new CategoryModel
            {
                Title = "Work",
                Tasks = [new TaskModel { Title = "Pack", Items = [new ItemModel { Title = "b" }] }],
                Habits = [new HabitModel { Title = "Run", TimesDone = [] }, new HabitModel { Title = "Run", TimesDone = [] }]
            }
        ]);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetCategories()), Has.Count.EqualTo(1));
            Assert.That((await _app.Store.GetTasks()).Count(x => x.Title == "Pack"), Is.EqualTo(2));
            Assert.That((await _app.Store.GetItems(existingTaskId)).Select(x => x.Title), Is.EqualTo(new[] { "a" }));
            Assert.That((await _app.Store.GetHabits()).Count(x => x.Title == "Run"), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task AddIntoCategories_ItemsInTheTrashOrCompleted_DoNotStopTheAdd()
    {
        ClientState clientState = await _app.Start();
        await clientState.AddUserData(
        [
            new CategoryModel
            {
                Title = "Work",
                Tasks = [new TaskModel { Title = "Pack", CompletedAt = DateTime.Now }],
                Habits = [new HabitModel { Title = "Run", IsDeleted = true, TimesDone = [] }]
            }
        ]);

        await clientState.AddIntoCategories([new CategoryModel { Title = "Work", Tasks = [new TaskModel { Title = "Pack" }], Habits = [new HabitModel { Title = "Run", TimesDone = [] }] }]);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetTasks()).Select(x => x.CompletedAt is null), Is.EquivalentTo(new[] { false, true }));
            Assert.That((await _app.Store.GetHabits()).Select(x => x.IsDeleted), Is.EquivalentTo(new[] { true, false }));
        });
    }

    [Test]
    public async Task AddIntoCategories_DataReplacedRunsOnce_AlsoForAnEmptyList()
    {
        ClientState clientState = await _app.Start();

        int replaced = 0;
        clientState.SetDataReplacedAction(() => { replaced++; return System.Threading.Tasks.Task.CompletedTask; });

        await clientState.AddIntoCategories([]);
        int afterEmpty = replaced;

        await clientState.AddIntoCategories([new CategoryModel { Title = "Work", Habits = [new HabitModel { Title = "Run", TimesDone = [] }] }]);

        Assert.Multiple(() =>
        {
            Assert.That(afterEmpty, Is.EqualTo(1));
            Assert.That(replaced, Is.EqualTo(2));
        });
    }

    // TemplateService

    [TestCaseSource(nameof(HabitCases))]
    public async Task Add_EachHabit_StoresItsRuleMetricAndCategory(string title)
    {
        await _app.Start();
        HabitTemplate template = HabitOf(title);

        await Service.Add([template], [], createCategories: true);

        HabitEntity habit = (await _app.Store.GetHabits()).Single();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(habit.Title, Is.EqualTo(template.Title));
            Assert.That(habit.RepeatCount, Is.EqualTo(template.RepeatCount));
            Assert.That(habit.RepeatInterval, Is.EqualTo(template.RepeatInterval));
            Assert.That(habit.RepeatPeriod, Is.EqualTo(template.RepeatPeriod));
            Assert.That(habit.RepeatWeekdays, Is.EqualTo(template.Weekdays));
            Assert.That(habit.RepeatMonthDays, Is.EqualTo(template.MonthDays));
            Assert.That(habit.RepeatMonthWeeks, Is.EqualTo(MonthWeeks.None));
            Assert.That(habit.RepeatMonths, Is.EqualTo(Months.None));
            Assert.That(habit.DisplayMetric, Is.EqualTo(template.DisplayMetric));
            Assert.That(habit.Duration, Is.EqualTo(template.Duration));
            Assert.That(habit.TargetQuantity, Is.EqualTo(template.TargetQuantity ?? 1));
            Assert.That(habit.Color, Is.EqualTo("bg-info-subtle"));
            Assert.That(habit.Priority, Is.EqualTo(Priority.None));
            Assert.That(habit.PlannedTime, Is.Null);
            Assert.That(habit.StartAt, Is.Null);
            Assert.That(habit.LastTimeDoneAt, Is.Null);
            Assert.That(await CategoryTitleOf(habit.CategoryId), Is.EqualTo(CategoryOf(template).Title));
            Assert.That(await _app.Store.GetTimes(), Is.Empty);
        });
    }

    [TestCaseSource(nameof(TaskCases))]
    public async Task Add_EachTask_StoresItsChecklistInOrderAndUnchecked(string title)
    {
        await _app.Start();
        TaskTemplate template = TaskOf(title);

        await Service.Add([], [template], createCategories: true);

        TaskEntity task = (await _app.Store.GetTasks()).Single();
        List<ItemEntity> items = (await _app.Store.GetItems(task.Id)).OrderBy(x => x.Id).ToList();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(task.Title, Is.EqualTo(template.Title));
            Assert.That(task.Color, Is.EqualTo("bg-info-subtle"));
            Assert.That(task.Priority, Is.EqualTo(Priority.None));
            Assert.That(task.PlannedAt, Is.Null);
            Assert.That(task.StartedAt, Is.Null);
            Assert.That(task.CompletedAt, Is.Null);
            Assert.That(items.Select(x => x.Title), Is.EqualTo(template.Items));
            Assert.That(items.Select(x => x.DoneAt), Is.All.Null);
            Assert.That(await CategoryTitleOf(task.CategoryId), Is.EqualTo(CategoryOf(template).Title));
        });
    }

    [Test]
    public async Task Add_StampsBothTimesWithTheMomentOfTheAdd()
    {
        await _app.Start();

        DateTime before = DateTime.Now;
        await Service.Add([HabitOf("Read")], [TaskOf("Packing list")], createCategories: true);
        DateTime after = DateTime.Now;

        HabitEntity habit = (await _app.Store.GetHabits()).Single();
        TaskEntity task = (await _app.Store.GetTasks()).Single();

        Assert.Multiple(() =>
        {
            Assert.That(habit.CreatedAt, Is.InRange(before, after));
            Assert.That(habit.UpdatedAt, Is.EqualTo(habit.CreatedAt));
            Assert.That(task.CreatedAt, Is.EqualTo(habit.CreatedAt));
            Assert.That(task.UpdatedAt, Is.EqualTo(habit.CreatedAt));
        });
    }

    // Regression guard: a habit added without a list of completions dropped its first one from the cells and the streak.
    [Test]
    public async Task Add_HabitMarkedDoneAtOnce_ShowsTheCompletionInItsDayAndStreak()
    {
        ClientState clientState = await _app.Start();
        await Service.Add([HabitOf("Take vitamins")], [], createCategories: true);

        HabitModel habit = clientState.Habits!.Values.Single();
        await _app.Get<IHabitService>().MarkAsDone(habit);

        DayStatus today = HabitStatistics.GetDayStatus(habit, DateTime.Today, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(today.Count, Is.EqualTo(1));
            Assert.That(today.Background, Is.EqualTo("bg-success-subtle"));
            Assert.That(habit.CurrentStreak?.Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Add_TimeHabit_OneClickIsItsWholeDurationAndLessIsAWarning()
    {
        ClientState clientState = await _app.Start();
        await Service.Add([HabitOf("Meditate")], [], createCategories: true);

        HabitModel habit = clientState.Habits!.Values.Single();
        DateTime noon = DateTime.Today.AddDays(-2).AddHours(12);

        await _app.Get<IHabitService>().AddTimeDone(habit, noon);

        TimeModel completion = habit.TimesDone!.Single();
        DayStatus full = HabitStatistics.GetDayStatus(habit, noon, DayOfWeek.Monday);

        completion.StartedAt = noon.AddMinutes(-9);
        habit.RefreshTimesDoneByDay();
        DayStatus shorter = HabitStatistics.GetDayStatus(habit, noon, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(full.TotalTime, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(full.Background, Is.EqualTo("bg-success-subtle"));
            Assert.That(shorter.Background, Is.EqualTo("bg-warning-subtle"));
        });
    }

    [Test]
    public async Task Add_WaterHabit_IsDoneForTheStreakAtTheFirstGlassAndGreenAtEight()
    {
        ClientState clientState = await _app.Start();
        await Service.Add([HabitOf("Drink water (glasses)")], [], createCategories: true);

        HabitModel habit = clientState.Habits!.Values.Single();
        IHabitService habitService = _app.Get<IHabitService>();
        DateTime morning = DateTime.Today.AddDays(-1).AddHours(8);

        await habitService.AddTimeDone(habit, morning, 1);
        DayStatus afterOne = HabitStatistics.GetDayStatus(habit, morning, DayOfWeek.Monday);
        int? streakAfterOne = habit.CurrentStreak?.Count;

        await habitService.AddTimeDone(habit, morning.AddHours(1), 6);
        DayStatus afterSeven = HabitStatistics.GetDayStatus(habit, morning, DayOfWeek.Monday);

        await habitService.AddTimeDone(habit, morning.AddHours(2), 1);
        DayStatus afterEight = HabitStatistics.GetDayStatus(habit, morning, DayOfWeek.Monday);

        Assert.Multiple(() =>
        {
            Assert.That(habit.TargetQuantity, Is.EqualTo(8));
            Assert.That(streakAfterOne, Is.EqualTo(1));
            Assert.That(afterOne.Background, Is.EqualTo("bg-warning-subtle"));
            Assert.That(afterSeven.Background, Is.EqualTo("bg-warning-subtle"));
            Assert.That(afterEight.Background, Is.EqualTo("bg-success-subtle"));
            Assert.That(afterEight.Quantity, Is.EqualTo(8));
        });
    }

    [Test]
    public async Task Add_HabitsWithNamedDays_AreScheduledOnThemWithTheirCount()
    {
        ClientState clientState = await _app.Start();
        await Service.Add([HabitOf("Strength training"), HabitOf("Review the budget")], [], createCategories: true);

        HabitModel training = clientState.Habits!.Values.Single(x => x.Title == "Strength training");
        HabitModel budget = clientState.Habits!.Values.Single(x => x.Title == "Review the budget");
        DateTime monday = Next(DayOfWeek.Monday);
        DateTime firstOfMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1);

        Assert.Multiple(() =>
        {
            Assert.That(training.RepeatCount, Is.EqualTo(3));
            Assert.That(HabitSchedule.IsScheduledOn(training.Rule, monday), Is.True);
            Assert.That(HabitSchedule.IsScheduledOn(training.Rule, monday.AddDays(1)), Is.False);
            Assert.That(budget.RepeatCount, Is.EqualTo(1));
            Assert.That(HabitSchedule.IsScheduledOn(budget.Rule, firstOfMonth), Is.True);
            Assert.That(HabitSchedule.IsScheduledOn(budget.Rule, firstOfMonth.AddDays(1)), Is.False);
        });
    }

    [Test]
    public async Task Add_EveryHabit_HasNoPlannedTimeSoNoReminderIsScheduled()
    {
        ClientState clientState = await _app.Start();
        await Service.Add([.. AllHabits], [], createCategories: true);

        clientState.Settings.NotificationLeadMinutes = 15;

        List<ScheduledNotification> scheduled = NotificationSchedule.Build([], clientState.Habits!.Values, clientState.Settings, DateTime.Now);

        Assert.Multiple(() =>
        {
            Assert.That(clientState.Habits!.Values.Select(x => x.PlannedTime), Is.All.Null);
            Assert.That(scheduled.Where(x => x.Kind == NotificationKind.HabitReminder), Is.Empty);
        });
    }

    [Test]
    public async Task Add_NothingTicked_DoesNotCallTheStore()
    {
        List<string> calls = [];
        _app.InterceptStore((method, _, _) => { calls.Add(method.Name); return null; });
        await _app.Start();
        calls.Clear();

        await Service.Add([], [], createCategories: true);

        Assert.That(calls, Is.Empty);
    }

    [Test]
    public async Task Add_TwoCategories_StoresOnlyTheTickedItemsInCatalogOrder()
    {
        await _app.Start();

        // Ticked in the opposite order of the catalog, which puts Sports before Household.
        await Service.Add([HabitOf("Vacuum"), HabitOf("Run")], [], createCategories: true);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetCategories()).OrderBy(x => x.Id).Select(x => x.Title), Is.EqualTo(new[] { "Sports", "Household" }));
            Assert.That((await _app.Store.GetHabits()).Select(x => x.Title), Is.EquivalentTo(new[] { "Vacuum", "Run" }));
            Assert.That(await _app.Store.GetTasks(), Is.Empty);
        });
    }

    [Test]
    public async Task Add_CategoriesOff_StoresTheItemsOfTwoCategoriesWithoutAny()
    {
        await _app.Start();

        await Service.Add([HabitOf("Run"), HabitOf("Vacuum")], [TaskOf("Plan a party")], createCategories: false);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetCategories(), Is.Empty);
            Assert.That((await _app.Store.GetHabits()).Select(x => x.CategoryId), Is.EqualTo(new long[] { 0, 0 }));
            Assert.That((await _app.Store.GetTasks()).Single().CategoryId, Is.EqualTo(0));
        });
    }

    private static string FileValue(string code, string key)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenHabitTracker", "Localization", "Resources", $"TemplateCatalog-{code}.json");

        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))![key];
    }

    [TestCase("sl", "sl")]
    [TestCase("de-AT", "de")]
    [TestCase("ru", "en")]
    public async Task Add_StoresTheTextsOfTheUiLanguage(string uiCulture, string file)
    {
        await _app.Start();

        CultureInfo saved = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(uiCulture);

        try
        {
            await Service.Add([HabitOf("Meditate")], [TaskOf("Packing list")], createCategories: true);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }

        TaskEntity task = (await _app.Store.GetTasks()).Single();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetHabits()).Single().Title, Is.EqualTo(FileValue(file, "Meditate")));
            Assert.That(task.Title, Is.EqualTo(FileValue(file, "Packing list")));
            Assert.That((await _app.Store.GetItems(task.Id)).OrderBy(x => x.Id).First().Title, Is.EqualTo(FileValue(file, "Passport")));
        });
    }

    // The store call changes the language inside the add, the way a language change during a slow save would.
    [Test]
    public async Task Add_LanguageChangedWhileTheStoreWorks_KeepsTheTextOfTheStart()
    {
        CultureInfo saved = CultureInfo.CurrentUICulture;

        _app.InterceptStore((method, _, _) =>
        {
            if (method.Name == nameof(IDataAccess.GetCategories))
                CultureInfo.CurrentUICulture = new CultureInfo("de");

            return null;
        });
        await _app.Start();

        try
        {
            await Service.Add([HabitOf("Meditate")], [], createCategories: true);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }

        Assert.That((await _app.Store.GetHabits()).Single().Title, Is.EqualTo("Meditate"));
    }

    [Test]
    public async Task Add_StoreFailsAfterTheCategories_ThrowsToTheCaller()
    {
        _app.InterceptStore((method, _, _) =>
            method.Name == nameof(IDataAccess.AddTasks) ? System.Threading.Tasks.Task.FromException(new InvalidOperationException("store")) : null);
        await _app.Start();

        InvalidOperationException? thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Service.Add([HabitOf("Run")], [TaskOf("Packing list")], createCategories: true));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(thrown?.Message, Is.EqualTo("store"));
            Assert.That((await _app.Store.GetCategories()).Select(x => x.Title), Is.EquivalentTo(new[] { "Sports", "Household" }));
        });
    }
}
