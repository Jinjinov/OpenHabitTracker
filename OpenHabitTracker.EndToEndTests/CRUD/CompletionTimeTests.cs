using System.Globalization;
using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.CRUD;

// Prerequisite: publish OpenHabitTracker.Blazor.Wasm to IIS at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The time a habit was done, asked for when it is marked done. Every test runs on a fixed clock,
// Wednesday 2026-11-25 at 14:00, so the past day is Tuesday the 24th.
[TestFixture]
public class CompletionTimeTests : BaseTest
{
    private const string Title = "Read";

    private static readonly DateTime _now = new(2026, 11, 25, 14, 0, 0);
    private static readonly DateTime _pastDay = new(2026, 11, 24);

    private static string DayLabel(DateTime day) => day.ToString("dddd, MMMM d", CultureInfo.GetCultureInfo("en-US"));

    private ILocator StripCell(DateTime day) => Page.Locator($"[data-habits-step-6] button[role='gridcell'][aria-label^='{DayLabel(day)} ']");

    private ILocator MonthCell(DateTime day) => Page.Locator($"#habit-component button[role='gridcell'][aria-label^='{DayLabel(day)} ']");

    private ILocator Dialog() => Page.Locator("[role='dialog']");

    private ILocator Time() => Page.Locator("#completion-modal-time");

    private ILocator Quantity() => Page.Locator("#completion-modal-quantity");

    private ILocator Ok() => Page.Locator("#completion-modal-ok");

    private async Task StartAtAsync(DateTime at)
    {
        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = at });
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    private async Task SetPromptAsync(string value)
    {
        await OpenSidebarAsync("bi-gear");
        await Page.Locator("[data-settings-step-25] select").SelectOptionAsync(value);
        await CloseSidebarAsync();
    }

    private async Task OpenHabitAsync()
    {
        await Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = Title }).ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
    }

    // Each completion as the start of its CompletedAt, which the JS interop serializer camelCases, with a PascalCase fallback.
    private Task WaitForCompletionsAsync(params string[] completedAt) =>
        WaitForIndexedDbAsync("TimeEntity", $$"""
            times => {
                const stored = times.map(t => String(t.completedAt ?? t.CompletedAt)).sort();
                const expected = [{{string.Join(", ", completedAt.Select(x => $"'{x}'"))}}].sort();
                return stored.length === expected.length && expected.every((x, i) => stored[i].startsWith(x));
            }
            """);

    [Test]
    public async Task NewInstall_AsksForAPastDayAndNotForToday()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);

        await StripCell(_pastDay).ClickAsync();

        await Expect(Dialog()).ToBeVisibleAsync();
        await Expect(Time()).ToHaveValueAsync("12:00");

        await Page.Locator("[role='dialog'] button[aria-label='Cancel']").ClickAsync();
        await Expect(Dialog()).ToHaveCountAsync(0);

        await StripCell(_now.Date).ClickAsync();

        await Expect(Page.Locator("[data-habits-step-3]")).ToContainTextAsync("0 m");
        await Expect(Dialog()).ToHaveCountAsync(0);
        await WaitForCompletionsAsync("2026-11-25T14:00");
    }

    // Settings saved by a version before the setting have no such property in their record.
    [Test]
    public async Task RecordWithoutTheSetting_ReadsNever_AndAPastDayIsStoredAtNoonWithoutAsking()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);
        await WaitForIndexedDbAsync("SettingsEntity", "settings => settings.length == 1");

        await Page.EvaluateAsync("""
            async () => {
                const db = await new Promise((resolve, reject) => {
                    const request = indexedDB.open('OpenHabitTracker');
                    request.onsuccess = () => resolve(request.result);
                    request.onerror = () => reject(request.error);
                });
                const store = db.transaction('SettingsEntity', 'readwrite').objectStore('SettingsEntity');
                const settings = await new Promise(resolve => { const request = store.getAll(); request.onsuccess = () => resolve(request.result); });
                for (const row of settings) {
                    delete row.completionTimePrompt;
                    delete row.CompletionTimePrompt;
                    store.put(row);
                }
                await new Promise(resolve => store.transaction.oncomplete = resolve);
                db.close();
            }
            """);

        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
        await NavigateToAsync("[data-main-step-5]");

        await StripCell(_pastDay).ClickAsync();

        await WaitForCompletionsAsync("2026-11-24T12:00");
        await Expect(Dialog()).ToHaveCountAsync(0);

        await OpenSidebarAsync("bi-gear");
        await Expect(Page.Locator("[data-settings-step-25] select")).ToHaveValueAsync("Never");
    }

    [Test]
    public async Task Setting_SurvivesAReload()
    {
        await StartAtAsync(_now);

        await SetPromptAsync("Always");
        await WaitForIndexedDbAsync("SettingsEntity", "settings => settings.some(s => (s.completionTimePrompt ?? s.CompletionTimePrompt) === 2)");

        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();

        await OpenSidebarAsync("bi-gear");
        await Expect(Page.Locator("[data-settings-step-25] select")).ToHaveValueAsync("Always");
    }

    [Test]
    public async Task PastDayAtAChosenTime_IsInTheTimeListAfterAReload()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);

        await StripCell(_pastDay).ClickAsync();
        await Time().FillAsync("09:15");
        await Ok().ClickAsync();
        await WaitForCompletionsAsync("2026-11-24T09:15");

        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
        await NavigateToAsync("[data-main-step-5]");
        await OpenHabitAsync();
        await MonthCell(_pastDay).ClickAsync();

        await Expect(Page.Locator("#habit-component input[aria-label='From']")).ToHaveValueAsync("09:15");
        await Expect(Page.Locator("#habit-component input[aria-label='to']")).ToHaveValueAsync("09:15");
    }

    [Test]
    public async Task TimeLaterThanNow_IsRefusedByOkAndByEnter_AndNowAndAPastDayAreStored()
    {
        await StartAtAsync(_now);
        await Page.Clock.SetFixedTimeAsync(_now.AddSeconds(30));
        await SetPromptAsync("Always");
        await AddItemAsync(Title);

        await StripCell(_now.Date).ClickAsync();
        await Expect(Time()).ToHaveAttributeAsync("max", "14:00");

        await Time().FillAsync("14:01");
        await Expect(Time()).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("is-invalid"));
        await Expect(Ok()).ToHaveAttributeAsync("aria-disabled", "true");

        // The disabled class takes the pointer away, so the click is dispatched as a keyboard user's would be.
        await Ok().DispatchEventAsync("click");
        await Time().PressAsync("Enter");

        // Enter presses OK on a timer of its own, which has to have run before the time is changed.
        await Page.EvaluateAsync("() => new Promise(resolve => setTimeout(() => setTimeout(resolve, 0), 0))");

        await Expect(Dialog()).ToBeVisibleAsync();
        await Expect(Ok()).ToBeFocusedAsync();
        await WaitForIndexedDbAsync("TimeEntity", "times => times.length == 0");

        await Time().FillAsync("14:00");
        await Expect(Ok()).ToHaveAttributeAsync("aria-disabled", "false");
        await Ok().ClickAsync();

        await StripCell(_pastDay).ClickAsync();
        await Time().FillAsync("14:01");
        await Ok().ClickAsync();

        await WaitForCompletionsAsync("2026-11-25T14:00", "2026-11-24T14:01");
    }

    [Test]
    public async Task Enter_RightAfterTyping_StoresTheTypedTimeAndQuantity()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);
        await OpenHabitAsync();
        await Page.Locator("select[aria-label='Display']").SelectOptionAsync("Quantity");
        await Page.Locator("[data-habits-step-11]").ClickAsync();

        await StripCell(_pastDay).ClickAsync();
        await Time().FillAsync("08:20");
        await Quantity().FillAsync("2.5");
        await Quantity().PressAsync("Enter");

        await Expect(Dialog()).ToHaveCountAsync(0);
        await WaitForCompletionsAsync("2026-11-24T08:20");
        await WaitForIndexedDbAsync("TimeEntity", "times => times.length == 1 && (times[0].quantity ?? times[0].Quantity) == 2.5");
    }

    [Test]
    public async Task Focus_StartsInTheTimeField_StaysInTheDialog_AndGoesBackToTheDay()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);

        foreach (string close in new[] { "OK", "Cancel", "Escape" })
        {
            await StripCell(_pastDay).ClickAsync();
            await Expect(Time()).ToBeFocusedAsync();

            // OK keeps its place in the tab order with an empty time too
            await Time().FillAsync("");
            await Expect(Ok()).ToHaveAttributeAsync("aria-disabled", "true");

            await Ok().FocusAsync();
            await Page.Keyboard.PressAsync("Tab");
            await Expect(Page.Locator("[role='dialog'] button[aria-label='Cancel']")).ToBeFocusedAsync();

            await Page.Keyboard.PressAsync("Tab");
            await Expect(Time()).ToBeFocusedAsync();

            await Page.Keyboard.PressAsync("Shift+Tab");
            await Expect(Page.Locator("[role='dialog'] button[aria-label='Cancel']")).ToBeFocusedAsync();

            await Page.Keyboard.PressAsync("Shift+Tab");
            await Expect(Ok()).ToBeFocusedAsync();

            await Time().FillAsync("10:00");

            if (close == "OK")
                await Ok().ClickAsync();
            else if (close == "Cancel")
                await Page.Locator("[role='dialog'] button[aria-label='Cancel']").ClickAsync();
            else
                await Page.Keyboard.PressAsync("Escape");

            await Expect(Dialog()).ToHaveCountAsync(0);
            await Expect(StripCell(_pastDay)).ToBeFocusedAsync();
        }

        await WaitForCompletionsAsync("2026-11-24T10:00");
    }

    [Test]
    public async Task Escape_InTheDialogOverTheDetail_LeavesTheDetailOpen()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);
        await OpenHabitAsync();

        await MonthCell(_pastDay).ClickAsync();
        await Page.Locator("#habit-component button[aria-label='Increase']").ClickAsync();
        await Expect(Dialog()).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");

        await Expect(Dialog()).ToHaveCountAsync(0);
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
    }

    [Test]
    public async Task DoubleClickOnAPastDayAndTwoPressesOfOk_OpenOneDialogAndStoreOneCompletion()
    {
        await StartAtAsync(_now);
        await AddItemAsync(Title);

        await StripCell(_pastDay).DblClickAsync();

        await Expect(Dialog()).ToHaveCountAsync(1);

        // Both presses in one task, so the second arrives before the page has drawn anything.
        await Ok().EvaluateAsync("ok => { ok.click(); ok.click(); }");

        await Expect(Dialog()).ToHaveCountAsync(0);
        await Expect(StripCell(_pastDay)).ToHaveAttributeAsync("aria-label", $"{DayLabel(_pastDay)} — 1 times done");
        await WaitForCompletionsAsync("2026-11-24T12:00");
    }

    // Opened on today before midnight and confirmed after it: stored on the day the dialog was opened for.
    [Test]
    public async Task OpenedBeforeMidnightConfirmedAfter_IsStoredOnTheDayItWasOpenedFor()
    {
        await StartAtAsync(new DateTime(2026, 11, 25, 23, 58, 0));
        await SetPromptAsync("Always");
        await AddItemAsync(Title);

        await StripCell(new DateTime(2026, 11, 25)).ClickAsync();
        await Expect(Page.Locator("#completion-modal-title")).ToHaveTextAsync("Today");
        await Expect(Time()).ToHaveValueAsync("23:58");

        await Page.Clock.FastForwardAsync("05:00");

        await Ok().ClickAsync();

        await WaitForCompletionsAsync("2026-11-25T23:58");
    }

    // The timer stops by itself at its duration while the dialog of the month is open, and asks for its quantity on top of it.
    [Test]
    public async Task TimerStopsWhileTheMonthDialogIsOpen_BothDialogsAreAnswered()
    {
        await StartAtAsync(_now);
        await SetPromptAsync("Always");
        await AddItemAsync(Title);
        await OpenHabitAsync();
        await Page.Locator("select[aria-label='Display']").SelectOptionAsync("Quantity");
        await Page.Locator("select[aria-label='Duration minutes']").SelectOptionAsync("1");

        await Page.Locator("button[aria-label='Start']").ClickAsync();
        await MonthCell(_pastDay).ClickAsync();
        await Page.Locator("#habit-component button[aria-label='Increase']").ClickAsync();
        await Expect(Dialog()).ToHaveCountAsync(1);

        await Page.Clock.FastForwardAsync("01:05");

        await Expect(Dialog()).ToHaveCountAsync(2);

        ILocator timerDialog = Dialog().Last;
        await Expect(timerDialog.Locator("#completion-modal-time")).ToHaveCountAsync(0);
        await Expect(timerDialog.Locator("#completion-modal-quantity")).ToBeFocusedAsync();
        await timerDialog.Locator("#completion-modal-quantity").FillAsync("7");
        await timerDialog.Locator("#completion-modal-ok").ClickAsync();

        await Expect(Dialog()).ToHaveCountAsync(1);

        await Dialog().Locator("#completion-modal-time").FillAsync("10:00");
        await Dialog().Locator("#completion-modal-quantity").FillAsync("3");
        await Dialog().Locator("#completion-modal-ok").ClickAsync();

        await Expect(Dialog()).ToHaveCountAsync(0);
        await WaitForIndexedDbAsync("TimeEntity", """
            times => times.length == 2
                && times.some(t => (t.quantity ?? t.Quantity) == 7 && (t.completedAt ?? t.CompletedAt) != null)
                && times.some(t => (t.quantity ?? t.Quantity) == 3 && String(t.completedAt ?? t.CompletedAt).startsWith('2026-11-24T10:00'))
            """);
    }

    // What does not fit: a label whose text runs past it, or the dialog past the window's edge.
    private Task<string[]> OverflowsAsync() => Page.EvaluateAsync<string[]>("""
        () => {
            const failures = [];
            const dialog = document.querySelector('#completion-modal .modal-content').getBoundingClientRect();
            if (dialog.left < 0 || dialog.right > window.innerWidth + 0.5)
                failures.push(`dialog from ${dialog.left} to ${dialog.right}`);
            for (const element of document.querySelectorAll('#completion-modal .input-group-text, #completion-modal-title, #completion-modal-ok')) {
                if (element.scrollWidth > element.clientWidth + 1)
                    failures.push(`text past its box: ${element.textContent.trim()}`);
            }
            return failures;
        }
        """);

    [Test]
    public async Task PhoneWidth_TheDialogWithTimeAndQuantityFits_InEnglishGermanAndFinnish()
    {
        await Page.SetViewportSizeAsync(384, 800);
        await StartAtAsync(_now);
        await AddItemAsync(Title);
        await OpenHabitAsync();
        await Page.Locator("select[aria-label='Display']").SelectOptionAsync("Quantity");
        await Page.Locator("[data-habits-step-11]").ClickAsync();

        List<string> failures = [];

        foreach (string language in new[] { "en", "de", "fi" })
        {
            await OpenSidebarAsync("bi-gear");
            await Page.Locator("[data-settings-step-18] select").SelectOptionAsync(language);
            await CloseSidebarAsync();

            // the cell labels follow the language, and the first cell of the strip is always a past day
            await Page.Locator("[data-habits-step-6] button[role='gridcell']").First.ClickAsync();
            await Expect(Dialog()).ToBeVisibleAsync();

            failures.AddRange((await OverflowsAsync()).Select(x => $"{language}: {x}"));

            await Page.Keyboard.PressAsync("Escape");
            await Expect(Dialog()).ToHaveCountAsync(0);
        }

        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }
}
