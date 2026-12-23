using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.UnitTests.Components;

// The tree over the real services and store. The plain localizer gives every category title as its key,
// and the catalog texts come from the English file.
[TestFixture]
[SetUICulture("en")]
[SetCulture("en-US")]
public class TemplatesComponentTests
{
    private AppTestContext _app = null!;
    private int _added;
    private List<bool> _openChanges = null!;

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();
        _added = 0;
        _openChanges = [];
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private IRenderedComponent<TemplatesComponent> Render() =>
        _app.Ctx.Render<TemplatesComponent>(parameters => parameters
            .Add(p => p.OnAdded, () => _added++)
            .Add(p => p.HasOpenCategoryChanged, (bool open) => _openChanges.Add(open)));

    private static int CategoryIndex(string category) =>
        TemplateCatalog.Categories.Select((x, i) => (x, i)).Single(x => x.x.Title == category).i;

    private static string ItemId(string title)
    {
        for (int c = 0; c < TemplateCatalog.Categories.Count; c++)
        {
            TemplateCategory category = TemplateCatalog.Categories[c];

            for (int h = 0; h < category.Habits.Count; h++)
                if (category.Habits[h].Title == title)
                    return $"template-habit-{c}-{h}";

            for (int t = 0; t < category.Tasks.Count; t++)
                if (category.Tasks[t].Title == title)
                    return $"template-task-{c}-{t}";
        }

        throw new ArgumentException(title);
    }

    private static IElement DisclosureButton(IRenderedComponent<TemplatesComponent> cut, string category) =>
        cut.FindAll("button[aria-expanded]")[CategoryIndex(category)];

    private static void Open(IRenderedComponent<TemplatesComponent> cut, string category) => DisclosureButton(cut, category).Click();

    private static IElement CategoryBox(IRenderedComponent<TemplatesComponent> cut, string category) =>
        cut.FindAll("[data-data-step-4] input[type='checkbox']")[CategoryIndex(category)];

    private static string CategoryCount(IRenderedComponent<TemplatesComponent> cut, string category) =>
        cut.FindAll("[data-data-step-4] label small")[CategoryIndex(category)].TextContent;

    private static IElement Item(IRenderedComponent<TemplatesComponent> cut, string title) => cut.Find($"#{ItemId(title)}");

    // The title, then the rule or the checklist, then "Already added", each separated by one space.
    private static string ItemText(IRenderedComponent<TemplatesComponent> cut, string title) =>
        string.Join(" ", cut.Find($"label[for='{ItemId(title)}']").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IElement AddButton(IRenderedComponent<TemplatesComponent> cut) => cut.Find("[data-data-step-7]");

    private static void Tick(IRenderedComponent<TemplatesComponent> cut, string title, bool tick = true) => Item(cut, title).Change(tick);

    private async Task<ClientState> Seed(params CategoryModel[] categories)
    {
        ClientState clientState = await _app.Start();

        if (categories.Length > 0)
            await clientState.AddUserData([.. categories]);

        return clientState;
    }

    [Test]
    public async Task Render_ListsNotLoaded_ShowsTheTreeOnlyOnceBothAre()
    {
        TaskCompletionSource gate = new();

        _app.InterceptStore((method, _, target) => method.Name == nameof(IDataAccess.GetTasks) && !gate.Task.IsCompleted
            ? WaitThen(gate.Task, target.GetTasks)
            : null);
        await _app.Start();

        IRenderedComponent<TemplatesComponent> cut = Render();

        int buttonsWhileLoading = cut.FindAll("button").Count;

        gate.SetResult();

        cut.WaitForAssertion(() => Assert.That(cut.FindAll("button[aria-expanded]"), Has.Count.EqualTo(7)));

        Assert.That(buttonsWhileLoading, Is.EqualTo(0));
    }

    private static async Task<IReadOnlyList<TaskEntity>> WaitThen(Task gate, Func<Task<IReadOnlyList<TaskEntity>>> call)
    {
        await gate;
        return await call();
    }

    [Test]
    public async Task Render_AllCategoriesCollapsed_OpeningOneShowsItsItemsWithTheirRules()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();

        bool allCollapsed = cut.FindAll("button[aria-expanded]").All(x => x.GetAttribute("aria-expanded") == "false");
        int itemsBefore = cut.FindAll("li.form-check").Count;

        Open(cut, "Health");
        Open(cut, "Sports");

        Assert.Multiple(() =>
        {
            Assert.That(allCollapsed, Is.True);
            Assert.That(itemsBefore, Is.EqualTo(0));
            Assert.That(DisclosureButton(cut, "Health").GetAttribute("aria-expanded"), Is.EqualTo("true"));
            Assert.That(cut.FindAll("li.form-check"), Has.Count.EqualTo(8 + 7));
            Assert.That(ItemText(cut, "Drink water (glasses)"), Is.EqualTo("Drink water (glasses) Every day (8)"));
            Assert.That(ItemText(cut, "Brush teeth"), Is.EqualTo("Brush teeth Twice a day"));
            Assert.That(ItemText(cut, "Strength training"), Is.EqualTo("Strength training Mon, Wed, Fri (0:45)"));
            Assert.That(ItemText(cut, "Take a walk"), Is.EqualTo("Take a walk Every day (0:30)"));
            Assert.That(ItemText(cut, "Prepare for a doctor's visit"), Is.EqualTo("Prepare for a doctor's visit Write down the symptoms, List the medicines, Write down the questions, Insurance card"));
            Assert.That(cut.FindAll("li.form-check label").Take(8).Select(x => x.GetAttribute("for")), Is.EqualTo(Enumerable.Range(0, 7).Select(i => $"template-habit-0-{i}").Append("template-task-0-0")));
        });
    }

    [Test]
    public async Task Open_ClosingAndReopening_KeepsTheTicksAndReportsTheFirstOpenAndTheLastClose()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();

        Open(cut, "Sports");
        Tick(cut, "Run");
        Open(cut, "Health");
        Open(cut, "Sports");
        Open(cut, "Health");
        Open(cut, "Sports");

        Assert.Multiple(() =>
        {
            Assert.That(Item(cut, "Run").HasAttribute("checked"), Is.True);
            Assert.That(CategoryCount(cut, "Sports"), Is.EqualTo("(1)"));
            Assert.That(_openChanges, Is.EqualTo(new[] { true, false, true }));
        });
    }

    [Test]
    public async Task AlreadyAdded_MarksLiveItemsAndOpenTasksOnly()
    {
        await Seed(
            new CategoryModel
            {
                Title = "Other",
                Habits =
                [
                    new HabitModel { Title = "Run", TimesDone = [] },
                    new HabitModel { Title = "Swim", IsDeleted = true, TimesDone = [] },
                    new HabitModel { Title = "  take a WALK ", TimesDone = [] },
                    new HabitModel { Title = "Check the car", TimesDone = [] }
                ],
                Tasks =
                [
                    new TaskModel { Title = "Packing list" },
                    new TaskModel { Title = "Before a trip", CompletedAt = DateTime.Now },
                    new TaskModel { Title = "Stretch" }
                ]
            });

        IRenderedComponent<TemplatesComponent> cut = Render();

        Open(cut, "Sports");
        Open(cut, "Household");

        bool IsAdded(string title) => Item(cut, title).HasAttribute("disabled") && Item(cut, title).HasAttribute("checked") && ItemText(cut, title).EndsWith("Already added");

        Assert.Multiple(() =>
        {
            Assert.That(IsAdded("Run"), Is.True, "live habit in another category");
            Assert.That(IsAdded("Take a walk"), Is.True, "another case and padding");
            Assert.That(IsAdded("Packing list"), Is.True, "open task");
            Assert.That(IsAdded("Swim"), Is.False, "habit in the trash");
            Assert.That(IsAdded("Before a trip"), Is.False, "completed task");
            Assert.That(IsAdded("Stretch"), Is.False, "a task with a habit's title");
            Assert.That(IsAdded("Check the car"), Is.False, "a habit with a task's title");
            Assert.That(Item(cut, "Swim").HasAttribute("disabled"), Is.False);
        });
    }

    [Test]
    public async Task CategoryBox_ClickFromNoneMixedAndAll_TicksAllThenClears()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");

        CategoryBox(cut, "Sports").Change(true);
        string fromNone = CategoryCount(cut, "Sports");

        CategoryBox(cut, "Sports").Change(false);
        string fromAll = CategoryCount(cut, "Sports");

        Tick(cut, "Run");
        CategoryBox(cut, "Sports").Change(true);
        string fromMixed = CategoryCount(cut, "Sports");

        Assert.Multiple(() =>
        {
            Assert.That(fromNone, Is.EqualTo("(7)"));
            Assert.That(fromAll, Is.EqualTo("(0)"));
            Assert.That(fromMixed, Is.EqualTo("(7)"));
            Assert.That(cut.FindAll("#template-habit-1-0, #template-habit-1-1, #template-habit-1-2, #template-habit-1-3, #template-habit-1-4, #template-habit-1-5, #template-task-1-0").All(x => x.HasAttribute("checked")), Is.True);
        });
    }

    [Test]
    public async Task CategoryBox_ShowsTheStateOfTheItemsThatCanBeAdded()
    {
        await Seed(new CategoryModel { Title = "Finance", Habits = [new HabitModel { Title = "Review the budget", TimesDone = [] }, new HabitModel { Title = "Check subscriptions", TimesDone = [] }, new HabitModel { Title = "File the tax return", TimesDone = [] }] });

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");

        bool noneTicked = CategoryBox(cut, "Sports").HasAttribute("checked");

        Tick(cut, "Run");
        bool someTicked = CategoryBox(cut, "Sports").HasAttribute("checked");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(noneTicked, Is.False);
            // Mixed renders checked and sets the indeterminate property.
            Assert.That(someTicked, Is.True);
            await _app.JsInterop.Received().SetElementProperty(Arg.Any<Microsoft.AspNetCore.Components.ElementReference>(), "indeterminate", true);
            Assert.That(CategoryBox(cut, "Finance").HasAttribute("disabled"), Is.True);
            Assert.That(CategoryBox(cut, "Finance").HasAttribute("checked"), Is.True);
            Assert.That(CategoryBox(cut, "Sports").HasAttribute("disabled"), Is.False);
        });
    }

    [Test]
    public async Task CategoryBox_WithOneItemAlreadyAdded_TicksOnlyTheRestAndAddsThem()
    {
        await Seed(new CategoryModel { Title = "Sports", Habits = [new HabitModel { Title = "Run", TimesDone = [] }] });

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");

        CategoryBox(cut, "Sports").Change(true);
        string count = AddButton(cut).TextContent;

        await AddButton(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(count, Is.EqualTo("Add (6)"));
            Assert.That((await _app.Store.GetHabits()).Count(x => x.Title == "Run"), Is.EqualTo(1));
            Assert.That(await _app.Store.GetHabits(), Has.Count.EqualTo(6));
            Assert.That(await _app.Store.GetTasks(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task AddButton_CountsTheTicksOfAllCategoriesAndIsDisabledAtZero()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();

        bool disabledAtZero = AddButton(cut).HasAttribute("disabled");
        string textAtZero = AddButton(cut).TextContent;

        Open(cut, "Sports");
        Open(cut, "Household");
        Tick(cut, "Run");
        Tick(cut, "Vacuum");
        Tick(cut, "Packing list");
        Tick(cut, "Packing list", tick: false);

        Assert.Multiple(() =>
        {
            Assert.That(disabledAtZero, Is.True);
            Assert.That(textAtZero, Is.EqualTo("Add (0)"));
            Assert.That(AddButton(cut).TextContent, Is.EqualTo("Add (2)"));
            Assert.That(AddButton(cut).HasAttribute("disabled"), Is.False);
        });
    }

    [Test]
    public async Task CreateCategories_OffThenOnAgain_AddsWithoutAndThenWithTheCategory()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");

        bool onAtFirst = cut.Find("[data-data-step-6] input").HasAttribute("checked");

        cut.Find("[data-data-step-6] input").Change(false);
        Tick(cut, "Run");
        await AddButton(cut).ClickAsync(new MouseEventArgs());

        long runCategory = (await _app.Store.GetHabits()).Single().CategoryId;

        cut.Find("[data-data-step-6] input").Change(true);
        Tick(cut, "Yoga");
        await AddButton(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(onAtFirst, Is.True);
            Assert.That(runCategory, Is.EqualTo(0));
            Assert.That((await _app.Store.GetCategories()).Select(x => x.Title), Is.EqualTo(new[] { "Sports" }));
            Assert.That((await _app.Store.GetHabits()).Single(x => x.Title == "Yoga").CategoryId, Is.Not.EqualTo(0));
        });
    }

    [Test]
    public async Task CreateCategories_IsOnAgainInANewTree()
    {
        await Seed();

        Render().Find("[data-data-step-6] input").Change(false);

        Assert.That(Render().Find("[data-data-step-6] input").HasAttribute("checked"), Is.True);
    }

    [Test]
    public async Task Add_StoresExactlyTheTickedItemsAndMarksThemAdded()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");
        Open(cut, "Household");
        Tick(cut, "Run");
        Tick(cut, "Packing list");

        await AddButton(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _app.Store.GetHabits()).Select(x => x.Title), Is.EqualTo(new[] { "Run" }));
            Assert.That((await _app.Store.GetTasks()).Select(x => x.Title), Is.EqualTo(new[] { "Packing list" }));
            Assert.That((await _app.Store.GetCategories()).Select(x => x.Title), Is.EquivalentTo(new[] { "Sports", "Household" }));
            Assert.That(AddButton(cut).TextContent, Is.EqualTo("Add (0)"));
            Assert.That(Item(cut, "Run").HasAttribute("disabled"), Is.True);
            Assert.That(Item(cut, "Packing list").HasAttribute("disabled"), Is.True);
            Assert.That(_added, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Add_ClickedTwiceWhileTheStoreWaits_AddsOnce()
    {
        TaskCompletionSource gate = new();

        _app.InterceptStore((method, args, target) => method.Name == nameof(IDataAccess.AddHabits)
            ? AddAfter(gate.Task, () => target.AddHabits((IReadOnlyList<HabitEntity>)args![0]!))
            : null);
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");
        Tick(cut, "Run");

        Task first = AddButton(cut).ClickAsync(new MouseEventArgs());

        bool disabledWhileAdding = AddButton(cut).HasAttribute("disabled");
        string countWhileAdding = AddButton(cut).TextContent;

        Task second = AddButton(cut).ClickAsync(new MouseEventArgs());

        gate.SetResult();
        await first;
        await second;

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(disabledWhileAdding, Is.True);
            Assert.That(countWhileAdding, Is.EqualTo("Add (0)"));
            Assert.That(await _app.Store.GetHabits(), Has.Count.EqualTo(1));
            Assert.That(_added, Is.EqualTo(1));
        });
    }

    private static async Task AddAfter(Task gate, Func<Task> add)
    {
        await gate;
        await add();
    }

    [Test]
    public async Task Add_TickedHabitThatArrivesInTheListsMeanwhile_IsNotAdded()
    {
        ClientState clientState = await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");
        Open(cut, "Household");
        Tick(cut, "Run");
        Tick(cut, "Vacuum");

        await clientState.AddUserData([new CategoryModel { Title = "Elsewhere", Habits = [new HabitModel { Title = "Run", TimesDone = [] }] }]);
        cut.Render();

        string count = AddButton(cut).TextContent;

        await AddButton(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(count, Is.EqualTo("Add (1)"));
            Assert.That((await _app.Store.GetHabits()).Select(x => x.Title), Is.EquivalentTo(new[] { "Run", "Vacuum" }));
        });
    }

    [Test]
    public async Task AlreadyAdded_DeletedHabitAndCompletedTask_BecomeAvailableAgain()
    {
        ClientState clientState = await Seed(new CategoryModel { Title = "Household", Habits = [new HabitModel { Title = "Vacuum", TimesDone = [] }], Tasks = [new TaskModel { Title = "Packing list" }] });

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Household");

        bool addedBefore = Item(cut, "Vacuum").HasAttribute("disabled") && Item(cut, "Packing list").HasAttribute("disabled");

        clientState.Habits!.Values.Single().IsDeleted = true;
        clientState.Tasks!.Values.Single().CompletedAt = DateTime.Now;
        cut.Render();

        Assert.Multiple(() =>
        {
            Assert.That(addedBefore, Is.True);
            Assert.That(Item(cut, "Vacuum").HasAttribute("disabled"), Is.False);
            Assert.That(Item(cut, "Packing list").HasAttribute("disabled"), Is.False);
        });
    }

    private static IEnumerable<TestCaseData> Failures()
    {
        yield return new TestCaseData(new InvalidOperationException("store")).SetArgDisplayNames("store");
        yield return new TestCaseData(new HttpRequestException("server")).SetArgDisplayNames("server");
        yield return new TestCaseData(new SignedOutException()).SetArgDisplayNames("signed out");
    }

    // The tree catches nothing, so the error page reports the failure, as it does for any other save.
    [TestCaseSource(nameof(Failures))]
    public async Task Add_StoreFails_TheFailureReachesTheErrorBoundary(Exception failure)
    {
        _app.InterceptStore((method, _, _) => method.Name == nameof(IDataAccess.AddHabits) ? Task.FromException(failure) : null);
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Sports");
        Tick(cut, "Run");

        Exception? thrown = await Assert.CatchAsync(() => AddButton(cut).ClickAsync(new MouseEventArgs()));

        Assert.Multiple(() =>
        {
            Assert.That(thrown, Is.SameAs(failure));
            Assert.That(_added, Is.EqualTo(0));
            Assert.That(cut.FindAll("[role='alert']"), Is.Empty);
        });
    }

    [Test]
    public async Task Markup_DisclosureGroupsAndLabels()
    {
        await Seed();

        IRenderedComponent<TemplatesComponent> cut = Render();
        Open(cut, "Mind");

        IElement group = cut.Find("ul[role='group']");
        string? labelledBy = group.GetAttribute("aria-labelledby");

        Assert.Multiple(() =>
        {
            Assert.That(DisclosureButton(cut, "Mind").GetAttribute("aria-expanded"), Is.EqualTo("true"));
            Assert.That(DisclosureButton(cut, "Health").GetAttribute("aria-expanded"), Is.EqualTo("false"));
            Assert.That(DisclosureButton(cut, "Mind").GetAttribute("aria-label"), Is.EqualTo("Mind"));
            Assert.That(cut.Find($"#{labelledBy}").TextContent, Is.EqualTo("Mind"));
            Assert.That(group.QuerySelectorAll("input[type='checkbox']").All(x => cut.FindAll($"label[for='{x.Id}']").Count == 1), Is.True);
            Assert.That(group.QuerySelectorAll("input[type='checkbox']"), Has.Length.EqualTo(6));
        });
    }
}
