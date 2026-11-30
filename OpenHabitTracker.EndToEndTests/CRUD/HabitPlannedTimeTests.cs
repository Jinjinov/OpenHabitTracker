using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.CRUD;

// Prerequisite: publish OpenHabitTracker.Blazor.Wasm to IIS at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The time of day a habit is meant for, and the reminder before it.
[TestFixture]
public class HabitPlannedTimeTests : BaseTest
{
    private const string Title = "Read";

    [SetUp]
    public async Task SetUp()
    {
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    private ILocator TitleButton(string title) => Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = title });

    private ILocator DetailTime() => Page.Locator("#habit-component [data-habits-step-17] input[type='time']");

    // The new habit form has one time input, and the detail is closed while the form is open.
    private ILocator FormTime() => Page.Locator("input[type='time']");

    private async Task OpenHabitAsync(string title = Title)
    {
        await TitleButton(title).ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
    }

    private async Task CloseHabitAsync()
    {
        await Page.Locator("[data-habits-step-11]").ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToHaveCountAsync(0);
    }

    private async Task ReloadAndOpenAsync()
    {
        await Page.ReloadAsync();
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
        await NavigateToAsync("[data-main-step-5]");
        await OpenHabitAsync();
    }

    private async Task AddHabitAsync(string title, string? plannedTime)
    {
        await Page.Locator("button.btn-plain.input-group").ClickAsync();
        await Page.Locator("input[aria-required='true']").FillAsync(title);

        if (plannedTime is not null)
        {
            await FormTime().FillAsync(plannedTime);
            await FormTime().BlurAsync();
        }

        await Expect(Page.Locator("button:has(i.bi-floppy)")).ToBeEnabledAsync();
        await Page.Locator("button:has(i.bi-floppy)").ClickAsync();
        await Expect(Page.Locator("button:has(i.bi-floppy)")).ToHaveCountAsync(0);
    }

    // TimeOnly is stored as a string, so the predicate matches its start; a habit without a time has none, or null.
    private Task WaitForStoredTimeAsync(string title, string? plannedTime) =>
        WaitForIndexedDbAsync("HabitEntity", plannedTime is null
            ? $"habits => habits.some(h => (h.title ?? h.Title) == '{title}' && (h.plannedTime ?? h.PlannedTime) == null)"
            : $"habits => habits.some(h => (h.title ?? h.Title) == '{title}' && String(h.plannedTime ?? h.PlannedTime).startsWith('{plannedTime}'))");

    [Test]
    public async Task TimeFromTheNewHabitForm_IsThereAfterAReload()
    {
        await AddHabitAsync(Title, "18:30");
        await WaitForStoredTimeAsync(Title, "18:30");

        await ReloadAndOpenAsync();

        await Expect(DetailTime()).ToHaveValueAsync("18:30");
    }

    [Test]
    public async Task NextNewHabit_StartsWithoutATime()
    {
        await AddHabitAsync(Title, "18:30");

        await Page.Locator("button.btn-plain.input-group").ClickAsync();

        await Expect(FormTime()).ToHaveValueAsync("");
    }

    [Test]
    public async Task TimeSetAndClearedInTheDetail_IsThereAfterAReload()
    {
        await AddHabitAsync(Title, null);
        await OpenHabitAsync();

        await DetailTime().FillAsync("07:15");
        await DetailTime().BlurAsync();
        await WaitForStoredTimeAsync(Title, "07:15");

        await ReloadAndOpenAsync();
        await Expect(DetailTime()).ToHaveValueAsync("07:15");

        await DetailTime().FillAsync("");
        await DetailTime().BlurAsync();
        await WaitForStoredTimeAsync(Title, null);

        await ReloadAndOpenAsync();
        await Expect(DetailTime()).ToHaveValueAsync("");
    }

    // A habit saved by a version before the time has no such property in its record.
    [Test]
    public async Task RecordWithoutTheTime_OpensWithoutATimeAndCanBeGivenOne()
    {
        await AddHabitAsync(Title, "18:30");
        await WaitForStoredTimeAsync(Title, "18:30");

        await Page.EvaluateAsync("""
            async () => {
                const db = await new Promise((resolve, reject) => {
                    const request = indexedDB.open('OpenHabitTracker');
                    request.onsuccess = () => resolve(request.result);
                    request.onerror = () => reject(request.error);
                });
                const store = db.transaction('HabitEntity', 'readwrite').objectStore('HabitEntity');
                const habits = await new Promise(resolve => { const request = store.getAll(); request.onsuccess = () => resolve(request.result); });
                for (const habit of habits) {
                    delete habit.plannedTime;
                    delete habit.PlannedTime;
                    store.put(habit);
                }
                await new Promise(resolve => store.transaction.oncomplete = resolve);
                db.close();
            }
            """);

        await ReloadAndOpenAsync();

        await Expect(DetailTime()).ToHaveValueAsync("");

        await DetailTime().FillAsync("06:45");
        await DetailTime().BlurAsync();
        await WaitForStoredTimeAsync(Title, "06:45");
    }

    [TestCase("[data-data-step-8]")]
    [TestCase("[data-data-step-10]")]
    public async Task Backup_ExportedAndImportedAfterDeleteAllData_KeepsTheTime(string exportButton)
    {
        await AddHabitAsync(Title, "21:05");
        await WaitForStoredTimeAsync(Title, "21:05");

        await OpenSidebarAsync("bi-database");
        IDownload download = await Page.RunAndWaitForDownloadAsync(() => Page.Locator(exportButton).ClickAsync());
        string exportedFilePath = Path.Combine(Path.GetTempPath(), $"planned-time-{Guid.NewGuid():N}-{download.SuggestedFilename}");
        await download.SaveAsAsync(exportedFilePath);

        await Page.Locator("[data-data-step-7]").ClickAsync();
        await CloseSidebarAsync();
        await Expect(TitleButton(Title)).ToHaveCountAsync(0);

        await OpenSidebarAsync("bi-database");
        await Page.Locator("input[type='file'].d-none").SetInputFilesAsync(exportedFilePath);
        await Page.Locator("[data-import-summary] button.btn-primary").ClickAsync();
        await WaitForStoredTimeAsync(Title, "21:05");
        await CloseSidebarAsync();

        await OpenHabitAsync();

        await Expect(DetailTime()).ToHaveValueAsync("21:05");

        File.Delete(exportedFilePath);
    }

    // What does not fit in the row: a label whose text runs past it, or anything past the window's right edge.
    private Task<string[]> OverflowsAsync(string row) => Page.EvaluateAsync<string[]>($$"""
        () => {
            const root = document.querySelector("{{row}}");
            const failures = [];
            for (const element of root.querySelectorAll('.input-group-text, input')) {
                const rect = element.getBoundingClientRect();
                if (element.scrollWidth > element.clientWidth + 1)
                    failures.push(`text past its box: ${element.textContent.trim() || element.value}`);
                if (rect.right > window.innerWidth + 0.5)
                    failures.push(`past the window: ${element.textContent.trim() || element.value}`);
            }
            return failures;
        }
        """);

    // Every language at the narrowest width the app is laid out for, in the detail and in the new habit form.
    [Test]
    public async Task EveryLanguage_TheTimeRowFitsAtPhoneWidth()
    {
        await Page.SetViewportSizeAsync(384, 800);

        await AddHabitAsync(Title, "18:30");

        await OpenSidebarAsync("bi-gear");
        string[] languages = await Page.Locator("[data-settings-step-20] select option").EvaluateAllAsync<string[]>("options => options.map(x => x.value)");
        await CloseSidebarAsync();

        List<string> failures = [];

        foreach (string language in languages)
        {
            await OpenSidebarAsync("bi-gear");
            await Page.Locator("[data-settings-step-20] select").SelectOptionAsync(language);
            await CloseSidebarAsync();

            await OpenHabitAsync();
            failures.AddRange((await OverflowsAsync("#habit-component [data-habits-step-17]")).Select(x => $"{language} detail: {x}"));
            await CloseHabitAsync();

            await Page.Locator("button.btn-plain.input-group").ClickAsync();
            failures.AddRange((await OverflowsAsync("div.input-group:has(input[type='time'])")).Select(x => $"{language} form: {x}"));
            await Page.Locator("button:has(i.bi-x-square)").ClickAsync();
        }

        Assert.Multiple(() =>
        {
            Assert.That(languages, Has.Length.EqualTo(20));
            Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
        });
    }

    // Headless Chromium has no notification presenter, so the page gets a Notification that records what it is given,
    // with the permission granted.
    private async Task StartWithRecordedNotificationsAsync(DateTime at)
    {
        await Page.AddInitScriptAsync("""
            window.shownNotifications = [];
            window.Notification = class {
                static permission = 'granted';
                static requestPermission() { return Promise.resolve('granted'); }
                constructor(title, options) {
                    this.title = title;
                    this.body = options?.body ?? '';
                    window.shownNotifications.push(this);
                }
                close() { }
            };
            """);

        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = at });
        await GotoAsync();

        // a body in one time format, and a reminder 15 minutes before the planned time
        await OpenSidebarAsync("bi-gear");
        await Page.Locator("[data-settings-step-23] select").SelectOptionAsync("HH:mm");
        await Page.Locator("[data-settings-step-36] select").Nth(1).SelectOptionAsync("15");
        await WaitForIndexedDbAsync("SettingsEntity", "settings => settings.some(s => (s.notificationLeadMinutes ?? s.NotificationLeadMinutes) === 15 && (s.timeFormat ?? s.TimeFormat) === 'HH:mm')");
        await CloseSidebarAsync();

        await NavigateToAsync("[data-main-step-5]");
    }

    private Task<string[]> ShownNotificationsAsync() =>
        Page.EvaluateAsync<string[]>("() => window.shownNotifications.map(x => `${x.title}|${x.body}`)");

    private async Task WaitForShownNotificationsAsync(int count)
    {
        await Page.WaitForFunctionAsync($"() => window.shownNotifications.length >= {count}");
    }

    [Test]
    public async Task HabitReminder_ShownBeforeThePlannedTime_ItsClickOpensTheHabit()
    {
        await StartWithRecordedNotificationsAsync(new DateTime(2026, 11, 23, 8, 0, 0));

        await AddHabitAsync("Walk", null);
        await AddHabitAsync(Title, "09:00");
        await WaitForStoredTimeAsync(Title, "09:00");

        await Page.Clock.FastForwardAsync("46:00");
        await WaitForShownNotificationsAsync(1);

        Assert.That(await ShownNotificationsAsync(), Is.EqualTo(new[] { "Read|09:00" }));

        await Page.EvaluateAsync("() => window.shownNotifications[0].onclick()");

        await Expect(Page.Locator("#habit-component input[aria-label='Habit title']")).ToHaveValueAsync(Title);
    }

    // The done habit's reminder would come at 08:45, the other one's at 09:15: only the second is shown.
    [Test]
    public async Task HabitReminder_DoneBefore_IsNotShown()
    {
        await StartWithRecordedNotificationsAsync(new DateTime(2026, 11, 23, 8, 0, 0));

        // done on the small calendar while it is the only habit
        await AddHabitAsync("Walk", "09:00");
        await Page.Locator("[data-habits-step-6] button[role='gridcell'].border-primary-subtle").ClickAsync();
        await WaitForIndexedDbAsync("TimeEntity", "times => times.length == 1 && (times[0].completedAt ?? times[0].CompletedAt) != null");

        await AddHabitAsync(Title, "09:30");

        await Page.Clock.FastForwardAsync("46:00");
        await Page.Clock.FastForwardAsync("30:00");
        await WaitForShownNotificationsAsync(1);

        Assert.That(await ShownNotificationsAsync(), Is.EqualTo(new[] { "Read|09:30" }));
    }
}
