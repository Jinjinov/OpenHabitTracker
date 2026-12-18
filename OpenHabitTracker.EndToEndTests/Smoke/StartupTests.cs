using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.Smoke;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

[TestFixture]
public class StartupTests : BaseTest
{
    private List<string> _jsErrors = [];

    [SetUp]
    public void AttachJsErrorListener()
    {
        _jsErrors.Clear();
        Page.PageError += (_, error) => _jsErrors.Add(error);
    }

    private void AssertNoJsErrors()
    {
        Assert.That(_jsErrors, Is.Empty,
            $"JavaScript errors detected: {string.Join("; ", _jsErrors)}");
    }

    [Test]
    public async Task HomePage_Loads_WithoutJsErrors()
    {
        await GotoAsync();

        AssertNoJsErrors();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task NotesPage_Loads_WithoutJsErrors()
    {
        await GotoAsync("notes");

        AssertNoJsErrors();
        await Expect(Page.Locator("main#main-content")).ToBeVisibleAsync();
    }

    [Test]
    public async Task TasksPage_Loads_WithoutJsErrors()
    {
        await GotoAsync("tasks");

        AssertNoJsErrors();
        await Expect(Page.Locator("main#main-content")).ToBeVisibleAsync();
    }

    [Test]
    public async Task HabitsPage_Loads_WithoutJsErrors()
    {
        await GotoAsync("habits");

        AssertNoJsErrors();
        await Expect(Page.Locator("main#main-content")).ToBeVisibleAsync();
    }

    [Test]
    public async Task HomePage_AfterReload_StillLoads_WithoutJsErrors()
    {
        await GotoAsync();
        // The icon font starts loading when the first icons render, just before the nav shows; a reload cancels it, which is a failed request.
        await Page.EvaluateAsync("async () => { await document.fonts.ready; }");
        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();

        AssertNoJsErrors();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
    }
}
