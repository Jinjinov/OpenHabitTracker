using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Pages;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

[TestFixture]
public class SettingsPageTests
{
    private AppTestContext _app = null!;
    private List<bool> _stateChanges = null!;

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();
        _stateChanges = [];
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private async Task<IRenderedComponent<Settings>> Render(Dimensions? window = null, Action<SettingsModel>? configure = null)
    {
        await _app.Start(configure);

        return _app.Ctx.Render<Settings>(parameters => parameters
            .Add(p => p.StateChanged, new Ref<bool>())
            .Add(p => p.StateChangedChanged, (bool value) => _stateChanges.Add(value))
            .Add(p => p.WindowDimensions, window));
    }

    private async Task<SettingsEntity> Stored() => (await _app.Store.GetSettings())[0];

    private void CanNotify(bool permissionGranted, NotificationPermission permission = NotificationPermission.Allowed)
    {
        _app.Notifications.CanNotify.Returns(true);
        _app.Notifications.RequestPermission().Returns(Task.FromResult(permissionGranted));
        _app.Notifications.GetPermission().Returns(Task.FromResult(permission));
    }

    private static readonly Dictionary<string, Func<SettingsEntity, bool>> _toggles = new()
    {
        ["ShowGroupedByCategory"] = x => x.ShowGroupedByCategory,
        ["ShowLastTimeDone"] = x => x.ShowLastTimeDone,
        ["ShowHelp"] = x => x.ShowHelp,
        ["ShowPriorityDropdown"] = x => x.ShowPriorityDropdown,
        ["ShowItemList"] = x => x.ShowItemList,
        ["ShowSmallCalendar"] = x => x.ShowSmallCalendar,
        ["ShowSmallCalendarInRepeatPeriod"] = x => x.ShowSmallCalendarInRepeatPeriod,
        ["ShowLargeCalendar"] = x => x.ShowLargeCalendar,
        ["ShowLargeCalendarInRepeatPeriod"] = x => x.ShowLargeCalendarInRepeatPeriod,
        ["ShowHabitStatistics"] = x => x.ShowHabitStatistics,
        ["ShowHabitCharts"] = x => x.ShowHabitCharts,
        ["ShowCategory"] = x => x.ShowCategory,
        ["ShowColor"] = x => x.ShowColor,
        ["ShowCreatedUpdated"] = x => x.ShowCreatedUpdated,
        ["InsertTabsInNoteContent"] = x => x.InsertTabsInNoteContent,
        ["DisplayNoteContentAsMarkdown"] = x => x.DisplayNoteContentAsMarkdown,
        ["UncheckAllItemsOnHabitDone"] = x => x.UncheckAllItemsOnHabitDone,
        ["TimerAlarm"] = x => x.TimerAlarm
    };

    private static IEnumerable<string> Toggles() => _toggles.Keys;

    [TestCaseSource(nameof(Toggles))]
    public async Task Toggle_Flipped_IsStoredAndRefreshesTheLists(string id)
    {
        IRenderedComponent<Settings> cut = await Render();

        // the value on screen, which for ShowHelp is the one the context switched off
        bool before = _toggles[id](OpenHabitTracker.Data.ModelToEntity.ToEntity(_app.ClientState.Settings));

        cut.Find($"#{id}").Change(!before);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_toggles[id](await Stored()), Is.EqualTo(!before));
            Assert.That(_stateChanges, Is.EqualTo(new[] { true }));
        });
    }

    [Test]
    public async Task DarkMode_Changed_SwitchesTheModeAndIsStored()
    {
        IRenderedComponent<Settings> cut = await Render();

        cut.Find("#IsDarkMode").Change(false);

        Assert.That((await Stored()).IsDarkMode, Is.False);
        await _app.JsInterop.Received(1).SetMode("light");
    }

    [Test]
    public async Task Theme_Changed_AppliesAndStoresIt_AndTheSameThemeAppliesNothing()
    {
        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Theme']").Change("darkly");
        cut.Find("select[aria-label='Theme']").Change("darkly");

        Assert.That((await Stored()).Theme, Is.EqualTo("darkly"));
        await _app.JsInterop.Received(1).SetTheme("darkly");
    }

    // A theme in the store, or the setting carried over from a device that has one.
    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, true, true)]
    [TestCase(false, false, false)]
    public async Task Theme_CustomIsListedSecondWhileAThemeExistsOrIsPicked(bool hasTheme, bool picked, bool listed)
    {
        _app.Translate("custom");
        _app.Ctx.Services.AddSingleton<ICustomThemeStore>(new FakeThemeStore(DataLocation.Local, hasTheme ? ".a {}" : null));

        await _app.Start(settings => settings.Theme = picked ? CustomTheme.Name : "default");

        IRenderedComponent<Settings> cut = _app.Ctx.Render<Settings>(parameters => parameters.Add(p => p.StateChanged, new Ref<bool>()));

        List<(string? Value, string Text)> options = [.. cut.FindAll("select[aria-label='Theme'] option").Select(x => (x.GetAttribute("value"), x.TextContent))];

        Assert.Multiple(() =>
        {
            Assert.That(options[0], Is.EqualTo(("default", "default")));
            Assert.That(options[1], Is.EqualTo(listed ? (CustomTheme.Name, "translated custom") : ("cerulean", "cerulean")));
            Assert.That(options, Has.Count.EqualTo(listed ? 27 : 26));
        });
    }

    [Test]
    public async Task Theme_CustomPicked_AppliesTheStoredCssAndStoresThePick()
    {
        _app.Ctx.Services.AddSingleton<ICustomThemeStore>(new FakeThemeStore(DataLocation.Local, ".oht-row { color: red; }"));

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Theme']").Change(CustomTheme.Name);

        Assert.That((await Stored()).Theme, Is.EqualTo(CustomTheme.Name));
        await _app.JsInterop.Received(1).SetCustomTheme(".oht-row { color: red; }");
        await _app.JsInterop.DidNotReceive().SetTheme(Arg.Any<string>());
    }

    [Test]
    public async Task Language_Changed_SetsTheCultureAndTheDocumentLanguageAndIsStored()
    {
        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Language']").Change("sr");

        Assert.That((await Stored()).Culture, Is.EqualTo("sr"));
        await _app.JsInterop.Received(1).SetLang("sr-Latn");
        _app.CultureTarget.Received(1).Apply(Arg.Any<System.Globalization.CultureInfo>(), Arg.Is<System.Globalization.CultureInfo>(x => x != null && x.Name == "sr-Latn"));
    }

    [Test]
    public async Task DateAndTimeFormat_ChosenAndBackToAuto_AreStoredAsPatternOrNothing()
    {
        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Date format']").Change("dd.MM.yyyy");
        cut.Find("select[aria-label='Time format']").Change("HH:mm");

        SettingsEntity chosen = await Stored();

        Assert.That((chosen.DateFormat, chosen.TimeFormat), Is.EqualTo(("dd.MM.yyyy", "HH:mm")));

        _app.CultureTarget.Received().Apply(Arg.Is<System.Globalization.CultureInfo>(x => x != null && x.DateTimeFormat.ShortDatePattern == "dd.MM.yyyy" && x.DateTimeFormat.ShortTimePattern == "HH':'mm"), Arg.Any<System.Globalization.CultureInfo>());

        cut.Find("select[aria-label='Date format']").Change("");
        cut.Find("select[aria-label='Time format']").Change("");

        SettingsEntity auto = await Stored();

        Assert.That((auto.DateFormat, auto.TimeFormat), Is.EqualTo(((string?)null, (string?)null)));
    }

    [Test]
    public async Task StartPageAndSidebar_AreStored()
    {
        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Start page']").Change("/habits");
        cut.Find("select[aria-label='Start sidebar']").Change("Search");

        SettingsEntity stored = await Stored();

        Assert.That((stored.StartPage, stored.StartSidebar), Is.EqualTo(("/habits", "Search")));
    }

    // Home is a page of its own only where the layout shows it: on a wide screen and on a phone.
    [TestCase(1400, true)]
    [TestCase(1280, true)]
    [TestCase(1279, false)]
    [TestCase(1000, false)]
    [TestCase(768, false)]
    [TestCase(767, true)]
    [TestCase(400, true)]
    public async Task StartPage_AnotherPageChosen_HomeIsOfferedOnWideAndNarrowScreens(int width, bool offered)
    {
        IRenderedComponent<Settings> cut = await Render(new Dimensions { Width = width, Height = 800 }, settings => settings.StartPage = "/notes");

        Assert.That(cut.FindAll("select[aria-label='Start page'] option[value='']"), Has.Count.EqualTo(offered ? 1 : 0));
    }

    // A select without an option for its value shows nothing at all.
    [Test]
    public async Task StartPage_TheChosenPageIsShownAtEveryWidth(
        [Values(400, 767, 768, 1000, 1279, 1280, 1400)] int width,
        [Values("", "/notes", "/tasks", "/habits")] string startPage)
    {
        IRenderedComponent<Settings> cut = await Render(new Dimensions { Width = width, Height = 800 }, settings => settings.StartPage = startPage);

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("select[aria-label='Start page']").GetAttribute("value"), Is.EqualTo(startPage));
            Assert.That(cut.FindAll($"select[aria-label='Start page'] option[value='{startPage}']"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task EverySelect_HasAnOptionForItsValue_AtEveryWidth([Values(400, 767, 768, 1000, 1279, 1280, 1400)] int width, [Values("", "/notes")] string startPage)
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render(new Dimensions { Width = width, Height = 800 }, settings => settings.StartPage = startPage);

        List<string> blank = cut.FindAll("select")
            .Where(select => !select.QuerySelectorAll("option").Any(option => (option.GetAttribute("value") ?? option.TextContent) == (select.GetAttribute("value") ?? "")))
            .Select(select => $"{select.GetAttribute("aria-label")}: {select.GetAttribute("value")}")
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("select"), Has.Count.GreaterThan(15));
            Assert.That(blank, Is.Empty);
        });
    }

    // A backup from the desktop app brings Sync into the browser version, which has no such page and opens no sidebar.
    [TestCase(false, false, "")]
    [TestCase(true, false, "Sync")]
    [TestCase(false, true, "Sync")]
    public async Task StartSidebar_SyncChosen_IsShownAsNoneWhereTheHostHasNoSync(bool authAvailable, bool accountAvailable, string shown)
    {
        _app.AuthFragment.IsAuthAvailable.Returns(authAvailable);
        _app.AuthFragment.IsAccountAvailable.Returns(accountAvailable);

        IRenderedComponent<Settings> cut = await Render(configure: settings => settings.StartSidebar = "Sync");

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("select[aria-label='Start sidebar']").GetAttribute("value"), Is.EqualTo(shown));
            Assert.That(cut.FindAll($"select[aria-label='Start sidebar'] option[value='{shown}']"), Has.Count.EqualTo(1));
            Assert.That(_app.ClientState.Settings.StartSidebar, Is.EqualTo("Sync"));
        });
    }

    [Test]
    public async Task StartSidebar_ShownAsNone_AnotherChoiceIsStored()
    {
        IRenderedComponent<Settings> cut = await Render(configure: settings => settings.StartSidebar = "Sync");

        cut.Find("select[aria-label='Start sidebar']").Change("Search");

        SettingsEntity stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("select[aria-label='Start sidebar']").GetAttribute("value"), Is.EqualTo("Search"));
            Assert.That(stored.StartSidebar, Is.EqualTo("Search"));
        });
    }

    [TestCase(false, false, null)]
    [TestCase(true, false, "Sync")]
    [TestCase(false, true, "Account")]
    public async Task StartSidebar_TheSyncEntryFollowsTheHost(bool authAvailable, bool accountAvailable, string? label)
    {
        _app.AuthFragment.IsAuthAvailable.Returns(authAvailable);
        _app.AuthFragment.IsAccountAvailable.Returns(accountAvailable);

        IRenderedComponent<Settings> cut = await Render();

        Assert.That(cut.FindAll("select[aria-label='Start sidebar'] option[value='Sync']").Select(x => x.TextContent), Is.EqualTo(label is null ? Array.Empty<string>() : new[] { label }));
    }

    [Test]
    public async Task SelectsAndMargins_AreStored()
    {
        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Small calendar length']").Change("14");
        cut.Find("select[aria-label='Week start']").Change(nameof(DayOfWeek.Sunday));
        cut.Find("select[aria-label='Display category filter as']").Change(nameof(FilterDisplay.RadioButtons));
        cut.Find("select[aria-label='Display priority filter as']").Change(nameof(FilterDisplay.SelectOptions));
        cut.Find("select[aria-label='Horizontal space']").Change("4");
        cut.Find("select[aria-label='Vertical space']").Change("0");

        SettingsEntity stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(stored.MaxSmallCalendarDays, Is.EqualTo(14));
            Assert.That(stored.FirstDayOfWeek, Is.EqualTo(DayOfWeek.Sunday));
            Assert.That(stored.CategoryFilterDisplay, Is.EqualTo(FilterDisplay.RadioButtons));
            Assert.That(stored.PriorityFilterDisplay, Is.EqualTo(FilterDisplay.SelectOptions));
            Assert.That(stored.HorizontalMargin, Is.EqualTo(4));
            Assert.That(stored.VerticalMargin, Is.EqualTo(0));
            Assert.That(_stateChanges, Has.Count.EqualTo(6));
        });
    }

    [TestCase(CompletionTimePrompt.Never)]
    [TestCase(CompletionTimePrompt.PastDays)]
    [TestCase(CompletionTimePrompt.Always)]
    public async Task CompletionTimePrompt_Chosen_IsStoredShownAndRefreshesTheLists(CompletionTimePrompt prompt)
    {
        // Another value before, because the select raises nothing for the value it already holds.
        await _app.Start(settings => settings.CompletionTimePrompt = (CompletionTimePrompt)(((int)prompt + 1) % 3));
        await _app.ClientState.UpdateSettings();

        IRenderedComponent<Settings> cut = _app.Ctx.Render<Settings>(parameters => parameters
            .Add(p => p.StateChanged, new Ref<bool>())
            .Add(p => p.StateChangedChanged, (bool value) => _stateChanges.Add(value)));

        cut.Find("select[aria-label='Ask for the completion time']").Change(prompt.ToString());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await Stored()).CompletionTimePrompt, Is.EqualTo(prompt));
            Assert.That(cut.Find("select[aria-label='Ask for the completion time']").GetAttribute("value"), Is.EqualTo(prompt.ToString()));
            Assert.That(_stateChanges, Is.EqualTo(new[] { true }));
        });
    }

    // The ring duration shows while the alarm is off, because no setting hides another.
    [Test]
    public async Task TimerSettings_NewStore_ShowTheirDefaultsAndChoices()
    {
        IRenderedComponent<Settings> cut = await Render();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#TimerAlarm").HasAttribute("checked"), Is.False);
            Assert.That(cut.Find("select[aria-label='Dim the screen while the timer runs']").GetAttribute("value"), Is.EqualTo(nameof(TimerDim.Off)));
            Assert.That(cut.FindAll("select[aria-label='Dim the screen while the timer runs'] option").Select(x => (x.GetAttribute("value"), x.TextContent)),
                Is.EqualTo(new[] { (nameof(TimerDim.Off), "Off"), (nameof(TimerDim.Black), "Black"), (nameof(TimerDim.BlackWithRemainingTime), "Black with the remaining time") }));
            Assert.That(cut.Find("select[aria-label='Ring for']").GetAttribute("value"), Is.EqualTo("0"));
            Assert.That(cut.FindAll("select[aria-label='Ring for'] option").Select(x => (x.GetAttribute("value"), x.TextContent)),
                Is.EqualTo(new[] { ("0", "Until dismissed"), ("1", "1 s"), ("5", "5 s"), ("10", "10 s"), ("15", "15 s"), ("30", "30 s"), ("60", "60 s"), ("120", "120 s"), ("300", "300 s") }));
        });
    }

    // After Ask for the completion time and before the filter displays, with the help steps that follow them moved on by three.
    [Test]
    public async Task TimerSettings_StandAfterTheCompletionTimeInTheirOwnHelpSteps()
    {
        IRenderedComponent<Settings> cut = await Render();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[data-settings-step-27] select[aria-label='Ask for the completion time']"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[data-settings-step-28] #TimerAlarm"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[data-settings-step-29] select[aria-label='Dim the screen while the timer runs']"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[data-settings-step-30] select[aria-label='Ring for']"), Has.Count.EqualTo(1));
            Assert.That(cut.FindAll("[data-settings-step-31] select[aria-label='Display category filter as']"), Has.Count.EqualTo(1));
        });
    }

    [TestCase(TimerDim.Off)]
    [TestCase(TimerDim.Black)]
    [TestCase(TimerDim.BlackWithRemainingTime)]
    public async Task TimerDim_Chosen_IsStoredShownAndRefreshesTheLists(TimerDim dim)
    {
        // Another value before, because the select raises nothing for the value it already holds.
        await _app.Start(settings => settings.TimerDim = (TimerDim)(((int)dim + 1) % 3));
        await _app.ClientState.UpdateSettings();

        IRenderedComponent<Settings> cut = _app.Ctx.Render<Settings>(parameters => parameters
            .Add(p => p.StateChanged, new Ref<bool>())
            .Add(p => p.StateChangedChanged, (bool value) => _stateChanges.Add(value)));

        cut.Find("select[aria-label='Dim the screen while the timer runs']").Change(dim.ToString());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await Stored()).TimerDim, Is.EqualTo(dim));
            Assert.That(_app.ClientState.Settings.TimerDim, Is.EqualTo(dim));
            Assert.That(cut.Find("select[aria-label='Dim the screen while the timer runs']").GetAttribute("value"), Is.EqualTo(dim.ToString()));
            Assert.That(_stateChanges, Is.EqualTo(new[] { true }));
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(300)]
    public async Task TimerRingSeconds_Chosen_IsStoredShownAndRefreshesTheLists(int seconds)
    {
        await _app.Start(settings => settings.TimerRingSeconds = seconds == 5 ? 10 : 5);
        await _app.ClientState.UpdateSettings();

        IRenderedComponent<Settings> cut = _app.Ctx.Render<Settings>(parameters => parameters
            .Add(p => p.StateChanged, new Ref<bool>())
            .Add(p => p.StateChangedChanged, (bool value) => _stateChanges.Add(value)));

        cut.Find("select[aria-label='Ring for']").Change(seconds.ToString());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await Stored()).TimerRingSeconds, Is.EqualTo(seconds));
            Assert.That(_app.ClientState.Settings.TimerRingSeconds, Is.EqualTo(seconds));
            Assert.That(cut.Find("select[aria-label='Ring for']").GetAttribute("value"), Is.EqualTo(seconds.ToString()));
            Assert.That(_stateChanges, Is.EqualTo(new[] { true }));
        });
    }

    [Test]
    public async Task CompletionTimePrompt_NewStore_ShowsPastDays()
    {
        IRenderedComponent<Settings> cut = await Render();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.Find("select[aria-label='Ask for the completion time']").GetAttribute("value"), Is.EqualTo(nameof(CompletionTimePrompt.PastDays)));
            Assert.That(cut.FindAll("select[aria-label='Ask for the completion time'] option").Select(x => x.GetAttribute("value")),
                Is.EqualTo(new[] { nameof(CompletionTimePrompt.Never), nameof(CompletionTimePrompt.PastDays), nameof(CompletionTimePrompt.Always) }));
            Assert.That((await Stored()).CompletionTimePrompt, Is.EqualTo(CompletionTimePrompt.PastDays));
        });
    }

    [Test]
    public async Task CompletionTimePrompt_StoredNever_ShowsNever()
    {
        await _app.Start(settings => settings.CompletionTimePrompt = CompletionTimePrompt.Never);

        IRenderedComponent<Settings> cut = _app.Ctx.Render<Settings>(parameters => parameters.Add(p => p.StateChanged, new Ref<bool>()));

        Assert.That(cut.Find("select[aria-label='Ask for the completion time']").GetAttribute("value"), Is.EqualTo(nameof(CompletionTimePrompt.Never)));
    }

    // The tour array is positional, so a row without its entry, or a number skipped or used twice, puts every later sentence on the wrong row.
    [Test]
    public async Task Steps_WithEveryRowShown_RunFromOneToTheLastWithOneTourEntryEach()
    {
        CanNotify(permissionGranted: true);
        _app.Notifications.CanOpenSettings.Returns(true);
        _app.Notifications.CanRequestExactTiming.Returns(true);

        IRenderedComponent<Settings> cut = await Render();

        const string prefix = "data-settings-step-";

        List<int> steps = cut.FindAll("*")
            .SelectMany(element => element.Attributes)
            .Where(attribute => attribute.Name.StartsWith(prefix))
            .Select(attribute => int.Parse(attribute.Name[prefix.Length..]))
            .ToList();

        OpenHabitTracker.Blazor.Components.TourStep[] tour = TourOf(cut);

        Assert.Multiple(() =>
        {
            Assert.That(steps, Is.EqualTo(Enumerable.Range(1, 42)));
            Assert.That(tour, Has.Length.EqualTo(42));
            Assert.That(tour[11].Text, Is.EqualTo("Show the small calendar in weeks, months or years for habits that repeat weekly, monthly or yearly."));
            Assert.That(cut.Find("[data-settings-step-12] input").Id, Is.EqualTo("ShowSmallCalendarInRepeatPeriod"));
            Assert.That(tour[13].Text, Is.EqualTo("Show the large calendar in weeks, months or years for habits that repeat weekly, monthly or yearly."));
            Assert.That(cut.Find("[data-settings-step-14] input").Id, Is.EqualTo("ShowLargeCalendarInRepeatPeriod"));
            Assert.That(tour[26].Text, Is.EqualTo("Choose when marking a habit as done asks for the time it was done."));
            Assert.That(cut.Find("[data-settings-step-27] select").GetAttribute("aria-label"), Is.EqualTo("Ask for the completion time"));
            Assert.That(tour[27].Text, Does.StartWith("Ring when the timer of a habit or a task reaches its duration."));
            Assert.That(cut.Find("[data-settings-step-28] input").Id, Is.EqualTo("TimerAlarm"));
            Assert.That(tour[28].Text, Does.StartWith("Cover the screen with black while the timer of a habit or a task runs"));
            Assert.That(cut.Find("[data-settings-step-29] select").GetAttribute("aria-label"), Is.EqualTo("Dim the screen while the timer runs"));
            Assert.That(tour[29].Text, Is.EqualTo("Choose how long the alarm rings, or let it ring until a tap or a key stops it."));
            Assert.That(cut.Find("[data-settings-step-30] select").GetAttribute("aria-label"), Is.EqualTo("Ring for"));
            Assert.That(tour[30].Text, Is.EqualTo("Choose how to display the category filter."));
            Assert.That(cut.Find("[data-settings-step-31] select").GetAttribute("aria-label"), Is.EqualTo("Display category filter as"));
        });
    }

    // A timer without a duration has no end and is never dimmed, and the help says so.
    [Test]
    public async Task TimerHelp_SaysATimerWithoutADurationNeitherRingsNorDims()
    {
        IRenderedComponent<Settings> cut = await Render();

        OpenHabitTracker.Blazor.Components.TourStep[] tour = TourOf(cut);

        Assert.Multiple(() =>
        {
            Assert.That(tour[27].Text, Does.EndWith("A timer without a duration has no end to ring at."));
            Assert.That(tour[28].Text, Does.EndWith("A timer without a duration is never dimmed."));
        });
    }

    // No setting hides another, so each row shows while the calendar it changes is switched off.
    [Test]
    public async Task RepeatPeriodRows_WithBothCalendarsOff_StillShowAndStore()
    {
        await _app.Start(settings =>
        {
            settings.ShowSmallCalendar = false;
            settings.ShowLargeCalendar = false;
        });

        IRenderedComponent<Settings> cut = _app.Ctx.Render<Settings>(parameters => parameters.Add(p => p.StateChanged, new Ref<bool>()));

        cut.Find("#ShowSmallCalendarInRepeatPeriod").Change(true);
        cut.Find("#ShowLargeCalendarInRepeatPeriod").Change(true);

        SettingsEntity stored = await Stored();

        Assert.That((stored.ShowSmallCalendar, stored.ShowSmallCalendarInRepeatPeriod, stored.ShowLargeCalendar, stored.ShowLargeCalendarInRepeatPeriod), Is.EqualTo((false, true, false, true)));
    }

    [Test]
    public async Task Notifications_HostThatCannotNotify_ShowsNoNotificationRows()
    {
        IRenderedComponent<Settings> cut = await Render();

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[data-settings-step-35]"), Is.Empty);
            Assert.That(cut.FindAll("[data-settings-step-39]"), Is.Empty);
        });
    }

    [Test]
    public async Task DailySummary_PermissionGranted_StoresTheTimeAndClearTurnsItOff()
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("input[aria-label='Daily summary at']").Change("07:30");

        Assert.That((await Stored()).NotificationTime, Is.EqualTo(new TimeOnly(7, 30)));

        cut.Find("button[aria-label='Clear daily summary time']").Click();

        Assert.That((await Stored()).NotificationTime, Is.Null);
        await _app.Notifications.Received(1).RequestPermission();
    }

    [Test]
    public async Task DailySummary_PermissionRefused_StaysOff()
    {
        CanNotify(permissionGranted: false, NotificationPermission.Blocked);

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("input[aria-label='Daily summary at']").Change("07:30");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await Stored()).NotificationTime, Is.Null);
            Assert.That(cut.Find("[data-settings-step-41] small").TextContent, Is.EqualTo("Notification permission: Blocked"));
        });
    }

    [Test]
    public async Task Reminder_OnThenTimedThenOff_IsStoredInMinutes()
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("#NotificationLead").Change(true);

        Assert.That((await Stored()).NotificationLeadMinutes, Is.EqualTo(0));

        cut.Find("select[aria-label='Remind hours']").Change("1");
        cut.Find("select[aria-label='Remind minutes']").Change("30");

        Assert.That((await Stored()).NotificationLeadMinutes, Is.EqualTo(90));

        cut.Find("#NotificationLead").Change(false);

        Assert.That((await Stored()).NotificationLeadMinutes, Is.Null);
    }

    // The reminder covers the planned time of a habit as well as of a task.
    [Test]
    public async Task Reminder_NamesTasksAndHabitsInItsLabelAndItsTour()
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("label[for='NotificationLead']").TextContent, Is.EqualTo("Remind before the planned time"));
            Assert.That(TourOf(cut).Select(x => x.Text), Does.Contain("Choose how long before the planned time of a task or a habit its reminder arrives, or turn it off."));
            Assert.That(TourOf(cut).Select(x => x.Text), Does.Contain("Choose the time of day the daily summary arrives, or clear it to turn it off. It lists the day's tasks that have no planned time, the habits meant for that day, and habits over their interval. While reminders are on, a task or a habit with a planned time is left to its own reminder."));
        });
    }

    private static OpenHabitTracker.Blazor.Components.TourStep[] TourOf(IRenderedComponent<Settings> cut) =>
        (OpenHabitTracker.Blazor.Components.TourStep[])typeof(Settings).GetField("tourSteps", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(cut.Instance)!;

    [Test]
    public async Task ClearReminderTime_RemindsAtThePlannedMoment()
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("#NotificationLead").Change(true);
        cut.Find("select[aria-label='Remind hours']").Change("1");
        cut.Find("button[aria-label='Clear reminder time']").Click();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await Stored()).NotificationLeadMinutes, Is.EqualTo(0));
            Assert.That(cut.Find("select[aria-label='Remind hours']").GetAttribute("value"), Is.EqualTo("0"));
            Assert.That(cut.Find("#NotificationLead").HasAttribute("checked"), Is.True);

            // the check box and the hour each asked for the permission, and clearing does not ask again
            await _app.Notifications.Received(2).RequestPermission();
        });
    }

    // The button is shown with the reminder off as well, and an off reminder has no time to clear.
    [Test]
    public async Task ClearReminderTime_WithTheReminderOff_LeavesItOff()
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("button[aria-label='Clear reminder time']").Click();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await Stored()).NotificationLeadMinutes, Is.Null);
            Assert.That(cut.Find("#NotificationLead").HasAttribute("checked"), Is.False);
            await _app.Notifications.DidNotReceive().RequestPermission();
        });
    }

    [Test]
    public async Task DigestOptions_ContentPriorityThresholdAndOverdue_AreStored()
    {
        CanNotify(permissionGranted: true);

        IRenderedComponent<Settings> cut = await Render();

        cut.Find("select[aria-label='Daily summary covers']").Change(nameof(DigestContent.Habits));
        cut.Find("select[aria-label='Notify only from priority']").Change(nameof(Priority.High));
        cut.Find("#NotificationIncludeOverdueTasks").Change(true);

        cut.Find("input[aria-label='Notify about habits over']").Input("150");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.Find("[data-settings-step-37] small").TextContent, Is.EqualTo("Notify about habits over 150%"));
            Assert.That((await Stored()).NotificationHabitThreshold, Is.EqualTo(100));
        });

        cut.Find("input[aria-label='Notify about habits over']").Change("150");

        SettingsEntity stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(stored.NotificationContent, Is.EqualTo(DigestContent.Habits));
            Assert.That(stored.NotificationMinimumPriority, Is.EqualTo(Priority.High));
            Assert.That(stored.NotificationIncludeOverdueTasks, Is.True);
            Assert.That(stored.NotificationHabitThreshold, Is.EqualTo(150));
        });
    }

    [Test]
    public async Task PermissionRow_OpenSettingsAndExactTiming_FollowTheHost()
    {
        CanNotify(permissionGranted: true, NotificationPermission.NotAsked);
        _app.Notifications.CanOpenSettings.Returns(true);
        _app.Notifications.CanRequestExactTiming.Returns(true);
        _app.Notifications.IsExactTimingAllowed().Returns(Task.FromResult(false));

        IRenderedComponent<Settings> cut = await Render();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[data-settings-step-41] small").TextContent, Is.EqualTo("Notification permission: Not asked"));
            Assert.That(cut.Find("[data-settings-step-42] small").TextContent, Is.EqualTo("Exact notification timing: Off"));
        });

        cut.Find("[data-settings-step-41] button").Click();
        cut.Find("[data-settings-step-42] button").Click();

        await _app.Notifications.Received(1).OpenSettings();
        await _app.Notifications.Received(1).OpenExactTimingSettings();
    }

    // Coming back from the OS settings page raises the visible action, which reads the state again.
    [Test]
    public async Task OnBecameVisible_ReadsThePermissionAndTheExactTimingAgain()
    {
        CanNotify(permissionGranted: true, NotificationPermission.Blocked);
        _app.Notifications.CanRequestExactTiming.Returns(true);

        IRenderedComponent<Settings> cut = await Render();

        _app.Notifications.GetPermission().Returns(Task.FromResult(NotificationPermission.Allowed));
        _app.Notifications.IsExactTimingAllowed().Returns(Task.FromResult(true));

        await cut.InvokeAsync(() => cut.Instance.OnBecameVisible());

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[data-settings-step-41] small").TextContent, Is.EqualTo("Notification permission: Allowed"));
            Assert.That(cut.Find("[data-settings-step-42] small").TextContent, Is.EqualTo("Exact notification timing: On"));
        });
        await _app.JsInterop.Received(1).SetVisibleAction("Settings", Arg.Any<object>());
    }
}
