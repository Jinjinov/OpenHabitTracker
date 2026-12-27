namespace OpenHabitTracker.EndToEndTests.Search;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

[TestFixture]
public class SearchTests : BaseTest
{
    [SetUp]
    public async Task SetUp()
    {
        await GotoAsync();
        await NavigateToAsync("[data-main-step-3]");
        await LoadExamplesViaUiAsync();
    }

    private async Task OpenSearchAsync()
    {
        await Page.Locator("[data-main-step-6]").ClickAsync();
    }

    [Test]
    public async Task SearchTerm_MatchingTitle_ShowsOnlyMatchingNotes()
    {
        await Expect(Page.Locator("[data-notes-step-2]").Filter(new LocatorFilterOptions { HasText = "Diet Plan" })).ToBeVisibleAsync();
        int totalCount = await Page.Locator("[data-notes-step-2]").CountAsync();

        await OpenSearchAsync();
        await Page.Locator("[data-search-step-1]").FillAsync("Markdown");
        await Expect(Page.Locator("[data-notes-step-2]").Filter(new LocatorFilterOptions { HasText = "Diet Plan" })).ToHaveCountAsync(0);

        int matchingCount = await Page.Locator("[data-notes-step-2]").CountAsync();
        Assert.That(matchingCount, Is.LessThan(totalCount));
        Assert.That(matchingCount, Is.GreaterThan(0));
    }

    [Test]
    public async Task SearchTerm_NoMatch_ShowsEmptyList()
    {
        await OpenSearchAsync();
        await Page.Locator("[data-search-step-1]").FillAsync("xyzzy_no_match_12345");

        await Expect(Page.Locator("[data-notes-step-2]")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task SearchTerm_Clear_ShowsAllNotes()
    {
        await OpenSearchAsync();
        await Page.Locator("[data-search-step-1]").FillAsync("Markdown");
        await Expect(Page.Locator("[data-notes-step-2]").Filter(new LocatorFilterOptions { HasText = "Diet Plan" })).ToHaveCountAsync(0);

        int filteredCount = await Page.Locator("[data-notes-step-2]").CountAsync();

        await Page.Locator("[data-search-step-3]").ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]").Filter(new LocatorFilterOptions { HasText = "Diet Plan" })).ToBeVisibleAsync();

        int restoredCount = await Page.Locator("[data-notes-step-2]").CountAsync();
        Assert.That(restoredCount, Is.GreaterThan(filteredCount));
    }

    [Test]
    public async Task SearchTerm_MatchingTitle_FiltersTasks()
    {
        await NavigateToAsync("[data-main-step-4]");

        // Add a task with a unique searchable prefix so the filter is guaranteed to match exactly this one
        await AddItemAsync("SearchTarget Task");

        int totalCount = await Page.Locator("[data-tasks-step-2]").CountAsync();
        Assert.That(totalCount, Is.GreaterThan(1));

        await OpenSearchAsync();
        await Page.Locator("[data-search-step-1]").FillAsync("SearchTarget");

        await Expect(Page.Locator("[data-tasks-step-2]").Filter(new LocatorFilterOptions { HasText = "SearchTarget Task" })).ToBeVisibleAsync();

        int filteredCount = await Page.Locator("[data-tasks-step-2]").CountAsync();
        Assert.That(filteredCount, Is.LessThan(totalCount));

        // Clear the search — all tasks reappear
        await Page.Locator("[data-search-step-3]").ClickAsync();
        await Expect(Page.Locator("[data-tasks-step-2]")).ToHaveCountAsync(totalCount);
    }

    [Test]
    public async Task CategoryFilter_HideCategory_ExcludesItsItems()
    {
        await OpenSearchAsync();

        int totalCount = await Page.Locator("[data-notes-step-2]").CountAsync();

        // Uncheck the first visible category to hide its items.
        // Click the label, not the input: the label carries Bootstrap's stretched-link, which
        // covers the checkbox and intercepts the click. Scoped by the category- prefix because
        // a bare input[type='checkbox'].First is the date-range filter above the category section.
        await Page.Locator("label[for^='category-']").First.ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]")).Not.ToHaveCountAsync(totalCount);

        int filteredCount = await Page.Locator("[data-notes-step-2]").CountAsync();
        Assert.That(filteredCount, Is.LessThan(totalCount));
    }

    [Test]
    public async Task SearchTerm_MatchingTitle_FiltersHabits()
    {
        await NavigateToAsync("[data-main-step-5]");

        // Add a habit with a unique searchable prefix so the filter is guaranteed to match exactly this one
        await AddItemAsync("SearchTarget Habit");

        int totalCount = await Page.Locator("[data-habits-step-2]").CountAsync();
        Assert.That(totalCount, Is.GreaterThan(1));

        await OpenSearchAsync();
        await Page.Locator("[data-search-step-1]").FillAsync("SearchTarget");

        await Expect(Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = "SearchTarget Habit" })).ToBeVisibleAsync();

        int filteredCount = await Page.Locator("[data-habits-step-2]").CountAsync();
        Assert.That(filteredCount, Is.LessThan(totalCount));

        // Clear the search — all habits reappear
        await Page.Locator("[data-search-step-3]").ClickAsync();
        await Expect(Page.Locator("[data-habits-step-2]")).ToHaveCountAsync(totalCount);
    }

    [Test]
    public async Task PriorityFilter_UncheckNone_HidesOnlyTheHabitWithoutAPriority()
    {
        await NavigateToAsync("[data-main-step-5]");

        // Every example habit has a priority, and a new one has none.
        await AddItemAsync("No Priority Habit");

        ILocator habits = Page.Locator("[data-habits-step-2]");
        ILocator withoutPriority = habits.Filter(new LocatorFilterOptions { HasText = "No Priority Habit" });
        await Expect(withoutPriority).ToHaveCountAsync(1);

        int totalCount = await habits.CountAsync();
        Assert.That(totalCount, Is.GreaterThan(1));

        await OpenSearchAsync();

        await Page.Locator("[data-search-step-15] label[for='Priority.None']").ClickAsync();
        await Expect(Page.Locator("[data-search-step-15] input[id='Priority.None']")).Not.ToBeCheckedAsync();

        await Expect(withoutPriority).ToHaveCountAsync(0);
        await Expect(habits).ToHaveCountAsync(totalCount - 1);
    }

    [Test]
    public async Task DoneAtFilter_ClickDone_FiltersToCompletedTasks()
    {
        await NavigateToAsync("[data-main-step-4]");
        int totalCount = await Page.Locator("[data-tasks-step-2]").CountAsync();
        Assert.That(totalCount, Is.GreaterThan(0));

        await OpenSearchAsync();
        await Page.Locator("[data-search-step-8]").ClickAsync(); // Done = today
        await Expect(Page.Locator("[data-tasks-step-2]")).Not.ToHaveCountAsync(totalCount);

        // Example tasks have no CompletedAt, so filter by today shows fewer than total
        int doneCount = await Page.Locator("[data-tasks-step-2]").CountAsync();
        Assert.That(doneCount, Is.LessThan(totalCount));

        // Clear the filter
        await Page.Locator("[data-search-step-11]").ClickAsync();
    }

    [Test]
    public async Task Sort_ByTitle_HabitsListIsInAlphabeticalOrder()
    {
        await NavigateToAsync("[data-main-step-5]");
        await OpenSearchAsync();

        // data-search-step-24 is the Habits sort select; index 2 = Title
        await Page.Locator("[data-search-step-24] select").SelectOptionAsync(new SelectOptionValue { Index = 2 });

        ILocator habits = Page.Locator("[data-habits-step-2]");
        await Expect(habits.Nth(1)).ToBeVisibleAsync();
        int count = await habits.CountAsync();
        Assert.That(count, Is.GreaterThan(1));

        string firstTitle = (await habits.Nth(0).TextContentAsync() ?? "").Trim();
        string secondTitle = (await habits.Nth(1).TextContentAsync() ?? "").Trim();
        Assert.That(string.Compare(firstTitle, secondTitle, StringComparison.OrdinalIgnoreCase), Is.LessThanOrEqualTo(0));
    }

    // Regression guard for: SelectedRatioMax filter (ShowOnlyUnderSelectedRatioMax).
    // Setting the slider to 0 means only habits with ratio < 0% pass — none qualify since ratio is non-negative.
    [Test]
    public async Task RatioMaxFilter_Enable_ExcludesAllHabitsWhenMaxIsZero()
    {
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
        await AddItemAsync("MaxFilter Habit");

        int countBefore = await Page.Locator("[data-habits-step-2]").CountAsync();
        Assert.That(countBefore, Is.GreaterThan(0));

        await OpenSearchAsync();

        // Set SelectedRatioMax slider to 0 via JS (all habits have ratio ≥ 0, so none pass ratio < 0)
        await Page.Locator("[data-search-step-21]").EvaluateAsync("el => { el.value = '0'; el.dispatchEvent(new Event('input', { bubbles: true })); }");

        // Enable "under x%" filter
        await Page.Locator("[data-search-step-20] label").ClickAsync();

        await Expect(Page.Locator("[data-habits-step-2]")).ToHaveCountAsync(0);
    }

    // Regression guard for: urgency range filter DB migration (adds SelectedRatioMax + ShowOnlyOverSelectedRatioMax).
    // The existing ShowOnlyOverSelectedRatioMin filter must still work after the new max-side companion is added.
    // A freshly created habit has ratio ≈ 0% (ElapsedTime ≈ 0, RepeatInterval > 0),
    // so enabling the filter at the default 50% threshold must exclude it.
    [Test]
    public async Task RatioMinFilter_Enable_ExcludesHabitsUnderThreshold()
    {
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
        await AddItemAsync("LowRatio Habit"); // ratio ≈ 0% right after creation

        int countBefore = await Page.Locator("[data-habits-step-2]").CountAsync();
        Assert.That(countBefore, Is.GreaterThan(0));

        await OpenSearchAsync();

        // data-search-step-18 wraps ShowOnlyOverSelectedRatioMin; default SelectedRatioMin = 50%
        await Page.Locator("[data-search-step-18] label").ClickAsync();
        await Expect(Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = "LowRatio Habit" })).ToHaveCountAsync(0);

        int countAfter = await Page.Locator("[data-habits-step-2]").CountAsync();
        Assert.That(countAfter, Is.LessThan(countBefore));
    }

    [Test]
    public async Task RelativePlannedFilter_Offsets_PersistedAfterReload()
    {
        await NavigateToAsync("[data-main-step-4]"); // tasks page
        await OpenSearchAsync();

        // data-search-step-12 is the relative Planned range row (two number inputs)
        await Page.Locator("input[aria-label='Earliest planned day offset from today']").FillAsync("-7");
        await Page.Locator("input[aria-label='Earliest planned day offset from today']").BlurAsync();
        await Page.Locator("input[aria-label='Latest planned day offset from today']").FillAsync("7");
        await Page.Locator("input[aria-label='Latest planned day offset from today']").BlurAsync();

        await WaitForIndexedDbAsync("SettingsEntity", "settings => settings.some(s => (s.plannedFromDayOffset ?? s.PlannedFromDayOffset) != null)");

        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();

        await NavigateToAsync("[data-main-step-4]");
        await OpenSearchAsync();

        await Expect(Page.Locator("input[aria-label='Earliest planned day offset from today']")).ToHaveValueAsync("-7");
        await Expect(Page.Locator("input[aria-label='Latest planned day offset from today']")).ToHaveValueAsync("7");
    }

    [Test]
    public async Task RelativePlannedFilter_TodayWindow_ExcludesAndIncludesTaskPlannedToday()
    {
        await NavigateToAsync("[data-main-step-4]");
        await AddItemAsync("RelToday Task");

        // Give the task a planned date of today (date-only control from issue 23)
        await Page.Locator("[data-tasks-step-2]").Filter(new LocatorFilterOptions { HasText = "RelToday Task" }).ClickAsync();
        await Page.Locator("[data-tasks-step-12] input[type='date']").FillAsync(DateTime.Today.ToString("yyyy-MM-dd"));
        await Page.Locator("[data-tasks-step-12] input[type='date']").BlurAsync();
        await Page.Locator("[data-tasks-step-10]").ClickAsync(); // Close

        await OpenSearchAsync();

        // A future-only window (+1 to +7 days) must exclude a task planned today
        await Page.Locator("input[aria-label='Earliest planned day offset from today']").FillAsync("1");
        await Page.Locator("input[aria-label='Earliest planned day offset from today']").BlurAsync();
        await Page.Locator("input[aria-label='Latest planned day offset from today']").FillAsync("7");
        await Page.Locator("input[aria-label='Latest planned day offset from today']").BlurAsync();

        await Expect(Page.Locator("[data-tasks-step-2]").Filter(new LocatorFilterOptions { HasText = "RelToday Task" })).ToHaveCountAsync(0);

        // Today-only window (0 to 0) must include it again
        await Page.Locator("input[aria-label='Earliest planned day offset from today']").FillAsync("0");
        await Page.Locator("input[aria-label='Earliest planned day offset from today']").BlurAsync();
        await Page.Locator("input[aria-label='Latest planned day offset from today']").FillAsync("0");
        await Page.Locator("input[aria-label='Latest planned day offset from today']").BlurAsync();

        await Expect(Page.Locator("[data-tasks-step-2]").Filter(new LocatorFilterOptions { HasText = "RelToday Task" })).ToBeVisibleAsync();
    }
}
