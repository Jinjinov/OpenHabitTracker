using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenHabitTracker.DeviceTests.iOS;

// A running timer with dimming on disables the idle timer and lowers the screen's brightness.
// Neither can be read from the app, but UIKit sends both to SpringBoard as client settings of the app's scene,
// and SpringBoard logs every change of them, which the simulator's log shows.
// The simulator has no backlight and commits its brightness back to 0.5 a second after any change,
// so the app's restore of 0.5 changes nothing and is not logged; only the dimming is.
[TestFixture]
public partial class ScreenTests : IosTest
{
    protected override IosBuild Build => IosBuild.Debug;

    private const string Title = "Read";

    private const double Dimmed = 0.01;

    private DateTimeOffset _launchedAt;

    [GeneratedRegex(@"idleTimerDisabled = (YES|NO);")]
    private static partial Regex IdleTimerDisabled();

    [GeneratedRegex(@"brightnessLevel = ([0-9.]+);")]
    private static partial Regex BrightnessLevel();

    // The scene's idle timer setting and brightness, as last changed since the launch; null for one never changed.
    private (bool? IdleTimerDisabled, double? Brightness) ReadScene()
    {
        // The log's start is whole seconds, and an earlier launch of the same bundle logs the same scene, so each entry's own time decides.
        string log = Simctl("spawn", Udid, "log", "show", "--start", _launchedAt.AddSeconds(-1).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), "--style", "ndjson", "--info",
            "--predicate", $"process == \"SpringBoard\" AND composedMessage CONTAINS \"sceneID:{BundleId}-default] Client settings updated\"");

        bool? idleTimerDisabled = null;
        double? brightness = null;

        foreach (string line in log.Split('\n').Where(line => line.StartsWith('{')))
        {
            using JsonDocument entry = JsonDocument.Parse(line);

            if (!entry.RootElement.TryGetProperty("eventMessage", out JsonElement message) || !entry.RootElement.TryGetProperty("timestamp", out JsonElement timestamp))
                continue;

            if (DateTimeOffset.ParseExact(timestamp.GetString()!, "yyyy-MM-dd HH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture) < _launchedAt)
                continue;

            string text = message.GetString() ?? string.Empty;

            Match idle = IdleTimerDisabled().Match(text);
            if (idle.Success)
                idleTimerDisabled = idle.Groups[1].Value == "YES";

            Match level = BrightnessLevel().Match(text);
            if (level.Success)
                brightness = double.Parse(level.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        return (idleTimerDisabled, brightness);
    }

    private bool WaitForIdleTimerDisabled(bool disabled, TimeSpan timeout)
    {
        return WaitUntil(() => ReadScene().IdleTimerDisabled == disabled, timeout);
    }

    // Web context only. The dim overlay covers the detail, and a tap on it only removes the overlay, which restores the brightness by itself;
    // a click from script reaches the button without that input, so the button alone decides what the screen does.
    private void ClickUnderTheOverlay(string cssSelector)
    {
        RunScript("arguments[0].click();", WaitForElement(cssSelector));
    }

    // The alarm on with a ring of 5 seconds, dimming to black, then a habit with the duration, open in its detail. Leaves the web context active.
    private void OpenHabitWithDimmingOn(int durationMinutes)
    {
        ReinstallApp();

        _launchedAt = DateTimeOffset.Now;
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-gear");
        WaitForElement("label[for='TimerAlarm']").Click();
        SetChangedValue(WaitForElement("[data-settings-step-29] select"), "Black");
        SetChangedValue(WaitForElement("[data-settings-step-30] select"), "5");
        WaitForElement("#closeSidebar").Click();

        OpenPage(HabitsPage);
        AddItem(Title);
        Row(HabitRows, Title)!.Click();
        WaitForElement("#habit-component [data-habits-step-18] select");
        SetChangedValue(Driver.FindElements(By.CssSelector("#habit-component [data-habits-step-18] select"))[1], durationMinutes.ToString(CultureInfo.InvariantCulture));
    }

    private void StartTimer()
    {
        ClickUnderTheOverlay("[data-habits-step-21] button:has(i.bi-play)");
        WaitForElement("#dim-overlay");
    }

    [Test]
    public void DimmedTimer_DisablesTheIdleTimerAndDimsOnlyWhileItRuns()
    {
        OpenHabitWithDimmingOn(30);

        (bool? IdleTimerDisabled, double? Brightness) before = ReadScene();

        StartTimer();
        bool started = WaitForIdleTimerDisabled(true, DefaultTimeout);
        double? brightness = ReadScene().Brightness;

        ClickUnderTheOverlay("[data-habits-step-21] button:has(i.bi-pause)");
        bool paused = WaitForIdleTimerDisabled(false, DefaultTimeout);

        StartTimer();
        bool resumed = WaitForIdleTimerDisabled(true, DefaultTimeout);

        ClickUnderTheOverlay("[data-habits-step-21] button:has(i.bi-stop)");
        bool stopped = WaitForIdleTimerDisabled(false, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(before.IdleTimerDisabled, Is.Not.True, "The idle timer is disabled before the timer starts");
            Assert.That(before.Brightness, Is.Null, "The app changed the brightness before the timer started");
            Assert.That(started, Is.True, "Start did not disable the idle timer");
            Assert.That(brightness, Is.EqualTo(Dimmed).Within(0.0001), "Start did not dim the screen");
            Assert.That(paused, Is.True, "Pause did not enable the idle timer");
            Assert.That(resumed, Is.True, "Resume did not disable the idle timer again");
            Assert.That(stopped, Is.True, "Stop did not enable the idle timer");
        });
    }

    [Test]
    public void DimmedTimer_DetailClosed_EnablesTheIdleTimer()
    {
        OpenHabitWithDimmingOn(30);

        StartTimer();
        bool started = WaitForIdleTimerDisabled(true, DefaultTimeout);

        ClickUnderTheOverlay("[data-habits-step-11]");
        bool closed = WaitForIdleTimerDisabled(false, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.True, "Start did not disable the idle timer");
            Assert.That(closed, Is.True, "Closing the detail did not enable the idle timer");
        });
    }

    // Web context only: keeps the element the app plays, so the test can read whether WKWebView plays it.
    private void RecordPlayedMedia()
    {
        RunScript("""
            const play = HTMLMediaElement.prototype.play;
            HTMLMediaElement.prototype.play = function () {
                window.deviceTestAlarm = this;
                return play.call(this);
            };
            """);
    }

    // The ring keeps the idle timer disabled and plays the sound unmuted, its time advancing, which only a play WKWebView allowed does;
    // the end of the ring stops the sound and enables the idle timer.
    [Test]
    public void DimmedTimer_Ends_RingsWithTheIdleTimerDisabledThenEnablesIt()
    {
        OpenHabitWithDimmingOn(1);
        RecordPlayedMedia();

        StartTimer();
        bool started = WaitForIdleTimerDisabled(true, DefaultTimeout);

        WaitForElement("#alarm-overlay", TimeSpan.FromMinutes(2));
        bool ringing = ReadScene().IdleTimerDisabled == true;
        bool sounding = WaitUntil(() => RunScript("const alarm = window.deviceTestAlarm; return !!alarm && !alarm.paused && !alarm.muted && alarm.currentTime > 0;") is true, TimeSpan.FromSeconds(4));

        bool ended = WaitForIdleTimerDisabled(false, DefaultTimeout);
        bool silent = RunScript("return window.deviceTestAlarm.paused;") is true;

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.True, "Start did not disable the idle timer");
            Assert.That(ringing, Is.True, "The idle timer is enabled while the alarm rings");
            Assert.That(sounding, Is.True, "The alarm sound did not play");
            Assert.That(ended, Is.True, "The end of the ring did not enable the idle timer");
            Assert.That(silent, Is.True, "The alarm sound plays on after the ring");
        });
    }
}
