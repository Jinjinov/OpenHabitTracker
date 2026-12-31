using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Backup;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Layout;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Localization;

namespace OpenHabitTracker.UnitTests.Components;

[TestFixture]
public class MainLayoutTests
{
    private AppTestContext _app = null!;
    private bool _pageBroken;
    private Action<string>? _onNotificationActivated;

    // A page that throws while it renders, until it is told not to.
    private sealed class Page : ComponentBase
    {
        [Parameter]
        public bool Broken { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Broken)
                throw new InvalidOperationException("broken page");

            builder.AddMarkupContent(0, "<p id=\"page\">Page</p>");
        }
    }

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();
        _pageBroken = false;

        AddWhatMainNeeds(_app);
        _app.Notifications.When(x => x.SetActivatedAction(Arg.Any<Action<string>>())).Do(callInfo => _onNotificationActivated = callInfo.Arg<Action<string>>());
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private static void AddWhatMainNeeds(AppTestContext app)
    {
        app.Ctx.Services.AddSingleton(Substitute.For<INavBarFragment>());
        app.JsInterop.GetWindowDimensions().Returns(new Dimensions { Width = 1400, Height = 900 });
    }

    private IRenderedComponent<Main> RenderMain()
    {
        IRenderedComponent<Main> cut = _app.Ctx.Render<Main>(parameters => parameters.Add(p => p.ChildContent, (RenderFragment)(builder =>
        {
            builder.OpenComponent<Page>(0);
            builder.AddAttribute(1, nameof(Page.Broken), _pageBroken);
            builder.CloseComponent();
        })));

        return cut;
    }

    private BunitNavigationManager Navigation => (BunitNavigationManager)_app.Get<NavigationManager>();

    private static IElement? Sidebar(IRenderedComponent<Main> cut) => cut.FindAll("#sidebar-container").SingleOrDefault();

    private static Task Click(IRenderedComponent<Main> cut, string ariaLabel) =>
        cut.Find($"button[aria-label='{ariaLabel}']").ClickAsync(new MouseEventArgs());

    [Test]
    public void Start_StoreCannotBeOpened_SaysSoAndShowsTheDetails()
    {
        // the store is never migrated, so reading the users fails
        IRenderedComponent<Main> cut = RenderMain();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("p[role='alert']").TextContent, Is.EqualTo("The local database could not be opened."));
            Assert.That(cut.Find("details pre").TextContent, Does.Contain("no such table"));
            Assert.That(cut.FindAll("#main-content"), Is.Empty);
        });
    }

    // A migration that failed leaves a store that can still be read in part, so the page must not wait for a read to fail.
    [Test]
    public async Task Start_MigrationFailed_ShowsTheErrorAndLeavesTheStoreAlone()
    {
        List<string> calls = new();
        _app.InterceptStore((method, _, _) =>
        {
            calls.Add(method.Name);

            return null;
        });
        _app.Notifications.CanNotify.Returns(true);
        await _app.Store.Initialize();
        calls.Clear();

        IDataAccess failing = Substitute.For<IDataAccess>();
        failing.Initialize().Returns(Task.FromException(new InvalidOperationException("broken migration")));
        _app.Get<DatabaseStartup>().Initialize(failing);

        IRenderedComponent<Main> cut = RenderMain();

        await ((NotificationScheduler)_app.Get<INotificationScheduler>()).WhenIdle();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("p[role='alert']").TextContent, Is.EqualTo("The local database could not be opened."));
            Assert.That(cut.Find("details pre").TextContent, Does.Contain("broken migration"));
            Assert.That(cut.FindAll("#main-content"), Is.Empty);
            Assert.That(calls.Where(x => !x.StartsWith("get_")), Is.Empty);
        });
    }

    [Test]
    public void Start_StoreCannotBeOpened_TextsComeFromTheLanguageFile()
    {
        _app.Translate("The local database could not be opened.", "Details");

        IRenderedComponent<Main> cut = RenderMain();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("p[role='alert']").TextContent, Is.EqualTo("translated The local database could not be opened."));
            Assert.That(cut.Find("details summary").TextContent, Is.EqualTo("translated Details"));
        });
    }

    [Test]
    public async Task Start_FirstRun_AddsTheWelcomeNote()
    {
        await _app.Store.Initialize();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await _app.Store.GetNotes(), Has.Count.EqualTo(1));
            Assert.That(await _app.Store.GetSettings(), Has.Count.EqualTo(1));
        });
    }

    // The first start writes the user, the category, the note and the settings one after the other.
    [Test]
    public async Task Start_FirstRunKilledBeforeAnyWrite_TheNextStartHasOneWelcomeNote()
    {
        int killed = 0;

        for (int writes = 0; ; writes++)
        {
            using AppTestContext first = new();
            AddWhatMainNeeds(first);

            int left = int.MaxValue;
            first.InterceptStore((method, _, _) =>
            {
                if ((method.Name.StartsWith("Add") || method.Name.StartsWith("Update")) && --left < 0)
                    throw new OperationCanceledException("killed");

                return null;
            });
            await first.Store.Initialize();
            left = writes;

            first.Ctx.Render<Main>();

            if (left >= 0)
                break;

            killed++;

            using AppTestContext next = new(first);
            AddWhatMainNeeds(next);

            next.Ctx.Render<Main>().WaitForElement("#main-content");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That((await next.Store.GetNotes()).Select(x => x.Title), Is.EqualTo(new[] { "Welcome!" }), $"killed after {writes} writes");
                Assert.That((await next.Store.GetCategories()).Select(x => x.Title), Is.EqualTo(new[] { "Welcome" }), $"killed after {writes} writes");
                Assert.That((await next.Store.GetNotes())[0].CategoryId, Is.EqualTo((await next.Store.GetCategories())[0].Id), $"killed after {writes} writes");
                Assert.That(await next.Store.GetSettings(), Has.Count.EqualTo(1), $"killed after {writes} writes");
                Assert.That(await next.Store.GetUsers(), Has.Count.EqualTo(1), $"killed after {writes} writes");
            });
        }

        Assert.That(killed, Is.GreaterThanOrEqualTo(4));
    }

    [Test]
    public async Task Start_WelcomeNoteDeleted_StaysAway()
    {
        await _app.Store.Initialize();
        RenderMain().WaitForElement("#main-content");
        await _app.Store.RemoveNotes();
        await _app.Store.RemoveCategories();

        using AppTestContext next = new(_app);
        AddWhatMainNeeds(next);
        next.Ctx.Render<Main>().WaitForElement("#main-content");

        Assert.That(await next.Store.GetNotes(), Is.Empty);
    }

    [Test]
    public async Task Start_LaterRun_AddsNoNote()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.That(await _app.Store.GetNotes(), Is.Empty);
    }

    [Test]
    public async Task Start_ShowsThePageInsideTheMainContent()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();

        Assert.That(cut.WaitForElement("#main-content #page").TextContent, Is.EqualTo("Page"));
    }

    [TestCase(1400, true)]
    [TestCase(1280, true)]
    [TestCase(1279, false)]
    [TestCase(1000, false)]
    [TestCase(768, false)]
    [TestCase(767, true)]
    [TestCase(400, true)]
    public async Task Home_ShownOnlyOnWideAndPhoneScreens(int width, bool shown)
    {
        _app.JsInterop.GetWindowDimensions().Returns(new Dimensions { Width = width, Height = 900 });
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.That(cut.FindAll("[data-main-step-2]"), Has.Count.EqualTo(shown ? 1 : 0));
    }

    [Test]
    public async Task Look_FirstRender_SetsTheModeThemeAndLanguage()
    {
        await _app.Start(settings => { settings.IsDarkMode = false; settings.Theme = "darkly"; settings.Culture = "de"; });

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Assert.MultipleAsync(async () =>
        {
            await _app.JsInterop.Received(1).SetMode("light");
            await _app.JsInterop.Received(1).SetTheme("darkly");
            await _app.JsInterop.Received(1).SetLang("de");
        });
    }

    [Test]
    public async Task Look_DarkModeAndDefaultTheme_AreLeftAsTheyAre()
    {
        await _app.Start(settings => { settings.IsDarkMode = true; settings.Theme = "default"; });

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Assert.MultipleAsync(async () =>
        {
            await _app.JsInterop.DidNotReceive().SetMode(Arg.Any<string>());
            await _app.JsInterop.DidNotReceive().SetTheme(Arg.Any<string>());
        });
    }

    [Test]
    public async Task Look_BrowserDateParts_BecomeTheAutomaticFormats()
    {
        BrowserDateTimeParts parts = new()
        {
            Date = [new() { Type = "day", Value = "14" }, new() { Type = "literal", Value = "." }, new() { Type = "month", Value = "03" }, new() { Type = "literal", Value = "." }, new() { Type = "year", Value = "2026" }],
            Time = [new() { Type = "hour", Value = "09" }, new() { Type = "literal", Value = ":" }, new() { Type = "minute", Value = "05" }],
            HourCycle = "h23"
        };
        _app.JsInterop.GetDateTimeParts().Returns(parts);
        ClientState clientState = await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.Multiple(() =>
        {
            Assert.That(clientState.AutomaticDateFormat, Is.EqualTo("dd'.'MM'.'yyyy"));
            Assert.That(clientState.AutomaticTimeFormat, Is.EqualTo(BrowserPatterns.ToTimePattern(parts.Time, parts.HourCycle)).And.Not.Null);
        });
    }

    // A rebuild before the WebView's patterns would format every time with the language's pattern, and the next with the WebView's.
    [Test]
    public async Task Start_RebuildsOnceAndOnlyWithTheWebViewPatternsApplied()
    {
        BrowserDateTimeParts parts = new()
        {
            Date = [new() { Type = "day", Value = "14" }, new() { Type = "literal", Value = "." }, new() { Type = "month", Value = "03" }, new() { Type = "literal", Value = "." }, new() { Type = "year", Value = "2026" }],
            Time = [new() { Type = "hour", Value = "09" }, new() { Type = "literal", Value = ":" }, new() { Type = "minute", Value = "05" }],
            HourCycle = "h23"
        };
        _app.JsInterop.GetDateTimeParts().Returns(parts);
        _app.Notifications.CanNotify.Returns(true);

        // Replace runs on the thread pool, where no render follows it, so the test waits for the call itself.
        List<string?> timePatternsAtReplace = [];
        TaskCompletionSource replaced = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _app.Notifications.When(notifications => notifications.Replace(Arg.Any<IReadOnlyList<OpenHabitTracker.Services.NotificationRequest>>())).Do(_ =>
        {
            System.Globalization.CultureInfo? applied = _app.CultureTarget.ReceivedCalls()
                .Where(call => call.GetMethodInfo().Name == nameof(OpenHabitTracker.Localization.ICultureTarget.Apply))
                .Select(call => (System.Globalization.CultureInfo)call.GetArguments()[0]!)
                .LastOrDefault();
            timePatternsAtReplace.Add(applied?.DateTimeFormat.ShortTimePattern);
            replaced.TrySetResult();
        });

        await _app.Start(settings => settings.NotificationLeadMinutes = 15);

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");
        await replaced.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(timePatternsAtReplace, Is.EqualTo(new[] { "HH':'mm" }));
    }

    [Test]
    public async Task Look_DataReplacedLater_SetsTheLookAgain()
    {
        ClientState clientState = await _app.Start(settings => settings.Theme = "darkly");

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await cut.InvokeAsync(clientState.DeleteAllData);

        await _app.JsInterop.Received(1).SetTheme("default");
    }

    // --- The custom theme ---

    private FakeThemeStore UseThemeStore(string? css)
    {
        FakeThemeStore store = new(OpenHabitTracker.Data.DataLocation.Local, css);
        _app.Ctx.Services.AddSingleton<OpenHabitTracker.Data.ICustomThemeStore>(store);
        return store;
    }

    [Test]
    public async Task Look_FirstRender_CustomWithATheme_SendsItsExactCss()
    {
        UseThemeStore(".mine {}");
        await _app.Start(settings => settings.Theme = CustomTheme.Name);

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await cut.WaitForAssertionAsync(async () => await _app.JsInterop.Received(1).SetCustomTheme(".mine {}"));
        await _app.JsInterop.DidNotReceive().SetTheme(Arg.Any<string>());
    }

    [Test]
    public async Task Look_FirstRender_CustomWithoutATheme_SetsTheDefaultTheme_AndKeepsTheSetting()
    {
        UseThemeStore(null);
        await _app.Start(settings => settings.Theme = CustomTheme.Name);
        await _app.ClientState.UpdateSettings();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await cut.WaitForAssertionAsync(async () => await _app.JsInterop.Received(1).SetTheme("default"));

        await Assert.MultipleAsync(async () =>
        {
            await _app.JsInterop.DidNotReceive().SetCustomTheme(Arg.Any<string>());
            Assert.That((await _app.Store.GetSettings()).Single().Theme, Is.EqualTo(CustomTheme.Name));
        });
    }

    [Test]
    public async Task Look_FirstRender_ThemeStillLoading_DoesNotHoldTheLanguageOrTheStartPage()
    {
        FakeThemeStore store = UseThemeStore(".mine {}");
        store.Hold();
        await _app.Start(settings => { settings.Theme = CustomTheme.Name; settings.Culture = "de"; settings.StartPage = "/notes"; });

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");
        cut.WaitForAssertion(() => Assert.That(Navigation.Uri, Does.EndWith("/notes")));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(store.Loads, Is.EqualTo(1));
            await _app.JsInterop.Received(1).SetLang("de");
            await _app.JsInterop.DidNotReceive().SetCustomTheme(Arg.Any<string>());
        });

        store.Release();

        await cut.WaitForAssertionAsync(async () => await _app.JsInterop.Received(1).SetCustomTheme(".mine {}"));
    }

    [Test]
    public async Task Look_DataReplacedWithTheSameCustomTheme_NeitherLoadsNorSendsItAgain()
    {
        FakeThemeStore store = UseThemeStore(".mine {}");
        ClientState clientState = await _app.Start(settings => settings.Theme = CustomTheme.Name);

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");
        await cut.WaitForAssertionAsync(async () => await _app.JsInterop.Received(1).SetCustomTheme(".mine {}"));

        // What a poll that finds a change on the server runs.
        await cut.InvokeAsync(() => clientState.RefreshState());

        await Assert.MultipleAsync(async () =>
        {
            await _app.JsInterop.Received(2).SetLang(Arg.Any<string>());
            Assert.That(store.Loads, Is.EqualTo(1));
            await _app.JsInterop.Received(1).SetCustomTheme(Arg.Any<string>());
        });
    }

    // A backup made where the custom theme was picked carries the setting and not the theme.
    [Test]
    public async Task Look_BackupThatPicksTheCustomTheme_ImportedWhereThereIsNone_SetsTheDefaultTheme_AndKeepsTheSetting()
    {
        UseThemeStore(null);
        ClientState clientState = await _app.Start(settings => settings.Theme = CustomTheme.Name);

        ImportExportService importExport = _app.Get<ImportExportService>();
        string backup = await importExport.GetDataExportFileString(FileFormat.Json);

        clientState.Settings.Theme = "default";
        await clientState.UpdateSettings();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        (ImportResult result, PendingImport? pending) = await importExport.ReadDataFile("backup.json", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(backup)));
        await cut.InvokeAsync(() => importExport.Import(pending!));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(result, Is.EqualTo(ImportResult.Read));
            await _app.JsInterop.Received(1).SetTheme("default");
            await _app.JsInterop.DidNotReceive().SetCustomTheme(Arg.Any<string>());
            Assert.That((await _app.Store.GetSettings()).Single().Theme, Is.EqualTo(CustomTheme.Name));
        });
    }

    [Test]
    public async Task Menu_TogglesAndReportsItsState()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Click(cut, "Toggle menu");

        Assert.Multiple(() =>
        {
            Assert.That(Sidebar(cut)!.GetAttribute("aria-label"), Is.EqualTo("Menu"));
            Assert.That(cut.Find("[data-main-step-1]").ClassList, Does.Contain("active"));
            Assert.That(cut.Find("[data-main-step-1]").GetAttribute("aria-expanded"), Is.EqualTo("true"));
            Assert.That(cut.FindAll("#closeSidebar"), Is.Empty);
        });

        await Click(cut, "Toggle menu");

        Assert.Multiple(() =>
        {
            Assert.That(Sidebar(cut), Is.Null);
            Assert.That(cut.Find("[data-main-step-1]").ClassList, Does.Not.Contain("active"));
            Assert.That(cut.Find("[data-main-step-1]").GetAttribute("aria-expanded"), Is.EqualTo("false"));
        });
    }

    [Test]
    public async Task Menu_ClosedAgain_ReturnsToTheSidebarItReplaced()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Click(cut, "Search, Filter, Sort");
        await Click(cut, "Toggle menu");
        await Click(cut, "Toggle menu");

        Assert.That(Sidebar(cut)!.GetAttribute("aria-label"), Is.EqualTo("Search, Filter, Sort"));
    }

    [Test]
    public async Task Search_OpensWithItsTitleAndClosesByTheButtonTheCloseButtonOrEscape()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Click(cut, "Search, Filter, Sort");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#sidebar-container span.fw-bold").TextContent, Is.EqualTo("Search, Filter, Sort"));
            Assert.That(cut.Find("[data-main-step-6]").ClassList, Does.Contain("active"));
            Assert.That(cut.Find("[data-main-step-6]").GetAttribute("aria-expanded"), Is.EqualTo("true"));
        });

        await Click(cut, "Search, Filter, Sort");

        Assert.Multiple(() =>
        {
            Assert.That(Sidebar(cut), Is.Null);
            Assert.That(cut.Find("[data-main-step-6]").GetAttribute("aria-expanded"), Is.EqualTo("false"));
        });

        await Click(cut, "Search, Filter, Sort");
        await cut.Find("#closeSidebar").ClickAsync(new MouseEventArgs());

        Assert.That(Sidebar(cut), Is.Null);

        await Click(cut, "Search, Filter, Sort");
        await Sidebar(cut)!.KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        Assert.That(Sidebar(cut), Is.Not.Null);

        await Sidebar(cut)!.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        Assert.That(Sidebar(cut), Is.Null);
    }

    [Test]
    public async Task Sidebar_OpenedAndClosed_MovesTheFocusInAndBack()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await Click(cut, "Search, Filter, Sort");

        await _app.JsInterop.Received(1).FocusElementById("sidebar-container");

        await Click(cut, "Search, Filter, Sort");

        await _app.JsInterop.Received(1).FocusElement(Arg.Any<ElementReference>());
    }

    [Test]
    public async Task StartSidebar_OpensThatSidebar()
    {
        await _app.Start(settings => settings.StartSidebar = "Settings");

        IRenderedComponent<Main> cut = RenderMain();

        Assert.That(cut.WaitForElement("#sidebar-container span.fw-bold").TextContent, Is.EqualTo("Settings"));
    }

    [TestCase(false, false, null)]
    [TestCase(true, false, "Sync")]
    [TestCase(false, true, "Account")]
    public async Task StartSidebar_Sync_OpensOnlyWhereThereIsSyncOrAnAccount(bool auth, bool account, string? title)
    {
        _app.AuthFragment.IsAuthAvailable.Returns(auth);
        _app.AuthFragment.IsAccountAvailable.Returns(account);
        _app.Ctx.Services.AddSingleton(Substitute.For<IAccountService>());
        await _app.Start(settings => settings.StartSidebar = "Sync");

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.That(cut.FindAll("#sidebar-container span.fw-bold").SingleOrDefault()?.TextContent, Is.EqualTo(title));
    }

    [Test]
    public async Task SignedOut_OpensTheSyncSidebar()
    {
        _app.AuthFragment.IsAuthAvailable.Returns(true);
        _app.AuthFragment.IsSignedOut.Returns(true);
        await _app.Start(settings => settings.StartSidebar = "Settings");

        IRenderedComponent<Main> cut = RenderMain();

        Assert.That(cut.WaitForElement("#sidebar-container span.fw-bold").TextContent, Is.EqualTo("Sync"));
    }

    [Test]
    public async Task StartPage_IsOpenedOnTheFirstRender()
    {
        await _app.Start(settings => settings.StartPage = "habits");

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.Multiple(() =>
        {
            Assert.That(Navigation.History.Single().Uri, Does.EndWith("habits"));
            Assert.That(cut.Find("[data-main-step-5]").GetAttribute("aria-current"), Is.EqualTo("page"));
            Assert.That(cut.Find("[data-main-step-4]").HasAttribute("aria-current"), Is.False);
        });
    }

    [Test]
    public async Task StartPage_AlreadyOpen_IsNotOpenedAgain()
    {
        Navigation.NavigateTo("habits");
        await _app.Start(settings => settings.StartPage = "habits");

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.That(Navigation.History, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Notification_TappedBeforeTheFirstRender_WinsOverTheStartPage()
    {
        await _app.Start(settings => settings.StartPage = "habits");
        _app.JsInterop.GetWindowDimensions().Returns(_ =>
        {
            _onNotificationActivated!("/tasks/7");
            return new Dimensions { Width = 1400, Height = 900 };
        });

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.That(Navigation.History.Single().Uri, Does.EndWith("/tasks/7"));
    }

    [Test]
    public async Task Notification_Tapped_OpensWhatItIsAbout()
    {
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        _onNotificationActivated!("/habits/3");

        cut.WaitForAssertion(() => Assert.That(Navigation.Uri, Does.EndWith("/habits/3")));
    }

    // A poll that finds a newer change asks the page first. The page cannot answer before it is drawn or after its connection dropped.
    [TestCase("nothing typed", true)]
    [TestCase("typing", false)]
    [TestCase("no page", true)]
    public async Task Sync_NewerChange_IsLoadedUnlessATextIsTyped(string page, bool loaded)
    {
        int asked = 0;
        _app.JsInterop.HasUnsavedText().Returns(_ =>
        {
            Interlocked.Increment(ref asked);
            return page == "no page" ? ValueTask.FromException<bool>(new InvalidOperationException("no page")) : ValueTask.FromResult(page == "typing");
        });
        _app.Ctx.Services.AddScoped(services => new RemoteDataSync(services.GetRequiredService<ClientState>()) { PollInterval = TimeSpan.FromMilliseconds(20) });
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");
        _app.CultureTarget.ClearReceivedCalls();

        // The first poll has loaded nothing yet, so every stamp is newer.
        await cut.InvokeAsync(() => _app.Get<RemoteDataSync>().StartPolling());

        // Every repaint after a load sets the language.
        bool Repainted() => _app.CultureTarget.ReceivedCalls().Any();

        Assert.That(SpinWait.SpinUntil(() => loaded ? Repainted() : Volatile.Read(ref asked) > 3, TimeSpan.FromSeconds(10)), Is.True);
        Assert.That(Repainted(), Is.EqualTo(loaded));
    }

    [Test]
    public async Task AriaCurrent_IgnoresTheQueryAndTheTrailingSlash()
    {
        Navigation.NavigateTo("notes/?q=1");
        await _app.Start();

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[data-main-step-3]").GetAttribute("aria-current"), Is.EqualTo("page"));
            Assert.That(cut.FindAll("[aria-current='page']"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task PageError_ShowsTheErrorAndRetryShowsThePageAgain()
    {
        await _app.Start();
        _pageBroken = true;

        IRenderedComponent<Main> cut = RenderMain();

        Assert.That(cut.WaitForElement("#main-content p[role='alert']").TextContent, Is.EqualTo("Something went wrong."));

        _pageBroken = false;
        await cut.Find("#main-content button.btn-primary").ClickAsync(new MouseEventArgs());

        Assert.That(cut.Find("#page").TextContent, Is.EqualTo("Page"));
    }

    [Test]
    public async Task Help_ShownOnlyWhenTheSettingIsOn()
    {
        await _app.Start(settings => settings.ShowHelp = true);

        IRenderedComponent<Main> cut = RenderMain();
        cut.WaitForElement("#main-content");

        await cut.Find("[data-main-step-7]").ClickAsync(new MouseEventArgs());

        await _app.GTourService.Received(1).StartTour("main");
    }
}
