using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.Screenshot;

// Screenshot capture harness - it records, it does not assert, like the Video fixtures.
// Two sets share the plumbing: the store matrix, and the article set for the SEO.md pieces.
// Prerequisite: the app is served at http://localhost (OpenHabitTracker.md, Deployment).

[TestFixture]
public class StoreScreenshotTests : PlaywrightTest
{
    private const string BaseUrl = "http://localhost";

    // CSS viewport x device scale factor = the pixel size the store requires.
    // Playwright renders offscreen, so none of these are bound by the physical display.
    private sealed record Target(string Name, int Width, int Height, float Scale);

    private static readonly Target[] Targets =
    [
        // 1080x2400 - the Galaxy S and Pixel viewport, the most common phone profile at ~25%.
        // 360 CSS px has been the Android baseline since 2015: a decade of growth went into height
        // (S6 360x640, S25 360x780) and left the width alone, so only the height was ever stale.
        // 20:9 is past the 2.0 long-to-short side ratio Play documents, but the live listing has
        // carried 1080x2400 since 2024, so the uploader takes it. Fall back to 360x720 if it ever
        // stops taking it - that is 1080x2160, exactly 2.0, at the cost of one row.
        new("play-phone", 360, 800, 3),
        new("iphone-69", 440, 956, 3),       // 1320x2868 - App Store iPhone 6.9", the size Apple scales down from
        // The two Play tablet folders get their own capture rather than one shared set: 600 and 800
        // sit either side of the 768 breakpoint, so a ten-inch tablet renders a layout a seven-inch
        // one never shows. 800x1280 at scale 2 is the Galaxy Tab viewport.
        new("play-tablet-7", 600, 960, 2),   // 1200x1920 - Play seven-inch
        new("play-tablet-10", 800, 1280, 2), // 1600x2560 - Play ten-inch
        new("ipad-13", 1032, 1376, 2),       // 2064x2752 - App Store iPad 13"
        // 2880x1800 - Mac App Store 16:10, clears the Microsoft 1366x768 minimum.
        // 1920x1200 at scale 1.5 produces the same pixel size but a worse shot:
        // the content column is capped in CSS px, so a wider viewport only adds empty background.
        new("desktop", 1440, 900, 2)
    ];

    // Store media is committed and read from the repo by the upload tools, so the capture writes
    // there rather than into the bin working directory a clean wipes and git never sees.
    // Three levels up from bin/<config>/<tfm> is the project, four is the app repo root.
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine("..", "..", "..", ".."));

    // en-US only this round - both tools take per-locale folders, so 20 locales is this one string.
    private const string Locale = "en-US";

    private static string AndroidImages(string folder) =>
        Path.Combine(RepoRoot, "fastlane", "metadata", "android", Locale, "images", folder);

    private static string AppleScreenshots => Path.Combine(RepoRoot, "fastlane", "screenshots", Locale);

    // OwnsPrefix is false where other captures share the prefix, so a run overwrites its own files and deletes none.
    private sealed record Destination(string Directory, string Prefix, bool OwnsPrefix = true);

    // Play reads one folder per form factor, one capture each.
    // deliver reads one folder per locale and infers the device class from the image resolution,
    // so the three Apple sizes share it and only the filename prefix keeps them apart.
    private static Destination[] DestinationsFor(string target) => target switch
    {
        "play-phone" => [new(AndroidImages("phoneScreenshots"), "")],
        "play-tablet-7" => [new(AndroidImages("sevenInchScreenshots"), "")],
        "play-tablet-10" => [new(AndroidImages("tenInchScreenshots"), "")],
        _ => [new(AppleScreenshots, target + "-")]
    };

    // A rerun must leave exactly the set it captured: supply uploads every file in the folder, so
    // a leftover from an earlier run - or from the 2024 set - would ship alongside the new shots.
    private static void ClearCapturedShots(Destination destination)
    {
        Directory.CreateDirectory(destination.Directory);

        foreach (string file in Directory.EnumerateFiles(destination.Directory, destination.Prefix + "*.png"))
            File.Delete(file);
    }

    private IBrowser _browser = null!;

    [SetUp]
    public async Task BrowserSetUp()
    {
        _browser = await BrowserType.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    [TearDown]
    public async Task BrowserTearDown()
    {
        await _browser.CloseAsync();
    }

    private static async Task GotoBaseUrlAsync(IPage page)
    {
        await page.GotoAsync(BaseUrl);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle); // initial WASM bundle download from IIS
        await Assertions.Expect(page.Locator("nav[aria-label]")).ToBeVisibleAsync();
    }

    private static async Task OpenDataSidebarAsync(IPage page)
    {
        if (!await page.Locator("[data-data-step-1]").IsVisibleAsync())
        {
            await page.Locator("[data-main-step-1]").ClickAsync(); // menu toggle
            await Assertions.Expect(page.Locator("div[role='menu'] button:has(i.bi-database)")).ToBeVisibleAsync();
            await page.Locator("div[role='menu'] button:has(i.bi-database)").ClickAsync(); // Data sidebar
        }

        await Assertions.Expect(page.Locator("[data-data-step-1]")).ToBeVisibleAsync();
    }

    private static async Task ImportSeedAsync(IPage page, string seedFile)
    {
        await OpenDataSidebarAsync(page);
        await page.Locator("[data-data-step-8]").ClickAsync(); // delete all, so a rerun does not stack data
        await page.Locator("input[type='file'].d-none").SetInputFilesAsync(seedFile);
        await page.Locator("[data-import-summary] button.btn-primary").ClickAsync();
        await page.WaitForTimeoutAsync(3000); // IndexedDB writes have no observable completion signal here
        await page.Locator("#closeSidebar").ClickAsync();
        await Assertions.Expect(page.Locator("main#main-content")).ToBeVisibleAsync();
    }

    // One context per target: IndexedDB lives in the context, so the seed is imported once and
    // every scene in that session sees the same data.
    private async Task CaptureSessionAsync(Target target, string seedFile, (string File, Func<IPage, Task> Scene)[] scenes,
        Destination[]? destinations = null)
    {
        await using IBrowserContext context = await _browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = target.Width, Height = target.Height },
            DeviceScaleFactor = target.Scale,
            IgnoreHTTPSErrors = true
        });

        IPage page = await context.NewPageAsync();

        await GotoBaseUrlAsync(page);
        await ImportSeedAsync(page, seedFile);

        destinations ??= DestinationsFor(target.Name);

        foreach (Destination destination in destinations.Where(destination => destination.OwnsPrefix))
            ClearCapturedShots(destination);

        foreach ((string file, Func<IPage, Task> scene) in scenes)
        {
            await scene(page);

            string captured = Path.Combine(destinations[0].Directory, destinations[0].Prefix + file);
            await page.Mouse.MoveAsync(0, 0); // off the last button, which keeps its hover color otherwise

            // Animations disabled finishes the fade of the button the scene has just left.
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = captured, Animations = ScreenshotAnimations.Disabled });

            foreach (Destination duplicate in destinations.Skip(1))
                File.Copy(captured, Path.Combine(duplicate.Directory, duplicate.Prefix + file), overwrite: true);
        }
    }

    // Put the opened detail at the top of the frame. On the narrow viewports the rows above it push
    // the Close button past the fold - measured at 38 to 248 px over, depending on size and whether
    // the item carries a checklist - and a detail starting mid-screen reads as an afterthought.
    // Takes the detail component's own id - #habit-component, #task-component, #note-component - or a
    // block inside it, because scrolling any looser ancestor moves nothing: the container that scrolls
    // is the column.
    private static async Task ScrollDetailToTopAsync(IPage page, string selector)
    {
        await page.Locator(selector).EvaluateAsync("el => el.scrollIntoView({ block: 'start' })");

        // Scroll settle; there is no observable state change to await on.
        await page.WaitForTimeoutAsync(300);
    }

    // Phones and tablets: one screen per shot. The habit list, its charts and its detail, the task pair,
    // the note detail, then the two panels no competitor matches.
    // Details open a named item, never .First - the lists sort the most urgent first, which would
    // open a red overdue habit and make the marquee shot look like a telling-off.
    // They also open items WITHOUT a checklist: three checkboxes cost about 114 px, which on a
    // phone is the difference between showing the fields under the calendar and showing none.
    private static (string File, Func<IPage, Task> Scene)[] Scenes =>
    [
        ("01-habits.png", async page =>
        {
            await page.Locator("[data-main-step-5]").ClickAsync();
            await Assertions.Expect(page.Locator("[data-habits-step-2]").First).ToBeVisibleAsync();
        }),
        ("02-habit-charts.png", async page =>
        {
            // The habit with a year of history behind it - see SeedData.
            await page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasTextString = "Practice Spanish" }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-habits-step-29]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "[data-habits-step-29]"); // the Target chart, the first of the five
        }),
        ("03-habit-detail.png", async page =>
        {
            await page.Locator("[data-habits-step-11]").ClickAsync(); // close the charts

            // Display metric Time rather than the default Repetitions, and no checklist, so the
            // repeat rule, duration, metric and category sit directly under the month calendar.
            await page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasTextString = "Strength training" }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-habits-step-11]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "#habit-component");
        }),
        ("04-tasks.png", async page =>
        {
            await page.Locator("[data-habits-step-11]").ClickAsync(); // close the habit
            await page.Locator("[data-main-step-4]").ClickAsync();
            await Assertions.Expect(page.Locator("[data-tasks-step-2]").First).ToBeVisibleAsync();

            // On a narrow frame the whole page is one scroller, still where the long habit detail left it.
            await page.Locator("#main-content").EvaluateAsync("el => el.scrollTop = 0");
        }),
        ("05-task-detail.png", async page =>
        {
            await page.Locator("[data-tasks-step-2]").Filter(new LocatorFilterOptions { HasTextString = "Reply to the support mail" }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-tasks-step-10]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "#task-component");
        }),
        ("06-note-detail.png", async page =>
        {
            await page.Locator("[data-tasks-step-10]").ClickAsync(); // close the task
            await page.Locator("[data-main-step-3]").ClickAsync();
            await Assertions.Expect(page.Locator("[data-notes-step-2]").First).ToBeVisibleAsync();

            // The shortest note that still shows rendered markdown - a checkbox list. The longer
            // ones overflow every narrow viewport by more than the scroll range can recover.
            await page.Locator("[data-notes-step-2]").Filter(new LocatorFilterOptions { HasTextString = "Release checklist" }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-notes-step-7]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "#note-component");
        }),
        ("07-search.png", async page =>
        {
            await page.Locator("[data-notes-step-7]").ClickAsync(); // close the note
            await page.Locator("[data-main-step-6]").ClickAsync(); // search toggle
            await Assertions.Expect(page.Locator("[data-search-step-1]")).ToBeVisibleAsync();

            // A term with hits in more than one note, so the list behind shows highlighting
            // rather than an empty filter panel.
            await page.Locator("[data-search-step-1]").FillAsync("release");
            await Assertions.Expect(page.Locator("[data-notes-step-2]").First).ToBeVisibleAsync();
        }),
        ("08-settings.png", async page =>
        {
            await page.Locator("[data-search-step-3]").ClickAsync(); // clear the term, or it leaks onward
            await page.Locator("#closeSidebar").ClickAsync();
            await page.Locator("[data-main-step-5]").ClickAsync(); // Habits behind this sidebar, not Notes again
            await page.Locator("[data-main-step-1]").ClickAsync(); // menu
            await page.Locator("div[role='menu'] button:has(i.bi-gear)").ClickAsync();
            await Assertions.Expect(page.Locator("label[for='ShowItemList']")).ToBeVisibleAsync();

            // Toggled from inside the sidebar so the control and its effect on the list behind it
            // land in one frame. The label is the click target - it carries Bootstrap's
            // stretched-link, which covers the checkbox.
            await page.Locator("label[for='ShowGroupedByCategory']").ClickAsync();
            await Assertions.Expect(page.Locator("[data-habits-step-2]").First).ToBeVisibleAsync();
        })
    ];

    // On a wide frame Load templates is unfolded with every category closed, and the sidebar scrolls down
    // to the end of the import list. A phone has no room for both, so there the templates stay folded.
    private static (string File, Func<IPage, Task> Scene) DataScene =>
        ("09-data.png", async page =>
        {
            await page.Locator("label[for='ShowGroupedByCategory']").ClickAsync(); // back off, or it leaks into Home
            await page.Locator("#closeSidebar").ClickAsync(); // close Settings from the previous scene
            await page.Locator("[data-main-step-4]").ClickAsync(); // Tasks behind this one - the third list
            await OpenDataSidebarAsync(page);

            if (page.ViewportSize!.Width >= 768)
            {
                await page.Locator("[data-data-step-3]").ClickAsync();
                await Assertions.Expect(page.Locator("[data-data-step-4]").First).ToBeVisibleAsync();
                await page.Locator("#sidebar-container li").Last.ScrollIntoViewIfNeededAsync();
            }
        });

    // Needs the temporary build that registers the real auth fragment: IAuthFragment.IsAuthAvailable
    // is false in the PWA, so a shipped build has no Sync entry in the menu.
    private static async Task OpenSyncSidebarAsync(IPage page)
    {
        await page.Locator("[data-main-step-1]").ClickAsync(); // menu
        await page.Locator("div[role='menu'] button:has(i.bi-globe)").ClickAsync();
        await Assertions.Expect(page.Locator("[data-sync-step-1]")).ToBeVisibleAsync();
    }

    private static (string File, Func<IPage, Task> Scene) SyncScene =>
        ("10-sync.png", async page =>
        {
            await page.Locator("#closeSidebar").ClickAsync(); // close Data from the previous scene
            await OpenSyncSidebarAsync(page);
        });

    // Desktop: a sidebar, a list and an open detail in one frame. A list alone leaves the right half to the
    // weekly panel, which is nearly empty, and repeats itself beside every detail of its own.
    private static (string File, Func<IPage, Task> Scene)[] DesktopScenes =>
    [
        ("01-habit-charts.png", async page =>
        {
            await page.Locator("[data-main-step-5]").ClickAsync();
            await OpenDetailAsync(page, "[data-habits-step-2]", "Practice Spanish", "#habit-component");
            await ScrollDetailToTopAsync(page, "[data-habits-step-29]"); // the Target chart, the first of the five
        }),
        ("02-settings.png", async page =>
        {
            await page.Locator("[data-habits-step-11]").ClickAsync(); // close the charts
            await OpenSettingsSidebarAsync(page);
            await SetToggleAsync(page, "ShowGroupedByCategory", true);
            await OpenDetailAsync(page, "[data-habits-step-2]", "Strength training", "#habit-component");
        }),
        ("03-search.png", async page =>
        {
            await page.Locator("[data-habits-step-11]").ClickAsync(); // close the habit
            await SetToggleAsync(page, "ShowGroupedByCategory", false);
            await page.Locator("[data-main-step-3]").ClickAsync();
            await page.Locator("[data-main-step-6]").ClickAsync(); // search, in place of Settings
            await page.Locator("[data-search-step-1]").FillAsync("release");
            await Assertions.Expect(page.Locator("[data-notes-step-2]")).ToHaveCountAsync(2);
            await OpenDetailAsync(page, "[data-notes-step-2]", "Release checklist", "#note-component");
        }),
        ("04-data.png", async page =>
        {
            await page.Locator("[data-notes-step-7]").ClickAsync(); // close the note
            await page.Locator("[data-search-step-3]").ClickAsync(); // clear the term, or it filters the tasks
            await page.Locator("[data-main-step-4]").ClickAsync();
            await OpenDataSidebarAsync(page);
            await page.Locator("[data-data-step-3]").ClickAsync();
            await Assertions.Expect(page.Locator("[data-data-step-4]").First).ToBeVisibleAsync();
            await page.Locator("#sidebar-container li").Last.ScrollIntoViewIfNeededAsync();
            await OpenDetailAsync(page, "[data-tasks-step-2]", "Reply to the support mail", "#task-component");
        }),
        ("05-sync.png", async page =>
        {
            await page.Locator("[data-tasks-step-10]").ClickAsync(); // close the task
            await page.Locator("#closeSidebar").ClickAsync();
            await OpenHomeAsync(page);
            await OpenSyncSidebarAsync(page);
        })
    ];

    private static async Task OpenDetailAsync(IPage page, string titles, string title, string detail)
    {
        await page.Locator(titles).Filter(new LocatorFilterOptions { HasTextString = title }).ClickAsync();
        await Assertions.Expect(page.Locator(detail)).ToBeVisibleAsync();
        await ScrollDetailToTopAsync(page, detail);
    }

    private static async Task OpenHomeAsync(IPage page)
    {
        await page.Locator("[data-main-step-2]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-habits-step-2]").First).ToBeVisibleAsync(); // the last of the three columns
    }

    // For the website only: the store set shows Home beside Sync.
    private static (string File, Func<IPage, Task> Scene) HomeScene =>
        ("10-home.png", async page =>
        {
            await page.Locator("#closeSidebar").ClickAsync();
            await OpenHomeAsync(page);
        });

    // Play takes 8 per folder, Apple 10 per device size, so iPhone and iPad add Data and Sync.
    private static (string File, Func<IPage, Task> Scene)[] ScenesFor(string target) => target switch
    {
        "play-phone" or "play-tablet-7" or "play-tablet-10" => Scenes,
        "desktop" => DesktopScenes,
        _ => [.. Scenes, DataScene, SyncScene]
    };

    // The article set, for the two SEO.md pieces on customization and on search.
    // It proves claims to somebody already reading rather than winning a glance, which is why it
    // captures things the store list drops: the same screen under opposite settings, side by side.
    // Desktop only, and it writes to the site's own images folder rather than a store folder,
    // because the articles and the later UI comparison page are its consumers.
    private static string WebImages => Path.Combine(RepoRoot, "OpenHabitTracker.Web", "images");

    // The prefix is load-bearing: ClearCapturedShots deletes Prefix + "*.png" in the destination,
    // and this destination also holds the site screenshots.
    private static Destination[] ArticleDestination => [new(WebImages, "article-")];

    // The site shows one screen per image, on desktop too, under the scene's name without its number.
    private static (string File, Func<IPage, Task> Scene)[] WebScenes(params (string File, Func<IPage, Task> Scene)[] last) =>
    [
        WebNotesScene, .. Scenes.Concat(last).Select(scene => (scene.File[(scene.File.IndexOf('-') + 1)..], scene.Scene))
    ];

    private static readonly (string File, Func<IPage, Task> Scene) WebNotesScene =
        ("notes.png", async page =>
        {
            await page.Locator("[data-main-step-3]").ClickAsync();
            await Assertions.Expect(page.Locator("[data-notes-step-2]").First).ToBeVisibleAsync();
        });

    // Home behind the sidebar, so one frame shows notes, tasks and habits next to the login.
    private static readonly (string File, Func<IPage, Task> Scene) WebSyncScene =
        ("11-sync.png", async page =>
        {
            await OpenHomeAsync(page);
            await OpenSyncSidebarAsync(page);
        });

    private static async Task OpenSettingsSidebarAsync(IPage page)
    {
        if (!await page.Locator("[data-settings-step-1]").IsVisibleAsync())
        {
            await page.Locator("[data-main-step-1]").ClickAsync(); // menu
            await page.Locator("div[role='menu'] button:has(i.bi-gear)").ClickAsync();
        }

        await Assertions.Expect(page.Locator("[data-settings-step-1]")).ToBeVisibleAsync();
    }

    // Clicks the label rather than the checkbox: it carries Bootstrap's stretched-link, which covers
    // the input. Reads the current state first, so a scene can ask for an absolute setting rather
    // than having to know what the seed or the previous scene left behind.
    private static async Task SetToggleAsync(IPage page, string id, bool on)
    {
        if (await page.Locator($"#{id}").IsCheckedAsync() != on)
            await page.Locator($"label[for='{id}']").ClickAsync();
    }

    // The six settings that each add or remove a whole block from the habit detail.
    // Off, the detail is title, checklist, repeat rule, duration, metric and timer; on, it also
    // carries the priority selector, the month calendar, the statistics, the category, the color
    // and the timestamps. That gap is the lead image of the customization article.
    private static readonly string[] DetailBlocks =
    [
        "ShowPriorityDropdown", "ShowLargeCalendar", "ShowHabitStatistics",
        "ShowCategory", "ShowColor", "ShowCreatedUpdated"
    ];

    private static async Task SetDetailBlocksAsync(IPage page, bool on)
    {
        foreach (string id in DetailBlocks)
            await SetToggleAsync(page, id, on);
    }

    // SetTheme only rewrites the href on #theme-link, and the page renders unstyled until that
    // stylesheet lands - around a second. Two waits are needed and neither is sufficient alone.
    //
    // First, the sheet has to be the one asked for and to carry rules. Selecting the theme already
    // in use is a no-op in SaveTheme, so nothing swaps and this is true immediately.
    //
    // Then the custom properties have to be recalculated, which lags the parse by a frame or more.
    // Half-themed frames are the failure this catches, and they are subtle rather than obviously
    // broken: app.css sets .nav-link.active to var(--bs-body-bg) with !important, so a nav button
    // photographed in that gap comes out white on an otherwise correctly themed page.
    // Settling on a rendered value is the honest check - the paint, not the download.
    private static async Task SetThemeAsync(IPage page, string theme)
    {
        await page.Locator("select[aria-label='Theme']").SelectOptionAsync(theme);

        await page.WaitForFunctionAsync(
            @"theme => {
                const link = document.getElementById('theme-link');
                if (!link || !link.getAttribute('href').includes('/' + theme + '/')) return false;
                const sheet = [...document.styleSheets].find(s => s.href === link.href);
                return !!sheet && sheet.cssRules.length > 0;
            }", theme);

        await page.WaitForFunctionAsync(
            @"() => new Promise(resolve => {
                const read = () => getComputedStyle(document.body).backgroundColor + '|' +
                    getComputedStyle(document.documentElement).getPropertyValue('--bs-body-bg');
                const first = read();
                requestAnimationFrame(() => requestAnimationFrame(() => resolve(read() === first)));
            })");

        // Cushion for the repaint after the values settle; there is no event for 'finished painting'.
        await page.WaitForTimeoutAsync(750);
    }

    // The six section headers are the only buttons in the sidebar carrying aria-expanded, and each
    // label is unique, so the pair identifies one section without depending on their order.
    private static async Task FoldSectionAsync(IPage page, string label)
    {
        ILocator header = page.Locator("#sidebar-container button[aria-expanded]")
            .Filter(new LocatorFilterOptions { HasTextString = label });

        if (await header.GetAttributeAsync("aria-expanded") == "true")
            await header.ClickAsync();
    }

    private static async Task SetFilterDisplayAsync(IPage page, string value)
    {
        await page.Locator("select[aria-label='Display category filter as']").SelectOptionAsync(value);
        await page.Locator("select[aria-label='Display priority filter as']").SelectOptionAsync(value);
    }

    private static (string File, Func<IPage, Task> Scene)[] ArticleScenes =>
    [
        ("habit-detail-minimal.png", async page =>
        {
            await OpenSettingsSidebarAsync(page);
            await SetToggleAsync(page, "ShowHabitCharts", false); // the pair is about the six blocks
            await SetDetailBlocksAsync(page, on: false);

            // The small calendar runs the opposite way to the six, so the pair differs in the list
            // behind the detail as well as in the detail itself.
            await SetToggleAsync(page, "ShowSmallCalendar", true);
            await page.Locator("#closeSidebar").ClickAsync();

            await page.Locator("[data-main-step-5]").ClickAsync(); // habits
            await page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasTextString = "Strength training" }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-habits-step-11]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "#habit-component");
        }),
        ("habit-detail-full.png", async page =>
        {
            await OpenSettingsSidebarAsync(page);
            await SetDetailBlocksAsync(page, on: true);
            await SetToggleAsync(page, "ShowSmallCalendar", false);
            await page.Locator("#closeSidebar").ClickAsync();

            // The month calendar is the block that proves the pair, so wait for it rather than for
            // the detail, which was already on screen before the toggles ran.
            await Assertions.Expect(page.Locator("[data-habits-step-13]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "#habit-component");
        }),
        ("theme-default.png", async page =>
        {
            await page.Locator("[data-habits-step-11]").ClickAsync(); // close the habit, the list is the subject
            await OpenSettingsSidebarAsync(page);

            // Put the day strips back, or the previous scene's setting leaks into this shot and
            // every one after it. Only the habit detail pair is meant to differ on this.
            await SetToggleAsync(page, "ShowSmallCalendar", true);

            await SetThemeAsync(page, "default");
            await Assertions.Expect(page.Locator("[data-habits-step-2]").First).ToBeVisibleAsync();
        }),
        // Same frame, same data, one dropdown changed - and the control that changed it is in shot,
        // which is what makes the pair read as customization rather than as two different apps.
        // United against the default: orange is the furthest the set travels from the shipped blue
        // while still being a theme somebody would pick on purpose.
        ("theme-united.png", async page => await SetThemeAsync(page, "united")),
        ("filter-checkboxes.png", async page =>
        {
            await SetThemeAsync(page, "default");

            await SetFilterDisplayAsync(page, "CheckBoxes");
            await page.Locator("#closeSidebar").ClickAsync();

            await page.Locator("[data-main-step-6]").ClickAsync(); // search, filter, sort
            await Assertions.Expect(page.Locator("[data-search-step-1]")).ToBeVisibleAsync();
        }),
        ("filter-dropdowns.png", async page =>
        {
            await page.Locator("#closeSidebar").ClickAsync();
            await OpenSettingsSidebarAsync(page);
            await SetFilterDisplayAsync(page, "SelectOptions");
            await page.Locator("#closeSidebar").ClickAsync();

            await page.Locator("[data-main-step-6]").ClickAsync();
            await Assertions.Expect(page.Locator("[data-search-step-1]")).ToBeVisibleAsync();

            // Fold two sections so this differs from the check box shot in more than the widgets,
            // and so the folding is itself visible. This is the last scene, so nothing inherits it.
            await FoldSectionAsync(page, "Search");
            await FoldSectionAsync(page, "Filter by date");
            await Assertions.Expect(page.Locator("[data-search-step-1]")).Not.ToBeVisibleAsync();
        })
    ];

    // The habit charts, for the statistics page. Its own prefix, so a rerun leaves the article set alone.
    private static Destination[] StatisticsDestination => [new(WebImages, "statistics-")];

    // Practice Spanish carries a year of history in the seed, which is what fills the calendar and the
    // weekday table. The five panels are taller than the viewport, so they are shot in two halves.
    private static (string File, Func<IPage, Task> Scene)[] StatisticsScenes =>
    [
        ("charts.png", async page =>
        {
            await page.Locator("[data-main-step-5]").ClickAsync(); // habits
            await page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasTextString = "Practice Spanish" }).ClickAsync();
            await Assertions.Expect(page.Locator("[data-habits-step-29]")).ToBeVisibleAsync();
            await ScrollDetailToTopAsync(page, "[data-habits-step-29]"); // Target, History, Calendar
        }),
        ("calendar.png", async page => await ScrollDetailToTopAsync(page, "[data-habits-step-31]")) // Calendar, Best streaks, Frequency
    ];

    //[Test]
    public async Task Capture_Statistics()
    {
        string seedFile = SeedData.Write(Path.GetFullPath("seed-statistics.json"));
        Target desktop = Targets.Single(target => target.Name == "desktop");

        await CaptureSessionAsync(desktop, seedFile, StatisticsScenes, StatisticsDestination);

        TestContext.Out.WriteLine(WebImages);
    }

    //[Test]
    public async Task Capture_Articles()
    {
        string seedFile = SeedData.Write(Path.GetFullPath("seed-article.json"));
        Target desktop = Targets.Single(target => target.Name == "desktop");

        await CaptureSessionAsync(desktop, seedFile, ArticleScenes, ArticleDestination);

        TestContext.Out.WriteLine(WebImages);
    }

    //[Test]
    public async Task Capture_Web()
    {
        Target desktop = Targets.Single(target => target.Name == "desktop");
        Target phone = Targets.Single(target => target.Name == "iphone-69");

        await CaptureSessionAsync(desktop, SeedData.Write(Path.GetFullPath("seed-web-desktop.json")), WebScenes(DataScene, HomeScene, WebSyncScene),
            [new(WebImages, "desktop-", OwnsPrefix: false)]);
        await CaptureSessionAsync(phone, SeedData.Write(Path.GetFullPath("seed-web-phone.json"), foldForPhone: true), WebScenes(DataScene, SyncScene),
            [new(WebImages, "phone-", OwnsPrefix: false)]);

        TestContext.Out.WriteLine(WebImages);
    }

    //[Test]
    public async Task Capture_Desktop()
    {
        string seedFile = SeedData.Write(Path.GetFullPath("seed.json"));
        Target desktop = Targets.Single(target => target.Name == "desktop");

        await CaptureSessionAsync(desktop, seedFile, ScenesFor(desktop.Name));

        TestContext.Out.WriteLine(AppleScreenshots);
    }

    //[Test]
    public async Task Capture_All()
    {
        // The narrow targets get the filter sections folded - see SeedData.
        string wideSeed = SeedData.Write(Path.GetFullPath("seed-wide.json"));
        string narrowSeed = SeedData.Write(Path.GetFullPath("seed-narrow.json"), foldForPhone: true);

        foreach (Target target in Targets)
        {
            bool wide = target.Name is "desktop" or "ipad-13" or "play-tablet-10";

            await CaptureSessionAsync(target, wide ? wideSeed : narrowSeed, ScenesFor(target.Name));
        }

        TestContext.Out.WriteLine(AndroidImages(""));
        TestContext.Out.WriteLine(AppleScreenshots);
    }
}
