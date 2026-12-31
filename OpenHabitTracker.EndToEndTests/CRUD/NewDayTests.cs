using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenHabitTracker.EndToEndTests.CRUD;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The page while the day changes, with the browser's clock set by hand.
[TestFixture]
public class NewDayTests : BaseTest
{
    private static readonly DateTime _evening = new(2026, 11, 25, 23, 58, 0);
    private static readonly DateTime _morning = new(2026, 11, 26, 7, 0, 0);

    private static Regex Label(DateTime day) => new($"^{day.ToString("dddd, MMMM d", CultureInfo.GetCultureInfo("en-US"))} ");

    private ILocator LastCell() => Page.Locator("[data-habits-step-6] button[role='gridcell']").Last;

    private ILocator TitleInput() => Page.Locator("#habit-component input[aria-label='Habit title']");

    private async Task StartAtAsync(DateTime at)
    {
        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = at });
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    // The browser reports a page that is shown again with this event; a headless page is always visible.
    private Task ReturnToTheAppAsync() => Page.EvaluateAsync("() => { document.dispatchEvent(new Event('visibilitychange')); }");

    [Test]
    public async Task LeftOpenOverMidnight_TheStripEndsOnTheNewDay_AndATapRecordsOnIt()
    {
        await StartAtAsync(_evening);
        await AddItemAsync("Read");
        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_evening));

        await Page.Clock.FastForwardAsync("05:00");

        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_morning));
        await Expect(LastCell()).ToHaveClassAsync(new Regex("oht-today"));

        await LastCell().ClickAsync();

        await WaitForIndexedDbAsync("TimeEntity", "times => times.length === 1 && String(times[0].startedAt ?? times[0].StartedAt).startsWith('2026-11-26T00:03')");
    }

    // The clock moves without its timers, as on a phone that stopped them.
    [Test]
    public async Task ReturnedToOnTheNextMorning_TheStripEndsOnTheNewDayAtOnce()
    {
        await StartAtAsync(_evening);
        await AddItemAsync("Read");

        await Page.Clock.SetSystemTimeAsync(_morning);
        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_evening));

        await ReturnToTheAppAsync();

        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_morning));
    }

    // The tap comes before the page is drawn for the new day.
    [Test]
    public async Task TapOnAStripOfYesterday_RecordsNothingAndDrawsTheNewDay()
    {
        await StartAtAsync(_evening);
        await AddItemAsync("Read");

        await Page.Clock.SetSystemTimeAsync(_morning);
        await LastCell().ClickAsync();

        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_morning));
        await Expect(Page.Locator("[role='dialog']")).ToHaveCountAsync(0);

        // the second tap records on the new day, and it is the only completion
        await LastCell().ClickAsync();

        await WaitForIndexedDbAsync("TimeEntity", "times => times.length === 1 && String(times[0].startedAt ?? times[0].StartedAt).startsWith('2026-11-26T07:00')");
    }

    // On a phone the open detail stands in its row, and a new order of the rows would replace it and the text in its field.
    [Test]
    public async Task HalfTypedTitle_IsKeptOverMidnight_AndThePageFollowsOnceItIsDone()
    {
        await Page.SetViewportSizeAsync(412, 915);
        await StartAtAsync(_evening);
        await AddItemAsync("Read");
        await AddItemAsync("Walk");

        await Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = "Read" }).ClickAsync();
        await TitleInput().FocusAsync();
        await TitleInput().PressAsync("End");
        await TitleInput().PressSequentiallyAsync(" a chapter");

        // the check at midnight, and the one of the return to the app
        await Page.Clock.FastForwardAsync("05:00");
        await ReturnToTheAppAsync();

        await Expect(TitleInput()).ToHaveValueAsync("Read a chapter");
        await Expect(TitleInput()).ToBeFocusedAsync();
        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_evening));

        await TitleInput().BlurAsync();
        await WaitForIndexedDbAsync("HabitEntity", "habits => habits.some(h => (h.title ?? h.Title) === 'Read a chapter')");
        await ReturnToTheAppAsync();

        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_morning));
        await Expect(TitleInput()).ToHaveValueAsync("Read a chapter");
    }

    // A field outside the open detail keeps its text through a redraw, so a cursor left in it must not hold the page on yesterday.
    [Test]
    public async Task CursorLeftInTheSearch_ThePageFollowsMidnight_AndTheSearchStays()
    {
        await StartAtAsync(_evening);
        await AddItemAsync("Read");
        await Page.Locator("[data-main-step-6]").ClickAsync();

        ILocator search = Page.Locator("#sidebar-container input[aria-label='Search']");
        await search.PressSequentiallyAsync("Rea");

        await Page.Clock.FastForwardAsync("05:00");

        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_morning));
        await Expect(search).ToHaveValueAsync("Rea");
        await Expect(search).ToBeFocusedAsync();
    }

    // Done the day before: until midnight today can still continue the streak, and after it today has passed without a completion.
    [Test]
    public async Task DayPassedWithoutACompletion_TheCurrentStreakOfTheOpenHabitEnds()
    {
        await StartAtAsync(new DateTime(2026, 11, 24, 20, 0, 0));
        await OpenSidebarAsync("bi-gear");
        await Page.Locator("label[for='ShowHabitStatistics']").ClickAsync();
        await CloseSidebarAsync();
        await AddItemAsync("Read");
        await LastCell().ClickAsync();
        await WaitForIndexedDbAsync("TimeEntity", "times => times.length === 1");

        await Page.Clock.SetSystemTimeAsync(_evening);
        await ReturnToTheAppAsync();
        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_evening));

        await Page.Locator("[data-habits-step-2]").ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToContainTextAsync("Current streak: 1");

        await Page.Clock.FastForwardAsync("05:00");

        await Expect(Page.Locator("#habit-component")).ToContainTextAsync("Current streak: 0");
        await Expect(Page.Locator("#habit-component")).ToContainTextAsync("Best streak: 1");
    }

    // The page and the settings both listen for the return to the app.
    [Test]
    public async Task ReturnedToWithTheSettingsOpen_TheStripAndThePermissionAreBothReadAgain()
    {
        await Page.AddInitScriptAsync("window.Notification = class { static permission = 'default'; static requestPermission() { return Promise.resolve('default'); } };");
        await StartAtAsync(_evening);
        await AddItemAsync("Read");
        await OpenSidebarAsync("bi-gear");

        ILocator permission = Page.Locator("[data-settings-step-41] small");
        await Expect(permission).ToHaveTextAsync("Notification permission: Not asked");

        await Page.EvaluateAsync("() => { window.Notification.permission = 'granted'; }");
        await Page.Clock.SetSystemTimeAsync(_morning);
        await ReturnToTheAppAsync();

        await Expect(permission).ToHaveTextAsync("Notification permission: Allowed");
        await Expect(LastCell()).ToHaveAttributeAsync("aria-label", Label(_morning));
    }
}
