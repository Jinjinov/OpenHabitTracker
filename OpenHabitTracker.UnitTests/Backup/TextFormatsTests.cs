using Markdig;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Backup.File;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.UnitTests.Backup;

// The Markdown and TSV files, read and written without the rest of the import.
[TestFixture]
public class TextFormatsTests
{
    private static readonly string NL = Environment.NewLine;

    private IDataAccess _dataAccess = null!;
    private ClientState _clientState = null!;

    [SetUp]
    public void SetUp()
    {
        _dataAccess = Substitute.For<IDataAccess>();
        _dataAccess.DataLocation.Returns(DataLocation.Local);
        _dataAccess.GetSettings().Returns(Task.FromResult<IReadOnlyList<SettingsEntity>>([new SettingsEntity { Id = 1 }]));
        _dataAccess.GetCategories().Returns(Task.FromResult<IReadOnlyList<CategoryEntity>>([]));
        _dataAccess.GetNotes().Returns(Task.FromResult<IReadOnlyList<NoteEntity>>([]));
        _dataAccess.GetTasks().Returns(Task.FromResult<IReadOnlyList<TaskEntity>>([]));
        _dataAccess.GetHabits().Returns(Task.FromResult<IReadOnlyList<HabitEntity>>([]));
        _dataAccess.GetTimes().Returns(Task.FromResult<IReadOnlyList<TimeEntity>>([]));
        _dataAccess.GetItems().Returns(Task.FromResult<IReadOnlyList<ItemEntity>>([]));

        _clientState = new(new[] { _dataAccess }, new MarkdownToHtml(new MarkdownPipelineBuilder().Build()));
    }

    private static Stream ToStream(string content) => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));

    private void StoreWorkCategory(NoteEntity[]? notes = null, TaskEntity[]? tasks = null, HabitEntity[]? habits = null, ItemEntity[]? items = null)
    {
        _dataAccess.GetCategories().Returns(Task.FromResult<IReadOnlyList<CategoryEntity>>([new CategoryEntity { Id = 1, Title = "Work" }]));
        _dataAccess.GetNotes().Returns(Task.FromResult<IReadOnlyList<NoteEntity>>(notes ?? []));
        _dataAccess.GetTasks().Returns(Task.FromResult<IReadOnlyList<TaskEntity>>(tasks ?? []));
        _dataAccess.GetHabits().Returns(Task.FromResult<IReadOnlyList<HabitEntity>>(habits ?? []));
        _dataAccess.GetItems().Returns(Task.FromResult<IReadOnlyList<ItemEntity>>(items ?? []));
    }

    // --- Markdown ---

    [Test]
    public async Task Markdown_Export_WritesEachCategoryAsAHeadingAndEachEntryBelowIt()
    {
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Meeting", Content = "Agenda\nBudget" }],
            tasks: [new TaskEntity { Id = 2, CategoryId = 1, Title = "Pack" }],
            habits: [new HabitEntity { Id = 3, CategoryId = 1, Title = "Run" }],
            items: [new ItemEntity { Id = 4, ParentId = 2, Title = "Socks" }, new ItemEntity { Id = 5, ParentId = 3, Title = "Shoes" }]);

        string markdown = await new MarkdownImportExport(_clientState).GetDataExportFileString();

        Assert.That(markdown, Is.EqualTo(
            $"# Work{NL}{NL}" +
            $"## Meeting{NL}{NL}Agenda\n\nBudget{NL}{NL}" +
            $"## Pack{NL}{NL}- Socks{NL}{NL}" +
            $"## Run{NL}{NL}- Shoes{NL}{NL}"));
    }

    [Test]
    public async Task Markdown_Read_NotesKeepTheirLinesAndTasksTheirItems()
    {
        List<CategoryModel> categories = await new MarkdownImportExport(_clientState).ReadDataFile(ToStream(
            "# Work\n\n## Meeting\n\nAgenda\n\nBudget\n- not an item, a line of the note\n\n## Pack\n\n- Socks\n- Shirt\n\n# Home\n\n## Clean\n\nKitchen\n"));

        Assert.Multiple(() =>
        {
            Assert.That(categories.Select(x => x.Title), Is.EqualTo(new[] { "Work", "Home" }));
            Assert.That(categories[0].Notes.Select(x => (x.Title, x.Content)), Is.EqualTo(new[] { ("Meeting", "Agenda\nBudget\n- not an item, a line of the note") }));
            Assert.That(categories[0].Tasks.Single().Title, Is.EqualTo("Pack"));
            Assert.That(categories[0].Tasks.Single().Items!.Select(x => x.Title), Is.EqualTo(new[] { "Socks", "Shirt" }));
            Assert.That(categories[1].Notes.Select(x => (x.Title, x.Content)), Is.EqualTo(new[] { ("Clean", "Kitchen") }));
            Assert.That(categories.SelectMany(x => x.Habits), Is.Empty);
        });
    }

    [Test]
    public async Task Markdown_ExportThenRead_KeepsNotesAndTasksWithItems()
    {
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Meeting", Content = "Agenda\nBudget" }],
            tasks: [new TaskEntity { Id = 2, CategoryId = 1, Title = "Pack" }],
            items: [new ItemEntity { Id = 4, ParentId = 2, Title = "Socks" }]);

        MarkdownImportExport markdown = new(_clientState);

        List<CategoryModel> categories = await markdown.ReadDataFile(ToStream(await markdown.GetDataExportFileString()));

        Assert.Multiple(() =>
        {
            Assert.That(categories.Single().Notes.Select(x => (x.Title, x.Content)), Is.EqualTo(new[] { ("Meeting", "Agenda\nBudget") }));
            Assert.That(categories.Single().Tasks.Single().Items!.Select(x => x.Title), Is.EqualTo(new[] { "Socks" }));
        });
    }

    [Test]
    public async Task Markdown_Export_LeavesOutTrashedNotesTasksAndHabits()
    {
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Kept note", Content = "a" }, new NoteEntity { Id = 2, CategoryId = 1, Title = "Trashed note", Content = "b", IsDeleted = true }],
            tasks: [new TaskEntity { Id = 3, CategoryId = 1, Title = "Kept task" }, new TaskEntity { Id = 4, CategoryId = 1, Title = "Trashed task", IsDeleted = true }],
            habits: [new HabitEntity { Id = 5, CategoryId = 1, Title = "Kept habit" }, new HabitEntity { Id = 6, CategoryId = 1, Title = "Trashed habit", IsDeleted = true }]);

        string markdown = await new MarkdownImportExport(_clientState).GetDataExportFileString();

        Assert.That(markdown, Is.EqualTo(
            $"# Work{NL}{NL}" +
            $"## Kept note{NL}{NL}a{NL}{NL}" +
            $"## Kept task{NL}{NL}" +
            $"## Kept habit{NL}{NL}"));
    }

    // --- TSV ---

    private const string TsvHeader = "ContentType\tCategory\tTitle\tContent\tPriority\tDuration\tPlannedAt\tRepeatCount\tRepeatInterval\tRepeatPeriod\tDisplayMetric\tTargetQuantity\tId";

    [Test]
    public async Task Tsv_Export_WritesOneRowPerNoteLineAndPerItem()
    {
        DateTime plannedAt = new(2026, 4, 1, 9, 30, 0);
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Meeting", Content = "Agenda\r\nBudget", Priority = Priority.High }],
            tasks: [new TaskEntity { Id = 2, CategoryId = 1, Title = "Pack", PlannedAt = plannedAt, Duration = new TimeOnly(0, 45) }],
            habits: [new HabitEntity { Id = 3, CategoryId = 1, Title = "Run", RepeatCount = 3, RepeatInterval = 1, RepeatPeriod = Period.Week }],
            items: [new ItemEntity { Id = 4, ParentId = 2, Title = "Socks" }, new ItemEntity { Id = 5, ParentId = 2, Title = "Shirt" }]);

        string tsv = await new TsvImportExport(_clientState).GetDataExportFileString();

        Assert.That(tsv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), Is.EqualTo(new[]
        {
            TsvHeader,
            "Note\tWork\tMeeting\tAgenda\tHigh\t\t\t\t\t\t\t\t1",
            "Note\tWork\tMeeting\tBudget\tHigh\t\t\t\t\t\t\t\t1",
            "Task\tWork\tPack\tSocks\tNone\t00:45:00\t2026-04-01 09:30:00\t\t\t\t\t\t2",
            "Task\tWork\tPack\tShirt\tNone\t00:45:00\t2026-04-01 09:30:00\t\t\t\t\t\t2",
            "Habit\tWork\tRun\t\tNone\t\t\t3\t1\tWeek\tRepetitions\t0\t3"
        }));
    }

    [Test]
    public async Task Tsv_Read_JoinsNoteLinesAndGroupsItemsUnderTheirTaskAndHabit()
    {
        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(ToStream(
            TsvHeader + "\n" +
            "Note\tWork\tMeeting\tAgenda\tHigh\t\t\t\t\t\t\t\t1\n" +
            "Note\tWork\tMeeting\tBudget\tHigh\t\t\t\t\t\t\t\t1\n" +
            "Task\tWork\tPack\tSocks\tLow\t00:45:00\t2026-04-01 09:30:00\t\t\t\t\t\t2\n" +
            "Task\tWork\tPack\tShirt\tLow\t00:45:00\t2026-04-01 09:30:00\t\t\t\t\t\t2\n" +
            "Habit\tHealth\tRun\t\tMedium\t\t\t3\t1\tWeek\tRepetitions\t1\t3\n"));

        CategoryModel work = categories[0];
        TaskModel pack = work.Tasks.Single();
        HabitModel run = categories[1].Habits.Single();

        Assert.Multiple(() =>
        {
            Assert.That(categories.Select(x => x.Title), Is.EqualTo(new[] { "Work", "Health" }));
            Assert.That(work.Notes.Single().Content, Is.EqualTo("Agenda\nBudget"));
            Assert.That(work.Notes.Single().Priority, Is.EqualTo(Priority.High));
            Assert.That(pack.Items!.Select(x => x.Title), Is.EqualTo(new[] { "Socks", "Shirt" }));
            Assert.That(pack.PlannedAt, Is.EqualTo(new DateTime(2026, 4, 1, 9, 30, 0)));
            Assert.That(pack.Duration, Is.EqualTo(new TimeOnly(0, 45)));
            Assert.That((run.RepeatCount, run.RepeatInterval, run.RepeatPeriod, run.Priority), Is.EqualTo((3, 1, Period.Week, Priority.Medium)));
            Assert.That(run.Items, Is.Null);
        });
    }

    [Test]
    public async Task Tsv_ExportThenRead_KeepsTitlesContentItemsAndRepeat()
    {
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Meeting", Content = "Agenda" }],
            tasks: [new TaskEntity { Id = 2, CategoryId = 1, Title = "Pack" }],
            habits: [new HabitEntity { Id = 3, CategoryId = 1, Title = "Run", RepeatCount = 2, RepeatInterval = 3, RepeatPeriod = Period.Month }],
            items: [new ItemEntity { Id = 5, ParentId = 3, Title = "Shoes" }]);

        TsvImportExport tsv = new(_clientState);

        List<CategoryModel> categories = await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()));

        CategoryModel work = categories.Single();

        Assert.Multiple(() =>
        {
            Assert.That(work.Notes.Single().Content, Is.EqualTo("Agenda"));
            Assert.That(work.Tasks.Single().Items, Is.Null);
            Assert.That(work.Habits.Single().Items!.Select(x => x.Title), Is.EqualTo(new[] { "Shoes" }));
            Assert.That((work.Habits.Single().RepeatCount, work.Habits.Single().RepeatInterval, work.Habits.Single().RepeatPeriod), Is.EqualTo((2, 3, Period.Month)));
        });
    }

    [Test]
    public async Task Tsv_NoteWithATab_ExportsAndReadsBack()
    {
        StoreWorkCategory(notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Table", Content = "a\tb" }]);

        TsvImportExport tsv = new(_clientState);

        List<CategoryModel> categories = await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()));

        Assert.That(categories.Single().Notes.Single().Content, Is.EqualTo("a\tb"));
    }

    [Test]
    public async Task Tsv_Export_LeavesOutTrashedNotesTasksAndHabits()
    {
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Kept note", Content = "a" }, new NoteEntity { Id = 2, CategoryId = 1, Title = "Trashed note", Content = "b", IsDeleted = true }],
            tasks: [new TaskEntity { Id = 3, CategoryId = 1, Title = "Kept task" }, new TaskEntity { Id = 4, CategoryId = 1, Title = "Trashed task", IsDeleted = true }],
            habits: [new HabitEntity { Id = 5, CategoryId = 1, Title = "Kept habit", RepeatCount = 1, RepeatInterval = 1 }, new HabitEntity { Id = 6, CategoryId = 1, Title = "Trashed habit", IsDeleted = true }]);

        string tsv = await new TsvImportExport(_clientState).GetDataExportFileString();

        Assert.That(tsv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), Is.EqualTo(new[]
        {
            TsvHeader,
            "Note\tWork\tKept note\ta\tNone\t\t\t\t\t\t\t\t1",
            "Task\tWork\tKept task\t\tNone\t\t\t\t\t\t\t\t3",
            "Habit\tWork\tKept habit\t\tNone\t\t\t1\t1\tDay\tRepetitions\t0\t5"
        }));
    }

    [Test]
    public async Task Tsv_Read_JoinsNoteLinesWithLineFeedOnEverySystem()
    {
        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(ToStream(
            TsvHeader + "\n" +
            "Note\tWork\tMeeting\tAgenda\tHigh\t\t\t\t\t\t\t\t1\n" +
            "Note\tWork\tMeeting\tBudget\tHigh\t\t\t\t\t\t\t\t1\n"));

        Assert.That(categories.Single().Notes.Single().Content, Is.EqualTo("Agenda\nBudget"));
    }

    [Test]
    public async Task Tsv_Read_HabitWithBlankRepeatFields_RepeatsOncePerPeriod()
    {
        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(ToStream(
            TsvHeader + "\n" +
            "Habit\tHealth\tRun\t\tMedium\t\t\t\t\t\tRepetitions\t1\t1\n"));

        HabitModel run = categories.Single().Habits.Single();

        Assert.That((run.RepeatCount, run.RepeatInterval), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Tsv_DisplayMetricAndTargetQuantity_ExportAndReadBack()
    {
        StoreWorkCategory(habits:
        [
            new HabitEntity { Id = 1, CategoryId = 1, Title = "Water", RepeatCount = 1, RepeatInterval = 1, DisplayMetric = DisplayMetric.Quantity, TargetQuantity = 2.5 },
            new HabitEntity { Id = 2, CategoryId = 1, Title = "Read", RepeatCount = 1, RepeatInterval = 1, DisplayMetric = DisplayMetric.Time, TargetQuantity = 1, Duration = new TimeOnly(0, 30) },
            new HabitEntity { Id = 3, CategoryId = 1, Title = "Run", RepeatCount = 1, RepeatInterval = 1, DisplayMetric = DisplayMetric.Repetitions, TargetQuantity = 3 }
        ]);

        TsvImportExport tsv = new(_clientState);

        CategoryModel work = (await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()))).Single();

        Assert.That(work.Habits.Select(x => (x.Title, x.DisplayMetric, x.TargetQuantity, x.Duration)), Is.EqualTo(new[]
        {
            ("Water", DisplayMetric.Quantity, 2.5, (TimeOnly?)null),
            ("Read", DisplayMetric.Time, 1.0, new TimeOnly(0, 30)),
            ("Run", DisplayMetric.Repetitions, 3.0, (TimeOnly?)null)
        }));
    }

    [Test]
    public async Task Tsv_Read_HabitWithBlankDisplayMetricAndTargetQuantity_CountsOneRepetition()
    {
        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(ToStream(
            TsvHeader + "\n" +
            "Habit\tHealth\tRun\t\tMedium\t\t\t1\t1\tDay\t\t\t7\n" +
            "Habit\tHealth\tSwim\t\tMedium\t\t\t1\t1\tDay\tQuantity\t\t8\n"));

        Assert.That(categories.Single().Habits.Select(x => (x.Title, x.DisplayMetric, x.TargetQuantity)), Is.EqualTo(new[]
        {
            ("Run", DisplayMetric.Repetitions, 1.0),
            ("Swim", DisplayMetric.Quantity, 1.0)
        }));
    }

    [Test]
    public async Task Tsv_Read_TheExampleFixture_HasEveryNoteTaskAndHabit()
    {
        using FileStream file = File.OpenRead(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "Examples", "example.tsv"));

        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(file);

        Assert.Multiple(() =>
        {
            Assert.That(categories.Select(x => x.Title), Is.EqualTo(new[] { "Welcome", "Examples", "Work", "Personal Development", "Health & Fitness" }));
            Assert.That(categories.SelectMany(x => x.Notes).Select(x => x.Title), Is.EqualTo(new[] { "Welcome!", "Markdown example", "Extended Markdown example", "Meeting Notes", "Book Summary: Atomic Habits", "Diet Plan" }));
            Assert.That(categories.SelectMany(x => x.Tasks).Select(x => (x.Title, x.Items!.Count)), Is.EqualTo(new[] { ("Prepare Project Report", 3), ("Complete Online Course", 2), ("Grocery Shopping", 3) }));
            Assert.That(categories.SelectMany(x => x.Habits).Select(x => (x.Title, x.Items!.Count)), Is.EqualTo(new[] { ("Daily Code Review", 2), ("Morning Meditation", 2), ("Daily Exercise Routine", 3) }));
            Assert.That(categories[1].Notes[0].Content, Does.Contain("\n    indented\n    code\n    block\n"));
        });
    }

    [Test]
    public async Task Tsv_Read_FileWithoutTheIdColumn_IsRejected()
    {
        Stream file = ToStream(
            "ContentType\tCategory\tTitle\tContent\tPriority\tDuration\tPlannedAt\tRepeatCount\tRepeatInterval\tRepeatPeriod\tDisplayMetric\tTargetQuantity\n" +
            "Note\tWork\tMeeting\tAgenda\tHigh\t\t\t\t\t\t\t\n");

        await Assert.ThrowsAsync<InvalidDataException>(() => new TsvImportExport(_clientState).ReadDataFile(file));
    }

    [Test]
    public async Task Tsv_DurationWithSeconds_ExportsAndReadsBackUnchanged()
    {
        StoreWorkCategory(habits: [new HabitEntity { Id = 3, CategoryId = 1, Title = "Long timer", RepeatCount = 1, RepeatInterval = 1, Duration = new TimeOnly(23, 59, 59) }]);

        TsvImportExport tsv = new(_clientState);

        List<CategoryModel> categories = await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()));

        Assert.That(categories.Single().Habits.Single().Duration, Is.EqualTo(new TimeOnly(23, 59, 59)));
    }

    [Test]
    public async Task Tsv_TwoNotesWithTheSameTitle_ExportAndReadBackAsTwo()
    {
        StoreWorkCategory(notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Idea", Content = "first" }, new NoteEntity { Id = 2, CategoryId = 1, Title = "Idea", Content = "second" }]);

        TsvImportExport tsv = new(_clientState);

        List<CategoryModel> categories = await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()));

        Assert.That(categories.Single().Notes.Select(x => x.Content), Is.EqualTo(new[] { "first", "second" }));
    }

    [Test]
    public async Task Tsv_TwoTasksAndTwoHabitsWithTheSameTitle_ExportAndReadBackWithTheirOwnItems()
    {
        StoreWorkCategory(
            tasks: [new TaskEntity { Id = 1, CategoryId = 1, Title = "Pack" }, new TaskEntity { Id = 2, CategoryId = 1, Title = "Pack" }],
            habits: [new HabitEntity { Id = 3, CategoryId = 1, Title = "Run", RepeatCount = 1, RepeatInterval = 1 }, new HabitEntity { Id = 4, CategoryId = 1, Title = "Run", RepeatCount = 2, RepeatInterval = 3 }],
            items: [new ItemEntity { Id = 5, ParentId = 1, Title = "Socks" }, new ItemEntity { Id = 6, ParentId = 2, Title = "Shirt" }, new ItemEntity { Id = 7, ParentId = 2, Title = "Hat" }, new ItemEntity { Id = 8, ParentId = 4, Title = "Shoes" }]);

        TsvImportExport tsv = new(_clientState);

        CategoryModel work = (await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()))).Single();

        Assert.Multiple(() =>
        {
            Assert.That(work.Tasks.Select(x => x.Items?.Select(i => i.Title).ToArray()), Is.EqualTo(new[] { new[] { "Socks" }, new[] { "Shirt", "Hat" } }));
            Assert.That(work.Habits.Select(x => (x.RepeatCount, x.RepeatInterval)), Is.EqualTo(new[] { (1, 1), (2, 3) }));
            Assert.That(work.Habits.Select(x => x.Items?.Select(i => i.Title).ToArray()), Is.EqualTo(new[] { null, new[] { "Shoes" } }));
        });
    }

    [Test]
    public async Task Tsv_TabsQuotesAndSpacesInTitlesContentAndItems_ExportAndReadBack()
    {
        StoreWorkCategory(
            notes: [new NoteEntity { Id = 1, CategoryId = 1, Title = "Say \"hi\"", Content = "\"Quoted\" start\n  two leading spaces\nends in a quote\"\ntab\there" }],
            tasks: [new TaskEntity { Id = 2, CategoryId = 1, Title = "Plan\tA" }],
            items: [new ItemEntity { Id = 3, ParentId = 2, Title = "Buy \"milk\"\tand bread" }]);

        TsvImportExport tsv = new(_clientState);

        CategoryModel work = (await tsv.ReadDataFile(ToStream(await tsv.GetDataExportFileString()))).Single();

        Assert.Multiple(() =>
        {
            Assert.That(work.Notes.Select(x => (x.Title, x.Content)), Is.EqualTo(new[] { ("Say \"hi\"", "\"Quoted\" start\n  two leading spaces\nends in a quote\"\ntab\there") }));
            Assert.That(work.Tasks.Single().Title, Is.EqualTo("Plan\tA"));
            Assert.That(work.Tasks.Single().Items!.Select(x => x.Title), Is.EqualTo(new[] { "Buy \"milk\"\tand bread" }));
        });
    }

    [Test]
    public async Task Tsv_Read_RowsGroupByIdNotByTitle()
    {
        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(ToStream(
            TsvHeader + "\n" +
            "Note\tWork\tIdea\tfirst\tNone\t\t\t\t\t\t\t\t7\n" +
            "Note\tWork\tIdea\tsecond\tNone\t\t\t\t\t\t\t\t8\n" +
            "Note\tWork\tRenamed\tthird\tNone\t\t\t\t\t\t\t\t7\n"));

        Assert.That(categories.Single().Notes.Select(x => (x.Title, x.Content)), Is.EqualTo(new[] { ("Idea", "first\nthird"), ("Idea", "second") }));
    }

    [Test]
    public async Task Tsv_Read_TheSameIdInTwoCategories_IsTwoNotes()
    {
        List<CategoryModel> categories = await new TsvImportExport(_clientState).ReadDataFile(ToStream(
            TsvHeader + "\n" +
            "Note\tWork\tIdea\tfirst\tNone\t\t\t\t\t\t\t\t7\n" +
            "Note\tHome\tIdea\tsecond\tNone\t\t\t\t\t\t\t\t7\n"));

        Assert.That(categories.Select(x => (x.Title, x.Notes.Single().Content)), Is.EqualTo(new[] { ("Work", "first"), ("Home", "second") }));
    }
}
