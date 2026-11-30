using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.CRUD;

// Prerequisite: publish OpenHabitTracker.Blazor.Wasm to IIS at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The template tree in the Data sidebar. Categories in catalog order: Health, Sports, Mind, Household, Work, Social, Finance.
// Sports holds Take a walk, Stretch, Strength training, Run, Yoga, Swim and the task Pack for a day hike.
[TestFixture]
public class TemplateTests : BaseTest
{
    private const string Run = "#template-habit-1-3";

    [SetUp]
    public async Task SetUp()
    {
        await GotoAsync();
    }

    private ILocator Disclosure(string category) => Page.Locator($"button[aria-expanded][aria-label='{category}']");

    private ILocator CategoryBox(int index) => Page.Locator("[data-data-step-3]").Nth(index).Locator("input[type='checkbox']");

    private ILocator AddButton() => Page.Locator("[data-data-step-6]");

    private async Task OpenTreeAsync()
    {
        await OpenSidebarAsync("bi-database");
        await Page.Locator("[data-data-step-2]").ClickAsync();
        await Expect(Disclosure("Health")).ToBeVisibleAsync();
    }

    private async Task AddAsync(string count)
    {
        await Expect(AddButton()).ToHaveTextAsync($"Add ({count})");
        await AddButton().ClickAsync();
        await Expect(AddButton()).ToHaveTextAsync("Add (0)");
    }

    private Task WaitForStoredAsync(string store, int count) =>
        WaitForIndexedDbAsync(store, $"items => items.length == {count}");

    private async Task ReloadAsync()
    {
        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
    }

    private async Task<string[]> HabitTitlesAsync()
    {
        await NavigateToAsync("[data-main-step-5]");
        await Expect(Page.Locator("button.btn-plain.input-group")).ToBeVisibleAsync();

        return [.. (await Page.Locator("[data-habits-step-2]").AllTextContentsAsync()).Select(x => x.Trim()).Order()];
    }

    [Test]
    public async Task Add_OneCategoryAndOneItemOfAnother_AreInTheListsAndAlreadyAddedAfterAReload()
    {
        await OpenTreeAsync();

        await CategoryBox(6).CheckAsync();
        await Disclosure("Sports").ClickAsync();
        await Page.Locator(Run).CheckAsync();
        await AddAsync("4");

        await WaitForStoredAsync("HabitEntity", 4);
        await CloseSidebarAsync();

        Assert.That(await HabitTitlesAsync(), Is.EqualTo(new[] { "Check subscriptions", "File the tax return", "Review the budget", "Run" }));

        await ReloadAsync();

        Assert.That(await HabitTitlesAsync(), Is.EqualTo(new[] { "Check subscriptions", "File the tax return", "Review the budget", "Run" }));

        await OpenTreeAsync();
        await Disclosure("Sports").ClickAsync();

        await Expect(Page.Locator(Run)).ToBeDisabledAsync();
        await Expect(Page.Locator(Run)).ToBeCheckedAsync();
        await Expect(Page.Locator($"label[for='{Run[1..]}']")).ToContainTextAsync("Already added");
        await Expect(CategoryBox(6)).ToBeDisabledAsync();
        await Expect(Page.Locator("#template-habit-1-4")).ToBeEnabledAsync();
    }

    [Test]
    public async Task Add_EveryItem_IsThereAfterAReload()
    {
        await OpenTreeAsync();

        for (int i = 0; i < 7; i++)
            await CategoryBox(i).CheckAsync();

        await AddAsync("45");

        await WaitForStoredAsync("HabitEntity", 35);
        await WaitForStoredAsync("TaskEntity", 10);

        await ReloadAsync();

        Assert.That(await HabitTitlesAsync(), Has.Length.EqualTo(35));

        await NavigateToAsync("[data-main-step-4]");
        await Expect(Page.Locator("[data-tasks-step-2]")).ToHaveCountAsync(10);

        await OpenTreeAsync();

        for (int i = 0; i < 7; i++)
            await Expect(CategoryBox(i)).ToBeDisabledAsync();

        await Expect(AddButton()).ToBeDisabledAsync();
    }

    [Test]
    public async Task Add_CategoriesOff_TheItemsHaveNoCategoryAfterAReload()
    {
        await OpenTreeAsync();

        await Page.Locator("[data-data-step-5] input").UncheckAsync();
        await Disclosure("Sports").ClickAsync();
        await Page.Locator(Run).CheckAsync();
        await AddAsync("1");

        await WaitForIndexedDbAsync("HabitEntity", "habits => habits.some(h => (h.title ?? h.Title) == 'Run' && (h.categoryId ?? h.CategoryId) == 0)");
        await CloseSidebarAsync();

        await ReloadAsync();
        await EnableGroupedByCategoryAsync();
        await NavigateToAsync("[data-main-step-5]");

        ILocator uncategorized = Page.Locator("button.btn-plain small").Filter(new LocatorFilterOptions { HasText = "Uncategorized" });

        await Expect(uncategorized).ToHaveCountAsync(1);
        await Expect(Page.Locator("button.btn-plain small").Filter(new LocatorFilterOptions { HasText = "Sports" })).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-habits-step-2]")).ToHaveTextAsync(["Run"]);
    }

    [Test]
    public async Task Add_HabitDeletedAfterTheAdd_CanBeAddedAgain()
    {
        await OpenTreeAsync();
        await Disclosure("Sports").ClickAsync();
        await Page.Locator(Run).CheckAsync();
        await AddAsync("1");
        await CloseSidebarAsync();

        await NavigateToAsync("[data-main-step-5]");
        await Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = "Run" }).ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
        await Page.Locator("#habit-component [data-habits-step-10]").ClickAsync();
        await Expect(Page.Locator("[data-habits-step-2]")).ToHaveCountAsync(0);

        await OpenTreeAsync();
        await Disclosure("Sports").ClickAsync();

        await Expect(Page.Locator(Run)).ToBeEnabledAsync();
        await Expect(Page.Locator(Run)).Not.ToBeCheckedAsync();

        await Page.Locator(Run).CheckAsync();
        await AddAsync("1");

        await WaitForIndexedDbAsync("HabitEntity", "habits => habits.filter(h => (h.title ?? h.Title) == 'Run' && !(h.isDeleted ?? h.IsDeleted)).length == 1");
        await CloseSidebarAsync();

        Assert.That(await HabitTitlesAsync(), Is.EqualTo(new[] { "Run" }));
    }

    // Everything here is done with Tab, Shift+Tab and Space, from the first disclosure button on.
    [Test]
    public async Task Tree_TabAndSpaceAlone_OpenTickMixAndAdd()
    {
        await OpenTreeAsync();
        await Disclosure("Health").FocusAsync();

        await Page.Keyboard.PressAsync("Space");
        await Expect(Disclosure("Health")).ToHaveAttributeAsync("aria-expanded", "true");

        await Page.Keyboard.PressAsync("Tab");
        await Expect(CategoryBox(0)).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Tab");
        await Expect(Page.Locator("#template-habit-0-0")).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Space");
        await Expect(Page.Locator("#template-habit-0-0")).ToBeCheckedAsync();
        await Expect(AddButton()).ToHaveTextAsync("Add (1)");

        Assert.That(await CategoryBox(0).EvaluateAsync<bool>("box => box.indeterminate"), Is.True);

        await Page.Keyboard.PressAsync("Shift+Tab");
        await Expect(CategoryBox(0)).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Space");
        await Expect(AddButton()).ToHaveTextAsync("Add (8)");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await CategoryBox(0).EvaluateAsync<bool>("box => box.indeterminate"), Is.False);
            Assert.That(await CategoryBox(0).EvaluateAsync<bool>("box => box.checked"), Is.True);
        });

        for (int i = 0; i < 100 && !await AddButton().EvaluateAsync<bool>("button => button === document.activeElement"); i++)
            await Page.Keyboard.PressAsync("Tab");

        await Expect(AddButton()).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Space");

        await WaitForStoredAsync("HabitEntity", 7);
        await WaitForStoredAsync("TaskEntity", 1);
        await Expect(CategoryBox(0)).ToBeDisabledAsync();
    }

    [Test]
    public async Task Tree_OnAPhone_FitsTheWidthAndAdds()
    {
        await Page.SetViewportSizeAsync(384, 800);
        await GotoAsync();

        await OpenTreeAsync();
        await Disclosure("Health").ClickAsync();
        await Disclosure("Sports").ClickAsync();
        await Page.Locator(Run).CheckAsync();

        bool overflows = await Page.Locator("#sidebar-container").EvaluateAsync<bool>("sidebar => sidebar.scrollWidth > sidebar.clientWidth");

        await AddButton().ScrollIntoViewIfNeededAsync();
        await Expect(AddButton()).ToBeInViewportAsync();
        await AddAsync("1");

        await WaitForStoredAsync("HabitEntity", 1);
        await Expect(Page.Locator(Run)).ToBeDisabledAsync();

        Assert.That(overflows, Is.False);
    }
}
