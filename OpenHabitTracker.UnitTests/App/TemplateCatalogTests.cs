using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Localization;
using System.Text.Json;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class TemplateCatalogTests
{
    private static readonly string _resources = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenHabitTracker", "Localization", "Resources");

    private static IEnumerable<HabitTemplate> Habits => TemplateCatalog.Categories.SelectMany(x => x.Habits);

    private static IEnumerable<TaskTemplate> Tasks => TemplateCatalog.Categories.SelectMany(x => x.Tasks);

    private static Dictionary<string, string> ReadFile(string name) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(_resources, name)))!;

    // Every text the catalog translates through its own files: titles, checklist items and rule names.
    private static HashSet<string> CatalogTexts() =>
    [
        .. Habits.Select(x => x.Title),
        .. Habits.Select(x => x.Rule),
        .. Tasks.Select(x => x.Title),
        .. Tasks.SelectMany(x => x.Items)
    ];

    private static IEnumerable<TestCaseData> Languages() =>
        Loc.Cultures.Keys.Select(code => new TestCaseData(code).SetArgDisplayNames(code));

    [Test]
    public void FirstSet_HasTheChosenCounts()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TemplateCatalog.Categories, Has.Count.EqualTo(7));
            Assert.That(Habits.Count(), Is.EqualTo(35));
            Assert.That(Habits.Count(x => x.DisplayMetric == DisplayMetric.Repetitions), Is.EqualTo(23));
            Assert.That(Habits.Count(x => x.DisplayMetric == DisplayMetric.Time), Is.EqualTo(10));
            Assert.That(Habits.Count(x => x.DisplayMetric == DisplayMetric.Quantity), Is.EqualTo(2));
            Assert.That(Tasks.Count(), Is.EqualTo(10));
            Assert.That(Habits.Select(x => x.Rule).Distinct().Count(), Is.EqualTo(14));
        });
    }

    [Test]
    public void FirstSet_NoCategoryIsEmptyAndNoTitleRepeats()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TemplateCatalog.Categories.Where(x => x.Habits.Count + x.Tasks.Count == 0), Is.Empty);
            Assert.That(TemplateCatalog.Categories.Select(x => x.Title), Is.Unique);
            Assert.That(Habits.Select(x => x.Title), Is.Unique);
            Assert.That(Tasks.Select(x => x.Title), Is.Unique);
            Assert.That(Tasks.Where(x => x.Items.Count == 0), Is.Empty);
        });
    }

    [Test]
    public void Rules_CountAndIntervalAreAtLeastOne()
    {
        Assert.That(Habits.Where(x => x.RepeatCount < 1 || x.RepeatInterval < 1).Select(x => x.Title), Is.Empty);
    }

    // The tree shows the name, so two names for one rule or one name for two rules would mislead.
    [Test]
    public void Rules_EqualRulesHaveOneNameAndDifferentRulesDifferentNames()
    {
        List<string> namesOfOneRule = Habits
            .GroupBy(x => (x.RepeatCount, x.RepeatInterval, x.RepeatPeriod, x.Weekdays, x.MonthDays))
            .Where(g => g.Select(x => x.Rule).Distinct().Count() > 1)
            .Select(g => string.Join(", ", g.Select(x => x.Rule).Distinct()))
            .ToList();

        List<string> rulesOfOneName = Habits
            .GroupBy(x => x.Rule)
            .Where(g => g.Select(x => (x.RepeatCount, x.RepeatInterval, x.RepeatPeriod, x.Weekdays, x.MonthDays)).Distinct().Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(namesOfOneRule, Is.Empty);
            Assert.That(rulesOfOneName, Is.Empty);
        });
    }

    [Test]
    public void Rules_WithNamedDays_CountTheirDays()
    {
        List<HabitTemplate> scheduled = Habits.Where(x => x.Weekdays != Weekdays.None || x.MonthDays != 0).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(scheduled.Select(x => x.Title), Is.EquivalentTo(new[] { "Strength training", "A day without screens", "Weekly review", "Review the budget" }));

            foreach (HabitTemplate habit in scheduled)
            {
                RepeatRule rule = new(habit.RepeatPeriod, habit.RepeatInterval, new DateTime(2026, 1, 1), habit.Weekdays, habit.MonthDays);

                Assert.That(HabitSchedule.HasSchedule(rule), Is.True, habit.Title);
                Assert.That(habit.RepeatCount, Is.EqualTo(HabitSchedule.GetNamedDayCount(rule)), habit.Title);
            }
        });
    }

    [Test]
    public void Habits_DurationAndTargetAreAboveZeroAndNeverBoth()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Habits.Where(x => x.Duration is TimeOnly duration && duration == TimeOnly.MinValue).Select(x => x.Title), Is.Empty);
            Assert.That(Habits.Where(x => x.TargetQuantity <= 0).Select(x => x.Title), Is.Empty);
            Assert.That(Habits.Where(x => x.Duration is not null && x.TargetQuantity is not null).Select(x => x.Title), Is.Empty);
        });
    }

    [Test]
    public void EnglishFile_HoldsExactlyTheCatalogTextsAsTheirOwnValues()
    {
        Dictionary<string, string> english = ReadFile("TemplateCatalog-en.json");

        Assert.Multiple(() =>
        {
            Assert.That(english.Keys, Is.EquivalentTo(CatalogTexts()));
            Assert.That(english.Where(x => x.Key != x.Value).Select(x => x.Key), Is.Empty);
        });
    }

    [Test]
    public void CategoryTitles_AreKeysOfTheSharedFile()
    {
        Dictionary<string, string> shared = ReadFile("en.json");

        Assert.That(TemplateCatalog.Categories.Select(x => x.Title).Where(x => !shared.ContainsKey(x)), Is.Empty);
    }

    // Already added compares translated titles, so two templates with one text would mark each other.
    [TestCaseSource(nameof(Languages))]
    public void LanguageFile_GivesEveryTemplateItsOwnText(string code)
    {
        Dictionary<string, string> catalog = ReadFile($"TemplateCatalog-{code}.json");
        Dictionary<string, string> shared = ReadFile($"{code}.json");

        static IEnumerable<string> Repeated(IEnumerable<string> texts) =>
            texts.GroupBy(x => x.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);

        Assert.Multiple(() =>
        {
            Assert.That(Repeated(Habits.Select(x => catalog[x.Title])), Is.Empty, "habits");
            Assert.That(Repeated(Tasks.Select(x => catalog[x.Title])), Is.Empty, "tasks");
            Assert.That(Repeated(Habits.Select(x => x.Rule).Distinct().Select(x => catalog[x])), Is.Empty, "rules");
            Assert.That(Repeated(TemplateCatalog.Categories.Select(x => shared[x.Title])), Is.Empty, "categories");

            foreach (TaskTemplate task in Tasks)
                Assert.That(Repeated(task.Items.Select(x => catalog[x])), Is.Empty, task.Title);
        });
    }

    [TestCaseSource(nameof(Languages))]
    public void LanguageFile_HasNoEmptyOrPaddedText(string code)
    {
        Dictionary<string, string> catalog = ReadFile($"TemplateCatalog-{code}.json");

        Assert.That(catalog.Where(x => string.IsNullOrWhiteSpace(x.Value) || x.Value != x.Value.Trim()).Select(x => x.Key), Is.Empty);
    }
}
