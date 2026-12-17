namespace OpenHabitTracker.EndToEndTests.Smoke;

// Prerequisite: publish OpenHabitTracker.Blazor.Wasm to IIS at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The wait every test that reloads relies on: it holds until the store matches, and fails when it never does.
[TestFixture]
public class IndexedDbWaitTests : BaseTest
{
    [SetUp]
    public async Task SetUp()
    {
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    [Test]
    public async Task WaitForIndexedDb_NeverTrue_TimesOut()
    {
        await AddItemAsync("Stored habit");

        await Assert.ThrowsAsync<TimeoutException>(() => WaitForIndexedDbAsync("HabitEntity", "habits => false", TimeSpan.FromSeconds(2)));
    }

    // The habit is added without waiting for its save, so the wait has to hold until the record is there.
    [Test]
    public async Task WaitForIndexedDb_TrueOnceSaved_Returns()
    {
        await Page.Locator("button.btn-plain.input-group").ClickAsync();
        await Page.Locator("input[aria-required='true']").FillAsync("Stored habit");
        await Expect(Page.Locator("button:has(i.bi-floppy)")).ToBeEnabledAsync();
        await Page.Locator("button:has(i.bi-floppy)").ClickAsync();

        await WaitForIndexedDbAsync("HabitEntity", "habits => habits.some(h => (h.title ?? h.Title) == 'Stored habit')");

        int stored = await Page.EvaluateAsync<int>("""
            async () => {
                const db = await new Promise(resolve => { const request = indexedDB.open('OpenHabitTracker'); request.onsuccess = () => resolve(request.result); });
                const habits = await new Promise(resolve => { const request = db.transaction('HabitEntity').objectStore('HabitEntity').getAll(); request.onsuccess = () => resolve(request.result); });
                db.close();
                return habits.filter(h => (h.title ?? h.Title) == 'Stored habit').length;
            }
            """);

        Assert.That(stored, Is.EqualTo(1));
    }
}
