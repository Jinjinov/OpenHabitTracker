// The width tests are the only parallel ones. Each starts a browser and the whole app, and four at a time leave room for the default timeouts.
[assembly: LevelOfParallelism(4)]

namespace OpenHabitTracker.EndToEndTests.Layout;

// What changes with the width of the window:
//   below 350   the sidebar, the large calendar and the picker of repeat days shrink with the window; from 350 they have a fixed size
//   up to 380   the icons of the top bar move closer together
//   from 400    the calendar strip stands beside the habit's title, measured on the list's column
//   below 768   the sidebar covers the page, and the whole page is one scroller
//   from 768    the sidebar stands beside the page, every column scrolls on its own, and the top bar has no Home
//   from 1280   an open item has a column of its own, and Home is back in the top bar
// The app reads the width of the window once, at its start, so every width is a start of its own.
// What follows a window that changes while the app is open is in ResizeTests.
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.All)]
public class WidthTests : BaseTest
{
    // Playwright fills the properties of a type it creates without arguments.
    private sealed class Box
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Right { get; set; }
        public double Bottom { get; set; }
    }

    // A select without an option for its value shows nothing. Everything past the window or its column is cut off or scrolls sideways,
    // except inside an element that scrolls or clips on purpose, like the year calendar of the habit charts.
    private const string FindFaults = """
        () => {
            const faults = new Set();
            const width = document.documentElement.clientWidth;
            const visible = element => element.offsetParent && element.getBoundingClientRect().width > 0;
            const name = element => element.tagName.toLowerCase() + ' ' + (element.getAttribute('aria-label') || element.id || element.textContent.trim().slice(0, 40));
            const isLayout = element => element.id === 'main-content' || element.matches('.child-column, .container-fluid');
            const clipped = element => {
                for (let parent = element.parentElement; parent; parent = parent.parentElement)
                    if (!isLayout(parent) && getComputedStyle(parent).overflowX !== 'visible')
                        return true;
                return false;
            };
            for (const select of document.querySelectorAll('select'))
                if (visible(select) && select.selectedIndex === -1)
                    faults.add('blank: ' + name(select));
            for (const element of document.querySelectorAll('nav *, main *')) {
                if (!visible(element) || clipped(element))
                    continue;
                const box = element.getBoundingClientRect();
                if (box.right > width + 1 || box.left < -1)
                    faults.add('past the window: ' + name(element));
            }
            for (const column of document.querySelectorAll('.child-column'))
                if (column.scrollWidth > column.clientWidth + 1)
                    faults.add('scrolls sideways: ' + (column.id || 'page'));
            return [...faults].slice(0, 5);
        }
        """;

    private readonly List<string> _faults = [];

    // Only a fault that stays is one: opening a sidebar narrows the column first and measures the calendar strips after it.
    private async Task CheckAsync(string screen)
    {
        System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();

        string[] faults = await Page.EvaluateAsync<string[]>(FindFaults);

        while (faults.Length > 0 && waited.Elapsed < TimeSpan.FromSeconds(2))
        {
            await Task.Delay(50);
            faults = await Page.EvaluateAsync<string[]>(FindFaults);
        }

        _faults.AddRange(faults.Select(x => $"{screen}: {x}"));
    }

    private async Task StartAsync(int width, int height = 900)
    {
        await GotoAsync();
        await LoadExamplesViaUiAsync();

        // Home is the start page whose option depends on the width.
        await OpenFromMenuAsync("bi-gear");
        await Page.Locator("select[aria-label='Start page']").SelectOptionAsync("");
        await WaitForIndexedDbAsync("SettingsEntity", "items => items.length > 0 && items.every(x => (x.startPage ?? x.StartPage) === '')");

        await Page.SetViewportSizeAsync(width, height);
        await GotoAsync();
        await Expect(Page.Locator("[data-notes-step-2]").First).ToBeVisibleAsync();
    }

    private async Task OpenFromMenuAsync(string icon)
    {
        await Page.Locator("[data-main-step-1]").ClickAsync();
        await Page.Locator($"div[role='menu'] button:has(i.{icon})").ClickAsync();
        await Expect(Page.Locator("#closeSidebar")).ToBeVisibleAsync();
    }

    private async Task CloseTheSidebarAsync()
    {
        await Page.Locator("#closeSidebar").ClickAsync();
        await Expect(Page.Locator("#sidebar-container")).ToHaveCountAsync(0);
    }

    private Task<Box> BoxAsync(string selector) => Page.Locator(selector).First.EvaluateAsync<Box>("""
        element => {
            const box = element.getBoundingClientRect();
            return { left: box.left, top: box.top, right: box.right, bottom: box.bottom };
        }
        """);

    [Test]
    public async Task EveryScreen_FitsTheWindow_AndNoSelectIsBlank(
        [Values(320, 360, 380, 381, 440, 600, 767, 768, 800, 1024, 1279, 1280, 1440, 1920)] int width)
    {
        await StartAsync(width);

        // Every sidebar beside every page, because they share the width.
        string[] sidebars = ["bi-trash", "bi-search", "bi-gear", "bi-tag", "bi-database", "bi-info-circle"];

        async Task CheckSidebarsAsync(string page)
        {
            await CheckAsync(page);

            foreach (string sidebar in sidebars)
            {
                await OpenFromMenuAsync(sidebar);

                if (sidebar == "bi-database")
                {
                    await Page.Locator("[data-data-step-3]").ClickAsync(); // the template tree
                    await Page.Locator("[data-data-step-4] button").First.ClickAsync();
                    await Expect(Page.Locator("[data-data-step-5]").First).ToBeVisibleAsync();
                }

                await CheckAsync($"{page}, {sidebar}");
                await CloseTheSidebarAsync();
            }

            await Page.Locator("[data-main-step-1]").ClickAsync();
            await CheckAsync($"{page}, menu");
            await Page.Locator("[data-main-step-1]").ClickAsync();
            await Expect(Page.Locator("#sidebar-container")).ToHaveCountAsync(0);
        }

        // In between, the app does not offer Home.
        if (width is < 768 or >= 1280)
            await CheckSidebarsAsync("home");

        (string Name, int Link, string Close)[] pages =
        [
            ("notes", 3, "[data-notes-step-7]"),
            ("tasks", 4, "[data-tasks-step-10]"),
            ("habits", 5, "[data-habits-step-11]")
        ];

        foreach ((string name, int link, string close) in pages)
        {
            ILocator titles = Page.Locator($"[data-{name}-step-2]");

            await Page.Locator($"[data-main-step-{link}]").ClickAsync();
            await Expect(titles.First).ToBeVisibleAsync();
            await CheckSidebarsAsync(name);

            await titles.First.ClickAsync();
            await Expect(Page.Locator(close)).ToBeVisibleAsync();
            await CheckAsync($"{name} detail");

            await OpenFromMenuAsync("bi-gear");
            await CheckAsync($"{name} detail, bi-gear");
            await CloseTheSidebarAsync();

            await Page.Locator(close).ClickAsync();
            await Expect(Page.Locator(close)).ToHaveCountAsync(0);

            await Page.Locator("button.btn-plain.input-group").ClickAsync();
            await Expect(Page.Locator("input[aria-required='true']")).ToBeVisibleAsync();
            await CheckAsync($"new in {name}");
            await Page.Locator("button:has(i.bi-x-square)").First.ClickAsync();
        }

        Assert.That(_faults, Is.Empty, string.Join(Environment.NewLine, _faults));
    }

    [TestCase(767, true)]
    [TestCase(768, false)]
    [TestCase(1279, false)]
    [TestCase(1280, true)]
    public async Task StartPage_HomeChosen_IsShownInSettingsWhetherTheTopBarHasItOrNot(int width, bool inTopBar)
    {
        await StartAsync(width);
        await OpenFromMenuAsync("bi-gear");

        ILocator startPage = Page.Locator("select[aria-label='Start page']");

        await Expect(Page.Locator("[data-main-step-2]")).ToHaveCountAsync(inTopBar ? 1 : 0);
        Assert.That(await startPage.EvaluateAsync<string?>("select => select.selectedOptions[0]?.textContent ?? null"), Is.EqualTo("Home"));
    }

    [TestCase(360, false)]
    [TestCase(767, false)]
    [TestCase(768, true)]
    [TestCase(1920, true)]
    public async Task Sidebar_StandsBesideThePageFrom768_AndAboveItBelow(int width, bool beside)
    {
        await StartAsync(width);
        await Page.Locator("[data-main-step-5]").ClickAsync();
        await OpenFromMenuAsync("bi-gear");

        Box sidebar = await BoxAsync("#sidebar-container");
        Box page = await BoxAsync("#main-content > .child-column:not(#sidebar-container)");

        Assert.Multiple(() =>
        {
            Assert.That(sidebar.Right <= page.Left + 1, Is.EqualTo(beside), $"The sidebar ends at {sidebar.Right}, the page starts at {page.Left}");
            Assert.That(sidebar.Bottom <= page.Top + 1, Is.EqualTo(!beside), $"The sidebar ends at {sidebar.Bottom}, the page starts at {page.Top}");
            Assert.That(sidebar.Right - sidebar.Left, Is.EqualTo(beside ? 350 : width).Within(1));
        });
    }

    [TestCase(767, true)]
    [TestCase(768, false)]
    public async Task Scrolling_IsTheWholePageBelow768_AndEachColumnFromThere(int width, bool wholePage)
    {
        await StartAsync(width, height: 400);
        await Page.Locator("[data-main-step-5]").ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]")).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-habits-step-6]").First).ToBeVisibleAsync();

        const string scroll = "element => { element.scrollTop = 100; return element.scrollTop; }";

        int main = await Page.Locator("#main-content").EvaluateAsync<int>(scroll);
        int column = await Page.Locator("#main-content > .child-column").EvaluateAsync<int>(scroll);

        Assert.That((main > 0, column > 0), Is.EqualTo((wholePage, !wholePage)));
    }

    [TestCase(767, false)]
    [TestCase(1279, false)]
    [TestCase(1280, true)]
    public async Task OpenHabit_HasAColumnOfItsOwnFrom1280(int width, bool ownColumn)
    {
        await StartAsync(width);
        await Page.Locator("[data-main-step-5]").ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]")).ToHaveCountAsync(0);
        await Page.Locator("[data-habits-step-2]").First.ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();

        Box row = await BoxAsync("[data-habits-step-2]");
        Box detail = await BoxAsync("#habit-component");

        Assert.That(detail.Left >= row.Right, Is.EqualTo(ownColumn), $"The rows end at {row.Right}, the detail starts at {detail.Left}");
    }

    // Below 768 px the list is as wide as the window.
    [TestCase(399, false)]
    [TestCase(400, true)]
    public async Task CalendarStrip_StandsBesideTheTitleFrom400(int width, bool beside)
    {
        await StartAsync(width);
        await Page.Locator("[data-main-step-5]").ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]")).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-habits-step-6]").First).ToBeVisibleAsync();

        Box title = await BoxAsync("[data-habits-step-2]");
        Box strip = await BoxAsync("[data-habits-step-6]");

        Assert.Multiple(() =>
        {
            Assert.That(strip.Left >= title.Right, Is.EqualTo(beside), $"The title ends at {title.Right}, the strip starts at {strip.Left}");
            Assert.That(strip.Top >= title.Bottom, Is.EqualTo(!beside), $"The title ends at {title.Bottom}, the strip starts at {strip.Top}");
        });
    }

    // The rows of the element's children, each with the widths in it.
    private Task<double[][]> RowsAsync(string cells) => Page.Locator(cells).EvaluateAllAsync<double[][]>("""
        cells => {
            const rows = new Map();
            for (const cell of cells) {
                const box = cell.getBoundingClientRect();
                const top = Math.round(box.top);
                rows.set(top, [...(rows.get(top) ?? []), box.width]);
            }
            return [...rows.values()];
        }
        """);

    // Seven days of 50 px and four months of 87.5 px both make 350 px, so nothing may change from there on.
    [TestCase(320)]
    [TestCase(349)]
    [TestCase(350)]
    [TestCase(360)]
    [TestCase(1920)]
    public async Task CalendarAndRepeatPicker_ShrinkOnlyBelow350(int width)
    {
        await StartAsync(width);

        double full = Math.Min(width, 350);

        async Task AssertRowsAsync(string what, string cells, int perRow, int count)
        {
            await Expect(Page.Locator(cells)).ToHaveCountAsync(count);

            double[][] rows = await RowsAsync(cells);

            Assert.Multiple(() =>
            {
                Assert.That(rows, Has.Length.EqualTo((count + perRow - 1) / perRow), $"{what}: the rows");
                Assert.That(rows.Take(count / perRow).Select(row => row.Length), Is.All.EqualTo(perRow), $"{what}: the cells of a row");
                Assert.That(rows.SelectMany(row => row), Is.All.EqualTo(full / perRow).Within(0.2), $"{what}: the width of a cell");
            });
        }

        await OpenFromMenuAsync("bi-gear");
        await Page.Locator("label[for='ShowLargeCalendarInRepeatPeriod']").ClickAsync();
        Box sidebar = await BoxAsync("#sidebar-container");
        await CloseTheSidebarAsync();

        await Page.Locator("[data-main-step-5]").ClickAsync();
        await Expect(Page.Locator("[data-notes-step-2]")).ToHaveCountAsync(0);
        await Page.Locator("[data-habits-step-2]").First.ClickAsync();

        ILocator period = Page.Locator("#habit-component select[aria-label='Repeat period']");

        const string calendar = "#habit-component .oht-calendar-large .oht-cell";
        const string picker = "#habit-component [data-habits-step-16]";

        await period.SelectOptionAsync("Day");
        await AssertRowsAsync("days in the calendar", calendar, perRow: 7, count: 42);
        await AssertRowsAsync("weekday names", "#habit-component .oht-weekday", perRow: 7, count: 7);

        await period.SelectOptionAsync("Month");
        await AssertRowsAsync("months in the calendar", calendar, perRow: 4, count: 12);
        await AssertRowsAsync("days of the month in the picker", $"{picker} [role='toolbar'] button", perRow: 7, count: 31);

        await Page.Locator($"{picker} select").SelectOptionAsync("weekdays");
        await AssertRowsAsync("weekdays in the picker", $"{picker} [role='group']:last-child button", perRow: 7, count: 7);

        await period.SelectOptionAsync("Year");
        await AssertRowsAsync("months in the picker", $"{picker} [role='group'].flex-wrap button", perRow: 4, count: 12);
        await CheckAsync("habit detail");

        Assert.Multiple(() =>
        {
            Assert.That(_faults, Is.Empty, string.Join(Environment.NewLine, _faults));
            Assert.That(sidebar.Right - sidebar.Left, Is.EqualTo(width < 768 ? width : 350).Within(1));
        });
    }

    [TestCase(360, 8)]
    [TestCase(380, 8)]
    [TestCase(381, 16)]
    public async Task TopBar_MovesItsIconsCloserUpTo380(int width, int gap)
    {
        await StartAsync(width);

        Box search = await BoxAsync("[data-main-step-6]");
        Box help = await BoxAsync("[data-main-step-7]");

        Assert.Multiple(() =>
        {
            Assert.That(help.Left - search.Right, Is.EqualTo(gap).Within(0.5));
            Assert.That(help.Right, Is.LessThanOrEqualTo(width));
        });
    }
}
