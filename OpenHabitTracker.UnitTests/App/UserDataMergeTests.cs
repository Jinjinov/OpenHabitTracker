using Markdig;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Backup.File;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class UserDataMergeTests
{
    private static readonly DateTime _plannedAt = new(2026, 11, 10, 9, 0, 0);

    private readonly List<CategoryModel> _categories = [];
    private readonly List<NoteModel> _notes = [];
    private readonly List<TaskModel> _tasks = [];
    private readonly List<HabitModel> _habits = [];
    private readonly List<ItemModel> _items = [];
    private readonly List<TimeModel> _times = [];

    private UserDataMerge Merge(params CategoryModel[] imported)
    {
        return UserDataMerge.Create([.. imported], _categories, _notes, _tasks, _habits, _items, _times);
    }

    private UserDataMerge Merge(MergeOptions options, params CategoryModel[] imported)
    {
        return UserDataMerge.Create([.. imported], _categories, _notes, _tasks, _habits, _items, _times, options);
    }

    [SetUp]
    public void SetUp()
    {
        _categories.Clear();
        _notes.Clear();
        _tasks.Clear();
        _habits.Clear();
        _items.Clear();
        _times.Clear();

        _categories.Add(new CategoryModel { Id = 1, Title = "Work" });
    }

    [Test]
    public void Merge_IntoEmptyData_AddsEverything()
    {
        _categories.Clear();

        CategoryModel work = new()
        {
            Title = "Work",
            Notes = [new NoteModel { Title = "Meeting" }],
            Tasks = [new TaskModel { Title = "Review", Items = [new ItemModel { Title = "Read" }] }],
            Habits = [new HabitModel { Title = "Run", TimesDone = [new TimeModel { StartedAt = _plannedAt }] }]
        };

        UserDataMerge merge = Merge(work);

        Assert.Multiple(() =>
        {
            Assert.That(merge.Categories, Is.EqualTo(new[] { work }));
            Assert.That(merge.Found, Is.EqualTo(new ImportCounts(Categories: 1, Notes: 1, Tasks: 1, Habits: 1, Items: 1, Completions: 1)));
            Assert.That(merge.New, Is.EqualTo(merge.Found));
        });
    }

    [Test]
    public void Merge_CategoryWithTheSameTitleInAnotherCase_IsMatched()
    {
        NoteModel note = new() { Title = "Meeting" };

        UserDataMerge merge = Merge(new CategoryModel { Title = " work ", Notes = [note] });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Categories, Is.Empty);
            Assert.That(merge.Notes, Is.EqualTo(new[] { note }));
            Assert.That(note.CategoryId, Is.EqualTo(1));
            Assert.That(merge.New, Is.EqualTo(new ImportCounts(Categories: 0, Notes: 1, Tasks: 0, Habits: 0, Items: 0, Completions: 0)));
        });
    }

    [Test]
    public void Merge_CategoryWithoutTitle_MatchesWhatHasNoCategory()
    {
        _notes.Add(new NoteModel { Id = 2, CategoryId = 0, Title = "Loose", Content = "text" });

        UserDataMerge merge = Merge(new CategoryModel { Notes = [new NoteModel { Title = "Loose", Content = "text" }] });

        Assert.That(merge.New.IsEmpty, Is.True);
    }

    [Test]
    public void Merge_Note_MatchesByTitleAndContentIgnoringBlankLines()
    {
        _notes.Add(new NoteModel { Id = 2, CategoryId = 1, Title = "Meeting", Content = "Agenda\r\n\r\n- Q3  " });

        UserDataMerge merge = Merge(new CategoryModel
        {
            Title = "Work",
            Notes = [new NoteModel { Title = "MEETING", Content = "Agenda\n- Q3" }, new NoteModel { Title = "Meeting", Content = "Agenda\n- Q4" }]
        });

        Assert.That(merge.Notes.Select(x => x.Content), Is.EqualTo(new[] { "Agenda\n- Q4" }));
    }

    [Test]
    public void Merge_NoteInTheTrash_CountsAsThere()
    {
        _notes.Add(new NoteModel { Id = 2, CategoryId = 1, Title = "Old", IsDeleted = true });

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Notes = [new NoteModel { Title = "Old" }] });

        Assert.That(merge.New.IsEmpty, Is.True);
    }

    [Test]
    public void Merge_TwoEqualNotesAndOneThere_AddsTheSecond()
    {
        _notes.Add(new NoteModel { Id = 2, CategoryId = 1, Title = "Copy" });

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Notes = [new NoteModel { Title = "Copy" }, new NoteModel { Title = "Copy" }] });

        Assert.That(merge.Notes, Has.Count.EqualTo(1));
    }

    [Test]
    public void Merge_TaskWithTheSamePlannedTime_GainsOnlyItsMissingItems()
    {
        _tasks.Add(new TaskModel { Id = 3, CategoryId = 1, Title = "Pack", PlannedAt = _plannedAt });
        _items.Add(new ItemModel { Id = 4, ParentId = 3, Title = "Socks" });

        ItemModel shirts = new() { Title = "Shirts" };

        UserDataMerge merge = Merge(new CategoryModel
        {
            Title = "Work",
            Tasks = [new TaskModel { Title = "Pack", PlannedAt = _plannedAt, Items = [new ItemModel { Title = "socks", DoneAt = _plannedAt }, shirts] }]
        });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Tasks, Is.Empty);
            Assert.That(merge.Items, Is.EqualTo(new[] { shirts }));
            Assert.That(shirts.ParentId, Is.EqualTo(3));
            Assert.That(merge.New, Is.EqualTo(new ImportCounts(Categories: 0, Notes: 0, Tasks: 0, Habits: 0, Items: 1, Completions: 0)));
        });
    }

    [Test]
    public void Merge_TaskWithAnotherPlannedTime_IsNew()
    {
        _tasks.Add(new TaskModel { Id = 3, CategoryId = 1, Title = "Pack", PlannedAt = _plannedAt });

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Tasks = [new TaskModel { Title = "Pack", PlannedAt = _plannedAt.AddDays(1) }] });

        Assert.That(merge.Tasks, Has.Count.EqualTo(1));
    }

    [Test]
    public void Merge_Habit_GainsOnlyTheCompletionsAtOtherTimes()
    {
        _habits.Add(new HabitModel { Id = 5, CategoryId = 1, Title = "Run" });
        _times.Add(new TimeModel { Id = 6, HabitId = 5, StartedAt = _plannedAt, CompletedAt = _plannedAt });

        TimeModel sameDayLater = new() { StartedAt = _plannedAt.AddHours(8), CompletedAt = _plannedAt.AddHours(8) };

        UserDataMerge merge = Merge(new CategoryModel
        {
            Title = "Work",
            Habits = [new HabitModel { Title = "Run", TimesDone = [new TimeModel { StartedAt = _plannedAt, CompletedAt = _plannedAt }, sameDayLater] }]
        });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Habits, Is.Empty);
            Assert.That(merge.Times, Is.EqualTo(new[] { sameDayLater }));
            Assert.That(sameDayLater.HabitId, Is.EqualTo(5));
        });
    }

    [Test]
    public void Merge_HabitWithOtherRepeatDays_KeepsTheDaysOfTheOneThereAndANewOneBringsItsOwn()
    {
        HabitModel existing = new() { Id = 5, CategoryId = 1, Title = "Run", RepeatCount = 1, RepeatPeriod = Period.Week, RepeatWeekdays = Weekdays.Monday };
        _habits.Add(existing);

        HabitModel imported = new() { Title = "Run", RepeatCount = 2, RepeatPeriod = Period.Month, RepeatMonthDays = (1 << 0) | (1 << 14) };
        HabitModel brandNew = new() { Title = "Swim", RepeatCount = 1, RepeatPeriod = Period.Year, RepeatMonths = Months.July, RepeatMonthWeeks = MonthWeeks.Last, RepeatWeekdays = Weekdays.Sunday };

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Habits = [imported, brandNew] });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Habits, Is.EqualTo(new[] { brandNew }));
            Assert.That((brandNew.RepeatMonths, brandNew.RepeatMonthWeeks, brandNew.RepeatWeekdays), Is.EqualTo((Months.July, MonthWeeks.Last, Weekdays.Sunday)));
            Assert.That((existing.RepeatCount, existing.RepeatPeriod, existing.RepeatWeekdays, existing.RepeatMonthDays), Is.EqualTo((1, Period.Week, Weekdays.Monday, 0)));
        });
    }

    [Test]
    public void Merge_HabitWithAnotherPlannedTime_KeepsTheTimeOfTheOneThereAndANewOneBringsItsOwn()
    {
        HabitModel existing = new() { Id = 5, CategoryId = 1, Title = "Run", RepeatCount = 1, PlannedTime = new TimeOnly(7, 0) };
        HabitModel existingWithoutTime = new() { Id = 6, CategoryId = 1, Title = "Read", RepeatCount = 1 };
        _habits.Add(existing);
        _habits.Add(existingWithoutTime);

        HabitModel imported = new() { Title = "Run", RepeatCount = 1, PlannedTime = new TimeOnly(19, 0) };
        HabitModel importedWithTime = new() { Title = "Read", RepeatCount = 1, PlannedTime = new TimeOnly(21, 0) };
        HabitModel brandNew = new() { Title = "Swim", RepeatCount = 1, PlannedTime = new TimeOnly(6, 30) };

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Habits = [imported, importedWithTime, brandNew] });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Habits, Is.EqualTo(new[] { brandNew }));
            Assert.That(brandNew.PlannedTime, Is.EqualTo(new TimeOnly(6, 30)));
            Assert.That(existing.PlannedTime, Is.EqualTo(new TimeOnly(7, 0)));
            Assert.That(existingWithoutTime.PlannedTime, Is.Null);
        });
    }

    [Test]
    public void Merge_CompletionsByDay_AddsOnlyDaysTheHabitHasNoneOn()
    {
        _habits.Add(new HabitModel { Id = 5, CategoryId = 1, Title = "Run" });
        _times.Add(new TimeModel { Id = 6, HabitId = 5, StartedAt = _plannedAt.AddHours(-2), CompletedAt = _plannedAt.AddHours(-2) });

        TimeModel nextDay = new() { StartedAt = _plannedAt.Date.AddDays(1).AddHours(12) };

        UserDataMerge merge = Merge(new MergeOptions { MatchCompletionsByDay = true }, new CategoryModel
        {
            Title = "Work",
            Habits = [new HabitModel { Title = "Run", TimesDone = [new TimeModel { StartedAt = _plannedAt.Date.AddHours(12) }, nextDay] }]
        });

        Assert.That(merge.Times, Is.EqualTo(new[] { nextDay }));
    }

    [Test]
    public void Merge_HiddenCategory_IsHiddenOnlyWhenTheImportCreatesIt()
    {
        CategoryModel archived = new() { Title = "Archived" };
        CategoryModel existing = new() { Title = "Work" };

        UserDataMerge merge = Merge(new MergeOptions { HiddenCategories = [archived, existing] }, archived, existing);

        Assert.That(merge.HiddenCategories, Is.EqualTo(new[] { archived }));
    }

    // The example backups have categories without tasks or habits.
    [TestCase("example.json")]
    [TestCase("example.yaml")]
    public async Task Merge_BackupWithCategoriesWithoutTasksOrHabits_CountsWhatIsThere(string file)
    {
        _categories.Clear();

        UserImportExportData data = await ReadBackup(file);

        UserDataMerge merge = Merge([.. data.Categories]);

        Assert.That(merge.Found, Is.EqualTo(new ImportCounts(Categories: 5, Notes: 6, Tasks: 3, Habits: 3, Items: merge.Found.Items, Completions: merge.Found.Completions)));
    }

    // The example backups give two habits a time of day and leave the third without one.
    [TestCase("example.json")]
    [TestCase("example.yaml")]
    public async Task ReadBackup_Example_BringsEachHabitsTime(string file)
    {
        UserImportExportData data = await ReadBackup(file);

        Dictionary<string, TimeOnly?> times = data.Categories.SelectMany(category => category.Habits ?? []).ToDictionary(habit => habit.Title, habit => habit.PlannedTime);

        Assert.That(times, Is.EqualTo(new Dictionary<string, TimeOnly?>
        {
            ["Daily Code Review"] = null,
            ["Morning Meditation"] = new TimeOnly(7, 0),
            ["Daily Exercise Routine"] = new TimeOnly(18, 0)
        }));
    }

    private static async Task<UserImportExportData> ReadBackup(string file)
    {
        IDataAccess dataAccess = Substitute.For<IDataAccess>();
        dataAccess.DataLocation.Returns(DataLocation.Local);
        ClientState clientState = new(new[] { dataAccess }, new MarkdownToHtml(new MarkdownPipelineBuilder().Build()));

        await using Stream stream = File.OpenRead(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "Examples", file));

        return file.EndsWith(".json")
            ? await new JsonImportExport(clientState).ReadDataFile(stream)
            : await new YamlImportExport(clientState).ReadDataFile(stream);
    }

    [Test]
    public void Merge_HabitInAnotherCategory_IsNew()
    {
        _categories.Add(new CategoryModel { Id = 7, Title = "Home" });
        _habits.Add(new HabitModel { Id = 5, CategoryId = 7, Title = "Run" });

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Habits = [new HabitModel { Title = "Run" }] });

        Assert.That(merge.Habits, Has.Count.EqualTo(1));
    }

    [Test]
    public void Merge_CompletionsByDay_TwoImportedOnTheSameNewDay_AddsOne()
    {
        _habits.Add(new HabitModel { Id = 5, CategoryId = 1, Title = "Run" });

        TimeModel first = new() { StartedAt = _plannedAt };
        TimeModel second = new() { StartedAt = _plannedAt.AddHours(3) };

        UserDataMerge merge = Merge(new MergeOptions { MatchCompletionsByDay = true }, new CategoryModel
        {
            Title = "Work",
            Habits = [new HabitModel { Title = "Run", TimesDone = [first, second] }]
        });

        Assert.That(merge.Times, Is.EqualTo(new[] { first }));
    }

    [Test]
    public void Merge_ExistingHabit_GainsOnlyItemsWithANewTitleIgnoringCaseAndSpaces()
    {
        _habits.Add(new HabitModel { Id = 5, CategoryId = 1, Title = "Run" });
        _items.Add(new ItemModel { Id = 9, ParentId = 5, Title = "Shoes" });

        ItemModel water = new() { Title = "Water" };

        UserDataMerge merge = Merge(new CategoryModel
        {
            Title = "Work",
            Habits = [new HabitModel { Title = " run ", Items = [new ItemModel { Title = " SHOES " }, water] }]
        });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Habits, Is.Empty);
            Assert.That(merge.Items, Is.EqualTo(new[] { water }));
            Assert.That(water.ParentId, Is.EqualTo(5));
            Assert.That(merge.New, Is.EqualTo(new ImportCounts(Categories: 0, Notes: 0, Tasks: 0, Habits: 0, Items: 1, Completions: 0)));
        });
    }

    [Test]
    public void Merge_NoteWithTheSameTitleButOtherContent_IsNew()
    {
        _notes.Add(new NoteModel { Id = 3, CategoryId = 1, Title = "Ideas", Content = "one" });

        NoteModel other = new() { Title = "Ideas", Content = "two" };

        UserDataMerge merge = Merge(new CategoryModel { Title = "Work", Notes = [other] });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Notes, Is.EqualTo(new[] { other }));
            Assert.That(other.CategoryId, Is.EqualTo(1));
        });
    }

    [Test]
    public void Merge_FormerContent_MatchesTheNoteAnEarlierImportWrote()
    {
        _notes.Add(new NoteModel { Id = 3, CategoryId = 1, Title = "Ideas", Content = "old wording" });

        NoteModel imported = new() { Title = "Ideas", Content = "new wording" };

        UserDataMerge merge = Merge(new MergeOptions { FormerContents = new Dictionary<NoteModel, string> { [imported] = "old wording" } },
            new CategoryModel { Title = "Work", Notes = [imported] });

        Assert.That(merge.New.IsEmpty, Is.True);
    }

    [Test]
    public void Merge_NewTaskAndHabitInAnExistingCategory_CountTheirItemsAndCompletionsAsNew()
    {
        UserDataMerge merge = Merge(new CategoryModel
        {
            Title = "Work",
            Tasks = [new TaskModel { Title = "Pack", Items = [new ItemModel { Title = "a" }, new ItemModel { Title = "b" }] }],
            Habits = [new HabitModel { Title = "Run", Items = [new ItemModel { Title = "c" }], TimesDone = [new TimeModel { StartedAt = _plannedAt }] }]
        });

        Assert.Multiple(() =>
        {
            Assert.That(merge.Categories, Is.Empty);
            Assert.That(merge.New, Is.EqualTo(new ImportCounts(Categories: 0, Notes: 0, Tasks: 1, Habits: 1, Items: 3, Completions: 1)));
            Assert.That(merge.Found, Is.EqualTo(new ImportCounts(Categories: 1, Notes: 0, Tasks: 1, Habits: 1, Items: 3, Completions: 1)));
        });
    }

    [Test]
    public void IntoCategories_NewCategory_IsAddedWithAllItsContent()
    {
        HabitModel habit = new() { Title = "Run" };
        CategoryModel sports = new() { Title = "Sports", Habits = [habit] };

        UserDataMerge merge = UserDataMerge.IntoCategories([sports], _categories);

        Assert.Multiple(() =>
        {
            Assert.That(merge.Categories, Is.EqualTo(new[] { sports }));
            Assert.That(merge.Habits, Is.Empty);
            Assert.That(merge.New, Is.EqualTo(new ImportCounts(Categories: 1, Notes: 0, Tasks: 0, Habits: 1, Items: 0, Completions: 0)));
        });
    }

    [TestCase("Work")]
    [TestCase("WORK")]
    [TestCase(" work ")]
    public void IntoCategories_ExistingTitleInAnyCaseAndPadding_PutsTheItemsIntoThatCategory(string title)
    {
        NoteModel note = new() { Title = "Meeting" };
        TaskModel task = new() { Title = "Pack", Items = [new ItemModel { Title = "a" }] };
        HabitModel habit = new() { Title = "Run" };

        UserDataMerge merge = UserDataMerge.IntoCategories([new CategoryModel { Title = title, Notes = [note], Tasks = [task], Habits = [habit] }], _categories);

        Assert.Multiple(() =>
        {
            Assert.That(merge.Categories, Is.Empty);
            Assert.That(merge.Notes, Is.EqualTo(new[] { note }));
            Assert.That(merge.Tasks, Is.EqualTo(new[] { task }));
            Assert.That(merge.Habits, Is.EqualTo(new[] { habit }));
            Assert.That(new[] { note.CategoryId, task.CategoryId, habit.CategoryId }, Is.All.EqualTo(1));
            Assert.That(merge.New, Is.EqualTo(new ImportCounts(Categories: 0, Notes: 1, Tasks: 1, Habits: 1, Items: 1, Completions: 0)));
        });
    }

    [Test]
    public void IntoCategories_CategoryWithoutTitle_PutsTheItemsIntoNoCategory()
    {
        HabitModel habit = new() { Title = "Run", CategoryId = 5 };

        UserDataMerge merge = UserDataMerge.IntoCategories([new CategoryModel { Habits = [habit] }], _categories);

        Assert.Multiple(() =>
        {
            Assert.That(merge.Categories, Is.Empty);
            Assert.That(merge.Habits, Is.EqualTo(new[] { habit }));
            Assert.That(habit.CategoryId, Is.EqualTo(0));
        });
    }

    [Test]
    public void IntoCategories_TwoExistingCategoriesWithTheTitle_UsesTheFirst()
    {
        _categories.Add(new CategoryModel { Id = 2, Title = "Work" });

        HabitModel habit = new() { Title = "Run" };

        UserDataMerge.IntoCategories([new CategoryModel { Title = "Work", Habits = [habit] }], _categories);

        Assert.That(habit.CategoryId, Is.EqualTo(1));
    }

    // Matching stops at the category: an equal item is added again, which is what tells this from Create.
    [Test]
    public void IntoCategories_ItemsEqualToExistingOnes_AreAllAdded()
    {
        _habits.Add(new HabitModel { Id = 3, CategoryId = 1, Title = "Run" });
        _tasks.Add(new TaskModel { Id = 4, CategoryId = 1, Title = "Pack" });

        HabitModel habit = new() { Title = "Run" };
        HabitModel sameHabit = new() { Title = "Run" };
        TaskModel task = new() { Title = "Pack" };

        UserDataMerge merge = UserDataMerge.IntoCategories([new CategoryModel { Title = "Work", Habits = [habit, sameHabit], Tasks = [task] }], _categories);

        Assert.Multiple(() =>
        {
            Assert.That(merge.Habits, Is.EqualTo(new[] { habit, sameHabit }));
            Assert.That(merge.Tasks, Is.EqualTo(new[] { task }));
            Assert.That(merge.Items, Is.Empty);
        });
    }

    [Test]
    public void IntoCategories_EmptyListAndEmptyCategory_AddNothing()
    {
        UserDataMerge empty = UserDataMerge.IntoCategories([], _categories);
        UserDataMerge emptyExisting = UserDataMerge.IntoCategories([new CategoryModel { Title = "Work" }], _categories);

        Assert.Multiple(() =>
        {
            Assert.That(empty.New.IsEmpty, Is.True);
            Assert.That(emptyExisting.New.IsEmpty, Is.True);
            Assert.That(emptyExisting.Categories, Is.Empty);
        });
    }
}
