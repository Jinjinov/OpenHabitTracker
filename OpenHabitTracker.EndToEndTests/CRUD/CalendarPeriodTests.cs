using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.CRUD;

// Prerequisite: publish OpenHabitTracker.Blazor.Wasm to IIS at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The calendars drawn in weeks, months and years. Every test runs on a fixed clock, Wednesday 2026-11-25 at 14:00
// unless it sets its own, so the current week is W48 and the past week W47, from Monday the 16th to Sunday the 22nd.
[TestFixture]
public class CalendarPeriodTests : BaseTest
{
    private const string Title = "Swim";

    private static readonly DateTime _now = new(2026, 11, 25, 14, 0, 0);
    private static readonly DateTime _thisWeek = new(2026, 11, 23);
    private static readonly DateTime _pastWeek = new(2026, 11, 16);

    private static readonly CultureInfo _english = CultureInfo.GetCultureInfo("en-US");

    // The name a week cell starts its label with; Monday weeks carry their ISO number.
    private static string WeekName(DateTime monday) =>
        $"W{ISOWeek.GetWeekOfYear(monday)}, {monday.ToString("dddd, MMMM d", _english)} - {monday.AddDays(6).ToString("dddd, MMMM d", _english)}";

    private static string MonthName(DateTime month) => month.ToString("Y", _english);

    // A label is the name of the period, then a dash and what was done.
    private ILocator StripCell(string name) => Page.Locator($"[data-habits-step-6] button[role='gridcell'][aria-label^='{name} ']");

    private ILocator StripCells() => Page.Locator("[data-habits-step-6] button[role='gridcell']");

    private ILocator GridCell(string name) => Page.Locator($"#habit-component [data-habits-step-13] button[role='gridcell'][aria-label^='{name} ']");

    private ILocator GridCells() => Page.Locator("#habit-component [data-habits-step-13] button[role='gridcell']");

    private ILocator GridHeader() => Page.Locator("#habit-component [data-habits-step-13] div.input-group span.input-group-text");

    private ILocator Dialog() => Page.Locator("[role='dialog']");

    private ILocator Date() => Page.Locator("#completion-modal-date");

    private ILocator Time() => Page.Locator("#completion-modal-time");

    private ILocator Ok() => Page.Locator("#completion-modal-ok");

    // The date of a completion in the time list, by its type, because its label follows the language.
    private ILocator ListDate() => Page.Locator("#habit-component [data-habits-step-13] input[type='date']");

    private async Task StartAtAsync(DateTime at)
    {
        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = at });
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    private async Task ReloadAsync()
    {
        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    // Clicks the checkboxes of the two settings by the ids of their inputs.
    private async Task ToggleAsync(params string[] ids)
    {
        await OpenSidebarAsync("bi-gear");

        foreach (string id in ids)
            await Page.Locator($"label[for='{id}']").ClickAsync();

        await CloseSidebarAsync();
    }

    private async Task OpenHabitAsync(string title = Title)
    {
        await Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = title }).ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
    }

    private async Task AddHabitAsync(string period)
    {
        await AddItemAsync(Title);
        await OpenHabitAsync();
        await Page.Locator("#habit-component select[aria-label='Repeat period']").SelectOptionAsync(period);
        await WaitForIndexedDbAsync("HabitEntity", $"habits => habits.some(h => (h.repeatPeriod ?? h.RepeatPeriod) === {Array.IndexOf(new[] { "Day", "Week", "Month", "Year" }, period)})");
        await Page.Locator("[data-habits-step-11]").ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToHaveCountAsync(0);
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

    private Task WaitForSettingsAsync(string predicate) =>
        WaitForIndexedDbAsync("SettingsEntity", $"settings => settings.some(s => {predicate})");

    // --- Settings ---

    [Test]
    public async Task BothSettings_ChangeBothCalendarsAtOnce_AndSurviveAReload()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Week");
        await OpenHabitAsync();

        await Expect(GridCells()).ToHaveCountAsync(42);
        await Expect(StripCell(WeekName(_thisWeek))).ToHaveCountAsync(0);
        await Expect(GridCell(WeekName(_thisWeek))).ToHaveCountAsync(0);

        await ToggleAsync("ShowSmallCalendarInRepeatPeriod", "ShowLargeCalendarInRepeatPeriod");

        await Expect(StripCells().Last).ToHaveAttributeAsync("aria-label", new Regex($"^{Regex.Escape(WeekName(_thisWeek))} "));
        await Expect(GridCells()).ToHaveCountAsync(56);
        await Expect(GridCell(WeekName(_thisWeek))).ToHaveClassAsync(new Regex("border-primary-subtle"));

        await WaitForSettingsAsync("(s.showSmallCalendarInRepeatPeriod ?? s.ShowSmallCalendarInRepeatPeriod) && (s.showLargeCalendarInRepeatPeriod ?? s.ShowLargeCalendarInRepeatPeriod)");
        await ReloadAsync();
        await OpenHabitAsync();

        await Expect(StripCells().Last).ToHaveAttributeAsync("aria-label", new Regex($"^{Regex.Escape(WeekName(_thisWeek))} "));
        await Expect(GridCells()).ToHaveCountAsync(56);
    }

    // Settings saved by a version before the settings have no such properties in their record.
    [Test]
    public async Task RecordWithoutTheSettings_ReadsOff()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Week");
        await ToggleAsync("ShowSmallCalendarInRepeatPeriod", "ShowLargeCalendarInRepeatPeriod");
        await WaitForSettingsAsync("(s.showSmallCalendarInRepeatPeriod ?? s.ShowSmallCalendarInRepeatPeriod) && (s.showLargeCalendarInRepeatPeriod ?? s.ShowLargeCalendarInRepeatPeriod)");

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
                    for (const name of ['showSmallCalendarInRepeatPeriod', 'ShowSmallCalendarInRepeatPeriod', 'showLargeCalendarInRepeatPeriod', 'ShowLargeCalendarInRepeatPeriod'])
                        delete row[name];
                    store.put(row);
                }
                await new Promise(resolve => store.transaction.oncomplete = resolve);
                db.close();
            }
            """);

        await ReloadAsync();

        await Expect(StripCells().Last).ToHaveAttributeAsync("aria-label", new Regex($"^{Regex.Escape(_now.ToString("dddd, MMMM d", _english))} "));

        await OpenSidebarAsync("bi-gear");
        await Expect(Page.Locator("#ShowSmallCalendarInRepeatPeriod")).Not.ToBeCheckedAsync();
        await Expect(Page.Locator("#ShowLargeCalendarInRepeatPeriod")).Not.ToBeCheckedAsync();
    }

    // --- Recording in a period ---

    [Test]
    public async Task PastWeekFromTheStrip_AtAChosenDateAndTime_ShowsInBothCalendarsAndInTheTimeListAfterAReload()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Week");
        await ToggleAsync("ShowSmallCalendarInRepeatPeriod", "ShowLargeCalendarInRepeatPeriod");

        await StripCell(WeekName(_pastWeek)).ClickAsync();

        await Expect(Page.Locator("#completion-modal-title")).ToContainTextAsync("W47");
        await Expect(Date()).ToHaveValueAsync("2026-11-19");
        await Expect(Date()).ToHaveAttributeAsync("min", "2026-11-16");
        await Expect(Date()).ToHaveAttributeAsync("max", "2026-11-22");
        await Expect(Time()).ToHaveValueAsync("12:00");

        await Date().FillAsync("2026-11-17");
        await Time().FillAsync("09:15");
        await Ok().ClickAsync();

        await WaitForCompletionsAsync("2026-11-17T09:15");
        await Expect(StripCell(WeekName(_pastWeek))).ToHaveAttributeAsync("aria-label", $"{WeekName(_pastWeek)} — 1 times done");
        await Expect(StripCell(WeekName(_pastWeek))).ToHaveClassAsync(new Regex("bg-success-subtle"));

        await ReloadAsync();
        await OpenHabitAsync();

        await Expect(GridCell(WeekName(_pastWeek))).ToHaveAttributeAsync("aria-label", $"{WeekName(_pastWeek)} — 1 times done");
        await Expect(GridCell(WeekName(_pastWeek))).ToHaveClassAsync(new Regex("bg-success-subtle"));

        await GridCell(WeekName(_pastWeek)).ClickAsync();

        await Expect(ListDate()).ToHaveValueAsync("2026-11-17");
        await Expect(Page.Locator("#habit-component input[aria-label='From']")).ToHaveValueAsync("09:15");
    }

    // One completion in the past week through + in the detail, stored on its middle day at noon.
    private async Task RecordInThePastWeekFromTheDetailAsync()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Week");
        await ToggleAsync("ShowLargeCalendarInRepeatPeriod");
        await OpenHabitAsync();

        await GridCell(WeekName(_pastWeek)).ClickAsync();
        await Page.Locator("#habit-component button[aria-label='Increase']").ClickAsync();
        await Ok().ClickAsync();

        await WaitForCompletionsAsync("2026-11-19T12:00");
        await Expect(ListDate()).ToHaveValueAsync("2026-11-19");
    }

    [Test]
    public async Task DateChangedInTheTimeList_IsThereAfterAReload()
    {
        await RecordInThePastWeekFromTheDetailAsync();

        await ListDate().FillAsync("2026-11-18");

        await WaitForCompletionsAsync("2026-11-18T12:00");

        await ReloadAsync();
        await OpenHabitAsync();
        await GridCell(WeekName(_pastWeek)).ClickAsync();

        await Expect(ListDate()).ToHaveValueAsync("2026-11-18");
    }

    [Test]
    public async Task DateAfterToday_IsRefused_AndTheInputShowsTheStoredDateAgain()
    {
        await RecordInThePastWeekFromTheDetailAsync();

        await ListDate().FillAsync("2026-11-26");

        await Expect(ListDate()).ToHaveValueAsync("2026-11-19");
        await WaitForCompletionsAsync("2026-11-19T12:00");
    }

    // Each click of a strip cell is a completion, as on a day.
    [Test]
    public async Task DoubleClickOnAPastWeek_WithThePromptOnNever_StoresTwoCompletions()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Week");
        await ToggleAsync("ShowSmallCalendarInRepeatPeriod");

        await OpenSidebarAsync("bi-gear");
        await Page.Locator("[data-settings-step-27] select").SelectOptionAsync("Never");
        await CloseSidebarAsync();

        await StripCell(WeekName(_pastWeek)).DblClickAsync();

        await Expect(StripCell(WeekName(_pastWeek))).ToHaveAttributeAsync("aria-label", $"{WeekName(_pastWeek)} — 2 times done");
        await Expect(Dialog()).ToHaveCountAsync(0);
        await WaitForCompletionsAsync("2026-11-19T12:00", "2026-11-19T12:00");
    }

    // --- The clock ---

    // Two minutes before the last midnight of a week, a month and a year, to three minutes after it.
    [TestCase("Week", "2026-11-29", "W48, Monday, November 23 - Sunday, November 29", "W49, Monday, November 30 - Sunday, December 6", "2026-11-30T00:03")]
    [TestCase("Month", "2026-11-30", "November 2026", "December 2026", "2026-12-01T00:03")]
    [TestCase("Year", "2026-12-31", "2026", "2027", "2027-01-01T00:03")]
    public async Task OverMidnight_TheStripEndsOnTheNewPeriod_AndAClickStoresInIt(string period, string lastDay, string before, string after, string stored)
    {
        await StartAtAsync(DateTime.ParseExact(lastDay, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(23).AddMinutes(58));
        await AddHabitAsync(period);
        await ToggleAsync("ShowSmallCalendarInRepeatPeriod");

        await Expect(StripCells().Last).ToHaveAttributeAsync("aria-label", new Regex($"^{Regex.Escape(before)} "));

        await Page.Clock.FastForwardAsync("05:00");

        // the sidebar changes the width of the list, which draws the strip again
        await OpenSidebarAsync("bi-gear");
        await CloseSidebarAsync();

        await Expect(StripCells().Last).ToHaveAttributeAsync("aria-label", new Regex($"^{Regex.Escape(after)} "));

        await StripCells().Last.ClickAsync();

        await Expect(Dialog()).ToHaveCountAsync(0);
        await WaitForCompletionsAsync(stored);
    }

    // January 1 2027 is a Friday, in week 53 of 2026.
    [Test]
    public async Task OnJanuaryFirstInWeek53_TheDetailOpensOnTheYearBefore()
    {
        await StartAtAsync(new DateTime(2027, 1, 1, 10, 0, 0));
        await AddHabitAsync("Week");
        await ToggleAsync("ShowLargeCalendarInRepeatPeriod");
        await OpenHabitAsync();

        await Expect(GridHeader()).ToHaveTextAsync("2026");
        await Expect(Page.Locator("#habit-component [data-habits-step-13] button[role='gridcell'].border-primary-subtle"))
            .ToHaveAttributeAsync("aria-label", new Regex("^W53, Monday, December 28 - Sunday, January 3 "));
    }

    // --- The keyboard ---

    private Task<string> ScrollAsync() =>
        Page.EvaluateAsync<string>("() => [...document.querySelectorAll('.child-column')].map(x => x.scrollTop).join(',') + ',' + window.scrollY");

    // The first cell of the year's grid, the one after it, and the one before it on the page of the year before.
    [TestCase("Week", "W1, Monday, December 29 - Sunday, January 4", "W2, Monday, January 5 - Sunday, January 11", "W52, Monday, December 22 - Sunday, December 28", "2025")]
    [TestCase("Month", "January 2026", "February 2026", "December 2025", "2025")]
    [TestCase("Year", "2015", "2016", "2014", "2003 - 2014")]
    public async Task ArrowKeys_MoveTheFocusOverTheEdgeOfThePage_AndThePageDoesNotScroll(string period, string first, string second, string before, string header)
    {
        await Page.SetViewportSizeAsync(1920, 600);
        await StartAtAsync(_now);
        await AddHabitAsync(period);
        await ToggleAsync("ShowLargeCalendarInRepeatPeriod");
        await OpenHabitAsync();

        await GridCell(first).FocusAsync();
        string scrollBefore = await ScrollAsync();

        await Page.Keyboard.PressAsync("ArrowRight");
        await Expect(GridCell(second)).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(GridCell(first)).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("ArrowLeft");
        await Expect(GridCell(before)).ToBeFocusedAsync();
        await Expect(GridHeader()).ToHaveTextAsync(header);

        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("ArrowUp");
        await Expect(GridCell(before)).ToBeFocusedAsync();

        Assert.That(await ScrollAsync(), Is.EqualTo(scrollBefore));
    }

    [Test]
    public async Task RepeatPeriodChangedInTheDetail_ThenAnArrowKey_MovesTheFocus()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Week");
        await ToggleAsync("ShowLargeCalendarInRepeatPeriod");
        await OpenHabitAsync();

        await Page.Locator("#habit-component select[aria-label='Repeat period']").SelectOptionAsync("Month");
        await Expect(GridCells()).ToHaveCountAsync(12);

        await GridCell(MonthName(new DateTime(2026, 1, 1))).FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");

        await Expect(GridCell(MonthName(new DateTime(2026, 2, 1)))).ToBeFocusedAsync();
    }

    // The pages stop at the first years a grid can show, and the presses past them log nothing.
    [Test]
    public async Task PageUpPressed300TimesInYears_LogsNoError()
    {
        await StartAtAsync(_now);
        await AddHabitAsync("Year");
        await ToggleAsync("ShowLargeCalendarInRepeatPeriod");
        await OpenHabitAsync();

        await GridCell("2015").FocusAsync();

        for (int i = 0; i < 300; i++)
            await Page.Keyboard.PressAsync("PageUp");

        await Expect(GridHeader()).Not.ToContainTextAsync("2026");
        await Expect(GridCells()).ToHaveCountAsync(12);
    }

    // --- Text that has to fit ---

    private static string Stamp(DateTime at) => at.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    // A weekly, a monthly and a yearly habit of Time and of Quantity, each with one completion in a past period of its unit
    // as long as that period allows, the widest status its cells can show: "160:05", "740:05", "1234:05" and "(1234.5)".
    private static string WriteSeed()
    {
        static object Habit(string title, int period, int metric, DateTime start, TimeSpan length, double quantity) => new
        {
            Title = title,
            RepeatCount = 1,
            RepeatInterval = 1,
            RepeatPeriod = period,
            DisplayMetric = metric,
            TargetQuantity = 1,
            Duration = "01:00:00",
            LastTimeDoneAt = Stamp(start + length),
            TimesDone = new[] { new { StartedAt = Stamp(start), CompletedAt = Stamp(start + length), Quantity = quantity } },
            IsDeleted = false,
            CreatedAt = Stamp(new DateTime(2014, 1, 1)),
            UpdatedAt = Stamp(new DateTime(2014, 1, 1))
        };

        DateTime week = _pastWeek.AddMinutes(30);
        DateTime month = new(2026, 10, 1, 0, 30, 0);
        DateTime year = new(2025, 1, 2, 0, 30, 0);

        object data = new
        {
            // Settings left out keep the model's defaults, where the prompt is Never, so the past periods ask as on a new install.
            Settings = new { ShowSmallCalendarInRepeatPeriod = true, ShowLargeCalendarInRepeatPeriod = true, CompletionTimePrompt = 1 },
            Categories = new object[]
            {
                new
                {
                    Title = "Periods",
                    Habits = new[]
                    {
                        Habit("Week time", 1, 1, week, new TimeSpan(160, 5, 0), 1),
                        Habit("Month time", 2, 1, month, new TimeSpan(740, 5, 0), 1),
                        Habit("Year time", 3, 1, year, new TimeSpan(1234, 5, 0), 1),
                        Habit("Week quantity", 1, 2, week, TimeSpan.FromHours(1), 1234.5),
                        Habit("Month quantity", 2, 2, month, TimeSpan.FromHours(1), 1234.5),
                        Habit("Year quantity", 3, 2, year, TimeSpan.FromHours(1), 1234.5)
                    }
                }
            }
        };

        string path = Path.Combine(Path.GetTempPath(), $"periods-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(data));
        return path;
    }

    private static readonly string[] _seededTitles = ["Week time", "Month time", "Year time", "Week quantity", "Month quantity", "Year quantity"];

    private async Task ImportSeedAsync()
    {
        string seed = WriteSeed();

        await OpenSidebarAsync("bi-database");
        await Page.Locator("input[type='file'].d-none").SetInputFilesAsync(seed);
        await Page.Locator("[data-import-summary] button.btn-primary").ClickAsync();
        await WaitForIndexedDbAsync("TimeEntity", "times => times.length == 6");
        await CloseSidebarAsync();

        File.Delete(seed);
    }

    private async Task SetLanguageAsync(string language)
    {
        await OpenSidebarAsync("bi-gear");
        await Page.Locator("[data-settings-step-20] select").SelectOptionAsync(language);
        await CloseSidebarAsync();
    }

    // The text of a cell past its inner edges, a box whose text runs past it, or anything past the window's right edge.
    private Task<string[]> OverflowsAsync(string root) => Page.EvaluateAsync<string[]>("""
        root => {
            const failures = [];
            for (const scope of document.querySelectorAll(root)) {
                for (const cell of scope.querySelectorAll("button[role='gridcell']")) {
                    const box = cell.getBoundingClientRect();
                    const left = box.left + cell.clientLeft;
                    const right = left + cell.clientWidth;
                    for (const text of cell.children) {
                        const rect = text.getBoundingClientRect();
                        if (rect.width > 0 && (rect.left < left - 0.5 || rect.right > right + 0.5))
                            failures.push(`past its cell: ${text.textContent} in ${cell.getAttribute('aria-label')}`);
                    }
                }
                for (const element of scope.querySelectorAll('.input-group .input-group-text, .input-group button, .input-group input, button[role="gridcell"]')) {
                    if (element.scrollWidth > element.clientWidth + 1)
                        failures.push(`text past its box: ${element.textContent.trim() || element.value}`);
                    if (element.getBoundingClientRect().right > window.innerWidth + 0.5)
                        failures.push(`past the window: ${element.textContent.trim() || element.value || element.getAttribute('aria-label')}`);
                }
            }
            return failures;
        }
        """, root);

    // The cell with the most text, the one with the long completion, selected so that it has the thick border and the time list.
    private async Task SelectTheWidestCellAsync()
    {
        int index = await Page.EvaluateAsync<int>("""
            () => {
                const cells = [...document.querySelectorAll("#habit-component [data-habits-step-13] button[role='gridcell']")];
                let widest = 0;
                cells.forEach((cell, i) => { if (cell.textContent.trim().length > cells[widest].textContent.trim().length) widest = i; });
                return widest;
            }
            """);

        await GridCells().Nth(index).ClickAsync();
        await Expect(ListDate()).ToHaveCountAsync(1);
    }

    // Wasm loads its culture data by the browser's locale, and the browser of the tests is English.
    [Test]
    public async Task EveryLanguage_TheTextOfEveryCellFitsInBothCalendars()
    {
        await StartAtAsync(_now);
        await ImportSeedAsync();

        await OpenSidebarAsync("bi-gear");
        string[] languages = await Page.Locator("[data-settings-step-20] select option").EvaluateAllAsync<string[]>("options => options.map(x => x.value)");
        await CloseSidebarAsync();

        List<string> failures = [];

        foreach (string language in languages)
        {
            await SetLanguageAsync(language);

            failures.AddRange((await OverflowsAsync("[data-habits-step-6]")).Select(x => $"{language} strip: {x}"));

            foreach (string title in _seededTitles)
            {
                await OpenHabitAsync(title);
                await SelectTheWidestCellAsync();

                failures.AddRange((await OverflowsAsync("#habit-component [data-habits-step-13]")).Select(x => $"{language} {title}: {x}"));

                await Page.Locator("[data-habits-step-11]").ClickAsync();
                await Expect(Page.Locator("#habit-component")).ToHaveCountAsync(0);
            }
        }

        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }

    // What does not fit in the dialog: a label whose text runs past it, or the dialog past the window's edge.
    private Task<string[]> DialogOverflowsAsync() => Page.EvaluateAsync<string[]>("""
        () => {
            const failures = [];
            const dialog = document.querySelector('#completion-modal .modal-content').getBoundingClientRect();
            if (dialog.left < 0 || dialog.right > window.innerWidth + 0.5)
                failures.push(`dialog from ${dialog.left} to ${dialog.right}`);
            for (const element of document.querySelectorAll('#completion-modal .input-group-text, #completion-modal-title, #completion-modal-ok, #completion-modal input')) {
                if (element.scrollWidth > element.clientWidth + 1)
                    failures.push(`text past its box: ${element.textContent.trim() || element.value}`);
                if (element.getBoundingClientRect().right > window.innerWidth + 0.5)
                    failures.push(`past the window: ${element.textContent.trim() || element.value}`);
            }
            return failures;
        }
        """);

    [Test]
    public async Task PhoneWidth_TheGridsTheHeaderTheTimeListAndTheDialogFit_InEnglishGermanAndFinnish()
    {
        await Page.SetViewportSizeAsync(384, 800);
        await StartAtAsync(_now);
        await ImportSeedAsync();

        List<string> failures = [];

        foreach (string language in new[] { "en", "de", "fi" })
        {
            await SetLanguageAsync(language);

            foreach (string title in new[] { "Week time", "Month quantity", "Year time" })
            {
                await OpenHabitAsync(title);
                await SelectTheWidestCellAsync();

                failures.AddRange((await OverflowsAsync("#habit-component [data-habits-step-13]")).Select(x => $"{language} {title}: {x}"));

                await Page.Locator("[data-habits-step-11]").ClickAsync();
                await Expect(Page.Locator("#habit-component")).ToHaveCountAsync(0);
            }

            // the first cell of a strip is always a past period, which asks for the date
            await StripCells().First.ClickAsync();
            await Expect(Date()).ToBeVisibleAsync();

            failures.AddRange((await DialogOverflowsAsync()).Select(x => $"{language} dialog: {x}"));

            await Page.Keyboard.PressAsync("Escape");
            await Expect(Dialog()).ToHaveCountAsync(0);
        }

        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }
}
