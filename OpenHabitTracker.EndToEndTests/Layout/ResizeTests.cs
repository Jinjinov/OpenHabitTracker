using System.Diagnostics;

namespace OpenHabitTracker.EndToEndTests.Layout;

// Prerequisite: Scripts/publish-to-iis.ps1 has published the current source to http://localhost, which ServedBuild checks.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The habit column while the window changes its width: the small calendars show the days that fit, and today, the last one, is never cut off.
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.All)]
public class ResizeTests : BaseTest
{
    // A long list brings a scrollbar, which takes width from the column.
    protected override bool HideScrollbars => false;

    // The days that fit are counted from the width without the padding: all of it for a strip below the title,
    // and what the title's 350 px leave for one beside it.
    private const string FindFaults = """
        () => {
            const column = [...document.querySelectorAll('.child-column')].find(x => x.querySelector('[data-habits-step-6]'));
            if (!column)
                return ['no small calendar on the page'];
            const css = getComputedStyle(column);
            const box = column.getBoundingClientRect();
            const bar = column.offsetWidth - column.clientWidth;
            const right = box.right - bar - parseFloat(css.paddingRight);
            const width = Math.floor(box.width - bar - parseFloat(css.paddingLeft) - parseFloat(css.paddingRight));
            const faults = [];
            for (const strip of column.querySelectorAll('[data-habits-step-6]')) {
                const cells = [...strip.querySelectorAll('[role="gridcell"]')];
                const title = strip.closest('.oht-habit-row').querySelector('[data-habits-step-2]').getBoundingClientRect();
                const beside = strip.getBoundingClientRect().top < title.bottom - 1;
                const expected = Math.floor((beside ? width - 350 : width) / 50);
                const today = cells[cells.length - 1];
                if (cells.length !== expected)
                    faults.push(`${cells.length} days instead of ${expected} in ${width} px`);
                if (!today?.classList.contains('oht-today'))
                    faults.push('the last day is not today');
                else if (today.getBoundingClientRect().right > right + 0.5)
                    faults.push(`today is cut off by ${Math.round(today.getBoundingClientRect().right - right)} px`);
            }
            return [...new Set(faults)];
        }
        """;

    private static readonly DateTime _now = new(2026, 11, 25, 8, 0, 0);

    // The browser reports the new width after the layout, so a fault may be there for a moment.
    private async Task AssertTheDaysFitAsync(string when)
    {
        Stopwatch waited = Stopwatch.StartNew();

        string[] faults = await Page.EvaluateAsync<string[]>(FindFaults);

        while (faults.Length > 0 && waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(50);
            faults = await Page.EvaluateAsync<string[]>(FindFaults);
        }

        Assert.That(faults, Is.Empty, $"{when}: {string.Join(", ", faults)}");
    }

    private Task ResizeAsync(int width, int height = 900) => Page.SetViewportSizeAsync(width, height);

    // Starts in a window of this size on Home, which is the start page, with the example data.
    private async Task StartOnHomeAsync(int width, int height)
    {
        await GotoAsync();
        await LoadExamplesViaUiAsync();
        await OpenSidebarAsync("bi-gear");
        await Page.Locator("select[aria-label='Start page']").SelectOptionAsync("");
        await WaitForIndexedDbAsync("SettingsEntity", "items => items.length > 0 && items.every(x => (x.startPage ?? x.StartPage) === '')");

        await ResizeAsync(width, height);
        await GotoAsync();
        await Expect(Page.Locator("[data-habits-step-6]").First).ToBeVisibleAsync();
    }

    private async Task StartOnHabitsAsync(int width, int height)
    {
        await StartOnHomeAsync(width, height);
        await OpenHabitsAsync();
    }

    private async Task OpenHabitsAsync()
    {
        await Page.Locator("[data-main-step-5]").ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]")).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-habits-step-6]").First).ToBeVisibleAsync();
    }

    // The script itself, observing an element of the test, with a recorder in place of the page.
    [Test]
    public async Task Observer_ReportsEachNewWidthOnce_RoundedDown_AndNothingElse()
    {
        await GotoAsync();

        double[] reports = await Page.EvaluateAsync<double[]>("""
            async () => {
                const script = await import(new URL('_content/OpenHabitTracker.Blazor/jsInterop.js', document.baseURI).href);
                const reports = [];
                const page = { invokeMethodAsync: (method, width) => { reports.push(method === 'OnWidthChanged' ? width : -1); return Promise.reject(new Error('gone')); } };
                const drawn = async () => { for (let i = 0; i < 3; i++) await new Promise(requestAnimationFrame); };
                const element = document.createElement('div');
                element.style.cssText = 'box-sizing: border-box; padding: 0 16px; width: 332px; height: 10px;';
                document.body.append(element);

                script.observeElementWidth('test', element, page);
                await drawn();
                element.style.height = '200px';
                await drawn();
                element.style.width = '182.9px';
                await drawn();
                element.style.width = '182.1px';
                await drawn();
                element.remove();
                await drawn();
                document.body.append(element);
                element.style.width = '432px';
                await drawn();
                script.unobserveElementWidth('test');
                script.unobserveElementWidth('test');
                element.style.width = '532px';
                await drawn();
                element.remove();

                return reports;
            }
            """);

        Assert.That(reports, Is.EqualTo(new double[] { 300, 150, 400 }));
    }

    [TestCase(1920, 900)]
    [TestCase(900, 1920)]
    [TestCase(767, 768)]
    [TestCase(768, 767)]
    [TestCase(900, 500)]
    public async Task WindowMadeNarrowerOrWider_TheDaysFit(int before, int after)
    {
        await StartOnHabitsAsync(before, 900);
        await AssertTheDaysFitAsync($"at {before}");

        await ResizeAsync(after);
        await AssertTheDaysFitAsync($"from {before} to {after}");

        await ResizeAsync(before);
        await AssertTheDaysFitAsync($"back at {before}");
    }

    [TestCase(360, 800, false)]
    [TestCase(800, 360, false)]
    [TestCase(412, 915, false)]
    [TestCase(915, 412, false)]
    [TestCase(360, 800, true)]
    [TestCase(800, 360, true)]
    [TestCase(412, 915, true)]
    [TestCase(915, 412, true)]
    [TestCase(800, 1280, true)]
    [TestCase(1280, 800, true)]
    public async Task DeviceTurned_TheDaysFit(int width, int height, bool home)
    {
        if (home)
            await StartOnHomeAsync(width, height);
        else
            await StartOnHabitsAsync(width, height);

        await ResizeAsync(height, width);
        await AssertTheDaysFitAsync($"turned to {height}x{width}");

        await ResizeAsync(width, height);
        await AssertTheDaysFitAsync($"turned back to {width}x{height}");
    }

    [Test]
    public async Task SidebarOpenedAndClosedAfterAResize_TheDaysFit()
    {
        await StartOnHabitsAsync(1000, 900);
        await ResizeAsync(1300);

        await Page.Locator("[data-main-step-6]").ClickAsync();
        await Expect(Page.Locator("#sidebar-container")).ToBeVisibleAsync();
        await AssertTheDaysFitAsync("with the sidebar");

        await Page.Locator("#closeSidebar").ClickAsync();
        await Expect(Page.Locator("#sidebar-container")).ToHaveCountAsync(0);
        await AssertTheDaysFitAsync("without the sidebar");
    }

    [Test]
    public async Task HorizontalSpace_FromNoneToTheMost_TheDaysFitOnHabitsAndOnHome()
    {
        await StartOnHabitsAsync(1920, 900);

        for (int space = 0; space <= 5; space++)
        {
            await OpenSidebarAsync("bi-gear");
            await Page.Locator("select[aria-label='Horizontal space']").SelectOptionAsync(space.ToString());
            await CloseSidebarAsync();
            await AssertTheDaysFitAsync($"space {space} on Habits");

            await Page.Locator("[data-main-step-2]").ClickAsync();
            await Expect(Page.Locator("[data-notes-step-2]").First).ToBeVisibleAsync();
            await AssertTheDaysFitAsync($"space {space} on Home");

            await OpenHabitsAsync();
        }
    }

    // With the sidebar the column is about as wide as the 400 px that put the strip beside the title. The scrollbar takes it below them,
    // the strips move below the titles and make the list longer, and that must be the end of it.
    [TestCase(768)]
    [TestCase(776)]
    [TestCase(790)]
    public async Task ScrollbarAtTheWidthWhereTheStripMoves_TheLayoutSettles(int width)
    {
        await StartOnHabitsAsync(width, 400);
        await Page.Locator("[data-main-step-6]").ClickAsync();
        await Expect(Page.Locator("#sidebar-container")).ToBeVisibleAsync();
        await AssertTheDaysFitAsync("with the sidebar");

        const string column = "#main-content > .child-column:not(#sidebar-container)";

        Assert.That(await Page.Locator(column).EvaluateAsync<int>("column => column.offsetWidth - column.clientWidth"), Is.GreaterThan(0), "The list has no scrollbar");

        // the observer tells of its start once
        int changes = await Page.Locator(column).EvaluateAsync<int>("""
            async column => {
                let changes = -1;
                const observer = new ResizeObserver(() => changes++);
                observer.observe(column);
                for (let i = 0; i < 30; i++)
                    await new Promise(requestAnimationFrame);
                observer.disconnect();
                return changes;
            }
            """);

        Assert.That(changes, Is.Zero, "The column keeps changing its size");
    }

    [Test]
    public async Task ResizedOnAnotherPage_TheDaysFitWhenTheHabitsOpenAgain()
    {
        await StartOnHabitsAsync(1200, 900);

        await Page.Locator("[data-main-step-3]").ClickAsync();
        await Expect(Page.Locator("[data-habits-step-6]")).ToHaveCountAsync(0);
        await ResizeAsync(412);

        await OpenHabitsAsync();
        await AssertTheDaysFitAsync("opened again");

        await ResizeAsync(1200);
        await AssertTheDaysFitAsync("resized after that");
    }

    // The clock of the browser stands still, so nothing here may wait for a timer.
    private async Task StartWithTheClockAsync(int width, int height)
    {
        await ResizeAsync(width, height);
        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = _now });
        await GotoAsync();
        await NavigateToAsync("[data-main-step-5]");
    }

    [Test]
    public async Task TodayTappedAfterAResize_IsRecordedToday()
    {
        await StartWithTheClockAsync(915, 412);
        await AddItemAsync("Read");

        await ResizeAsync(412, 915);
        await AssertTheDaysFitAsync("turned");
        await Page.Locator("[data-habits-step-6] button[role='gridcell']").Last.ClickAsync();

        await WaitForIndexedDbAsync("TimeEntity", "times => times.length === 1 && String(times[0].startedAt ?? times[0].StartedAt).startsWith('2026-11-25T08:')");
    }

    // The strip goes from below the title to beside it, where it is another calendar.
    [Test]
    public async Task CompletionDialogOpenWhileTurned_KeepsWhatWasEntered()
    {
        await StartWithTheClockAsync(360, 800);
        await AddItemAsync("Read");

        await Page.Locator("[data-habits-step-6] button[role='gridcell']").Nth(0).ClickAsync();
        await Page.Locator("#completion-modal-time").FillAsync("09:15");

        await ResizeAsync(800, 360);
        await AssertTheDaysFitAsync("turned");

        await Expect(Page.Locator("#completion-modal-time")).ToHaveValueAsync("09:15");
        await Page.Locator("#completion-modal-ok").ClickAsync();

        await WaitForIndexedDbAsync("TimeEntity", "times => times.length === 1 && String(times[0].startedAt ?? times[0].StartedAt).includes('T09:15')");
    }

    // The slow habit is first when its detail opens. Hours later the quick one is more overdue, and the first redraw puts it first.
    [Test]
    public async Task HalfTypedTitle_SurvivesAResizeThatSortsTheListAnew()
    {
        await StartWithTheClockAsync(412, 915);
        await AddItemAsync("Slow");
        await AddItemAsync("Quick");

        ILocator titles = Page.Locator("[data-habits-step-2]");
        ILocator input = Page.Locator("#habit-component input[aria-label='Habit title']");

        await titles.Filter(new LocatorFilterOptions { HasText = "Slow" }).ClickAsync();
        ILocator interval = Page.Locator("#habit-component input[id^='intervalInput']");
        await interval.FillAsync("4");
        await interval.BlurAsync();
        await WaitForIndexedDbAsync("HabitEntity", "habits => habits.some(h => (h.repeatInterval ?? h.RepeatInterval) === 4)");
        await Page.Locator("[data-habits-step-11]").ClickAsync();

        await Page.Clock.FastForwardAsync("10:00:00");
        await Page.Locator(".oht-habit-row").Filter(new LocatorFilterOptions { HasText = "Quick" }).Locator("button[role='gridcell']").Last.ClickAsync();
        await Expect(titles).ToHaveTextAsync(["Slow", "Quick"]);

        await titles.First.ClickAsync();
        await input.FocusAsync();
        await input.PressAsync("End");
        await input.PressSequentiallyAsync(" reading");

        await Page.Clock.FastForwardAsync("04:00:00");
        await ResizeAsync(800, 915);
        await AssertTheDaysFitAsync("resized");

        Assert.That(await Page.EvaluateAsync<bool>("() => document.querySelector('#habit-component').getBoundingClientRect().top > document.querySelector('[data-habits-step-2]').getBoundingClientRect().top"), Is.True, "The order did not change");
        await Expect(input).ToHaveValueAsync("Slow reading");

        await input.FocusAsync();
        await input.PressAsync("End");
        await input.PressSequentiallyAsync(" list");
        await input.BlurAsync();

        await WaitForIndexedDbAsync("HabitEntity", "habits => habits.some(h => (h.title ?? h.Title) === 'Slow reading list')");
    }
}
