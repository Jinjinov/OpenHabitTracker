using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.Timer;

// Prerequisite: publish OpenHabitTracker.Blazor.Wasm to IIS at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The alarm, the dimming and the wake lock of a habit's timer in the running app, on Playwright's clock.
// RunForAsync fires every timer that falls due on the way, so each one-second tick of the session runs at its own time.
[TestFixture]
public class TimerAlarmTests : BaseTest
{
    private const string Title = "Read";

    private static readonly DateTime _now = new(2026, 11, 25, 14, 0, 0);

    private ILocator DimOverlay() => Page.Locator("#dim-overlay");

    private ILocator AlarmOverlay() => Page.Locator("#alarm-overlay");

    private ILocator TimerButton(string icon) => Page.Locator($"[data-habits-step-21] button:has(i.{icon})");

    // The settings first, then a habit with a duration of one minute, open in its detail.
    private async Task StartWithAsync(bool alarm = false, string dim = "Off", string ringSeconds = "0", params string[] initScripts)
    {
        foreach (string script in initScripts)
            await Page.AddInitScriptAsync(script);

        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = _now });
        await GotoAsync();

        await OpenSidebarAsync("bi-gear");
        if (alarm)
            await Page.Locator("label[for='TimerAlarm']").ClickAsync();
        await Page.Locator("[data-settings-step-29] select").SelectOptionAsync(dim);
        await Page.Locator("[data-settings-step-30] select").SelectOptionAsync(ringSeconds);
        await CloseSidebarAsync();

        await NavigateToAsync("[data-main-step-5]");
        await AddItemAsync(Title);

        await Page.Locator("[data-habits-step-2]").Filter(new LocatorFilterOptions { HasText = Title }).ClickAsync();
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
        await Page.Locator("[data-habits-step-18] select").Nth(1).SelectOptionAsync("1");
    }

    // The installed clock runs in real time; paused, it moves only with RunForAsync, so every elapsed second is the test's.
    private async Task StartTimerAsync()
    {
        long now = await Page.EvaluateAsync<long>("() => Date.now()");
        await Page.Clock.PauseAtAsync(DateTimeOffset.FromUnixTimeMilliseconds(now + 1000).LocalDateTime);

        await TimerButton("bi-play").ClickAsync();
        await Expect(TimerButton("bi-stop")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Dimming_StartShowsTheOverlay_ATapRemovesIt_AndTenSecondsLaterItIsBack()
    {
        await StartWithAsync(dim: "Black");

        await StartTimerAsync();

        await Expect(DimOverlay()).ToBeVisibleAsync();
        await Expect(DimOverlay()).ToBeFocusedAsync();

        await DimOverlay().ClickAsync();
        await Expect(DimOverlay()).ToHaveCountAsync(0);

        await Page.Clock.RunForAsync(9000);
        await Expect(DimOverlay()).ToHaveCountAsync(0);

        await Page.Clock.RunForAsync(1000);
        await Expect(DimOverlay()).ToBeVisibleAsync();
    }

    [Test]
    public async Task Dimming_WithTheRemainingTime_CountsDown()
    {
        await StartWithAsync(dim: "BlackWithRemainingTime");

        await StartTimerAsync();
        await Expect(DimOverlay()).ToHaveTextAsync("00:01:00");

        await Page.Clock.RunForAsync(5000);

        await Expect(DimOverlay()).ToHaveTextAsync("00:00:55");
    }

    // The first Escape only removes the overlay, and the focus goes to the detail, so the next one closes it.
    [Test]
    public async Task Dimming_Escape_RemovesTheOverlayAndKeepsTheDetail_TheNextEscapeClosesIt()
    {
        await StartWithAsync(dim: "Black");

        await StartTimerAsync();
        await Expect(DimOverlay()).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Escape");

        await Expect(DimOverlay()).ToHaveCountAsync(0);
        await Expect(Page.Locator("#habit-component")).ToBeVisibleAsync();
        await Expect(Page.Locator("#habit-component")).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Escape");
        // Closing waits for a zero-delay timeout first, which the paused clock fires only when it moves.
        await Page.Clock.RunForAsync(1);

        await Expect(Page.Locator("#habit-component")).ToHaveCountAsync(0);
    }

    // A key typed in the detail is input like a tap, so the overlay stays away while the user types.
    [Test]
    public async Task Dimming_TypingInTheDetail_KeepsTheOverlayAway()
    {
        await StartWithAsync(dim: "Black");

        await StartTimerAsync();
        await DimOverlay().ClickAsync();

        await Page.Clock.RunForAsync(9000);
        await Page.Locator("[data-habits-step-8] input").PressAsync("a");
        await Page.Clock.RunForAsync(9000);

        await Expect(DimOverlay()).ToHaveCountAsync(0);

        await Page.Clock.RunForAsync(1000);

        await Expect(DimOverlay()).ToBeVisibleAsync();
    }

    [Test]
    public async Task Alarm_PlaysAtTheEndAndStopsOnDismissal()
    {
        await StartWithAsync(alarm: true, initScripts: AlarmSoundTests.RecordingMedia);

        await StartTimerAsync();
        await Page.Clock.RunForAsync(60_000);

        await Expect(AlarmOverlay()).ToBeVisibleAsync();
        await Page.WaitForFunctionAsync("() => window.__alarmElement && !window.__alarmElement.paused && !window.__alarmElement.muted");

        await AlarmOverlay().ClickAsync();

        await Expect(AlarmOverlay()).ToHaveCountAsync(0);
        await Page.WaitForFunctionAsync("() => window.__alarmElement.paused");
        await Expect(TimerButton("bi-play")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Alarm_RingDuration_StopsTheSoundAndRemovesTheOverlayByItself()
    {
        await StartWithAsync(alarm: true, ringSeconds: "5", initScripts: AlarmSoundTests.RecordingMedia);

        await StartTimerAsync();
        await Page.Clock.RunForAsync(60_000);

        await Expect(AlarmOverlay()).ToBeVisibleAsync();
        await Page.WaitForFunctionAsync("() => window.__alarmElement && !window.__alarmElement.paused");

        await Page.Clock.RunForAsync(4000);
        await Expect(AlarmOverlay()).ToBeVisibleAsync();

        await Page.Clock.RunForAsync(1000);

        await Expect(AlarmOverlay()).ToHaveCountAsync(0);
        await Page.WaitForFunctionAsync("() => window.__alarmElement.paused");
    }

    // The app holds one lock while the timer runs, lets it go on Pause and Stop, and takes it again on Resume.
    [Test]
    public async Task WakeLock_HeldWhileTheTimerRuns_ReleasedOnPauseAndStop()
    {
        await StartWithAsync(alarm: true, initScripts: WakeLockTests.RecordingWakeLock);

        await StartTimerAsync();
        await Page.WaitForFunctionAsync("() => window.__wakeLock.held === 1");

        await TimerButton("bi-pause").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__wakeLock.held === 0");

        await TimerButton("bi-play").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__wakeLock.held === 1");

        await TimerButton("bi-stop").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__wakeLock.held === 0");

        Assert.That(await Page.EvaluateAsync<int[]>("() => [window.__wakeLock.requests, window.__wakeLock.releases]"), Is.EqualTo(new[] { 2, 2 }));
    }

    [Test]
    public async Task Settings_SurviveAReload()
    {
        await Page.Clock.InstallAsync(new ClockInstallOptions { TimeDate = _now });
        await GotoAsync();

        await OpenSidebarAsync("bi-gear");
        await Page.Locator("label[for='TimerAlarm']").ClickAsync();
        await Page.Locator("[data-settings-step-29] select").SelectOptionAsync("BlackWithRemainingTime");
        await Page.Locator("[data-settings-step-30] select").SelectOptionAsync("30");

        // The enum is stored as its number, and the JS interop serializer camelCases the names, with a PascalCase fallback.
        await WaitForIndexedDbAsync("SettingsEntity", """
            settings => settings.some(s => (s.timerAlarm ?? s.TimerAlarm) === true && (s.timerDim ?? s.TimerDim) === 2 && (s.timerRingSeconds ?? s.TimerRingSeconds) === 30)
            """);

        await Page.ReloadAsync();
        await OpenSidebarAsync("bi-gear");

        await Expect(Page.Locator("#TimerAlarm")).ToBeCheckedAsync();
        await Expect(Page.Locator("[data-settings-step-29] select")).ToHaveValueAsync("BlackWithRemainingTime");
        await Expect(Page.Locator("[data-settings-step-30] select")).ToHaveValueAsync("30");
    }
}
