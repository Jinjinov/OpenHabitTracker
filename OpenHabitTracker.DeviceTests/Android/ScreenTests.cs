namespace OpenHabitTracker.DeviceTests.Android;

// A running timer with dimming on keeps the screen on through FLAG_KEEP_SCREEN_ON and lowers it through the window's screenBrightness.
// Both are read from their effect: the window manager holds a screen wake lock for the app's visible window,
// and the display takes its brightness from the app's window.
[TestFixture]
public class ScreenTests : AndroidTest
{
    // Chromium on Android keeps the screen on while a DevTools client is attached, so Chromedriver alone would hold it.
    protected override bool DetachFromWebViewInNativeContext => true;

    private const string Title = "Read";

    private const string OnAndLow = "kept on, low";

    private const string OnAtUserBrightness = "kept on, user brightness";

    private const string GivenBack = "not kept on, user brightness";

    // Native context.
    private string ReadScreen()
    {
        bool on = Shell("dumpsys", "power").Split('\n').Any(line => line.Contains("SCREEN_BRIGHT_WAKE_LOCK") && line.Contains("'WindowManager/") && line.Contains(AppPackage));

        string display = Shell("dumpsys", "display");
        bool low = display.Contains($"mBrightnessReason=override({AppPackage}/") && display.Contains("mWindowManagerBrightnessOverride=0.01");

        return $"{(on ? "kept on" : "not kept on")}, {(low ? "low" : "user brightness")}";
    }

    // Returns the last state read, so a failure shows which half stayed. Leaves the context it found.
    private string WaitForScreen(string expected, TimeSpan timeout)
    {
        string previous = Driver.Context;
        Driver.Context = NativeContext;

        string screen = string.Empty;
        WaitUntil(() => (screen = ReadScreen()) == expected, timeout);

        Driver.Context = previous;

        return screen;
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
        ClearApp();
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
        SetChangedValue(Driver.FindElements(By.CssSelector("#habit-component [data-habits-step-18] select"))[1], durationMinutes.ToString());
    }

    private void StartTimer()
    {
        ClickUnderTheOverlay("[data-habits-step-21] button:has(i.bi-play)");
        WaitForElement("#dim-overlay");
    }

    [Test]
    public void DimmedTimer_KeepsTheScreenOnAndLowOnlyWhileItRuns()
    {
        OpenHabitWithDimmingOn(30);

        StartTimer();
        string started = WaitForScreen(OnAndLow, DefaultTimeout);

        ClickUnderTheOverlay("[data-habits-step-21] button:has(i.bi-pause)");
        string paused = WaitForScreen(GivenBack, DefaultTimeout);

        StartTimer();
        string resumed = WaitForScreen(OnAndLow, DefaultTimeout);

        ClickUnderTheOverlay("[data-habits-step-21] button:has(i.bi-stop)");
        string stopped = WaitForScreen(GivenBack, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.EqualTo(OnAndLow), "After Start");
            Assert.That(paused, Is.EqualTo(GivenBack), "After Pause");
            Assert.That(resumed, Is.EqualTo(OnAndLow), "After Resume");
            Assert.That(stopped, Is.EqualTo(GivenBack), "After Stop");
        });
    }

    [Test]
    public void DimmedTimer_DetailClosed_GivesTheScreenBack()
    {
        OpenHabitWithDimmingOn(30);

        StartTimer();
        string started = WaitForScreen(OnAndLow, DefaultTimeout);

        ClickUnderTheOverlay("[data-habits-step-11]");
        string closed = WaitForScreen(GivenBack, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.EqualTo(OnAndLow), "After Start");
            Assert.That(closed, Is.EqualTo(GivenBack), "After closing the detail");
        });
    }

    // Android itself stops applying the window's flags and brightness once the window leaves the screen.
    [Test]
    public void DimmedTimer_AppInBackground_GivesTheScreenBack()
    {
        OpenHabitWithDimmingOn(30);

        StartTimer();
        string started = WaitForScreen(OnAndLow, DefaultTimeout);

        Driver.Context = NativeContext;
        Driver.ExecuteScript("mobile: pressKey", new Dictionary<string, object> { ["keycode"] = 3 });
        string backgrounded = WaitForScreen(GivenBack, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.EqualTo(OnAndLow), "After Start");
            Assert.That(backgrounded, Is.EqualTo(GivenBack), "With the app in the background");
        });
    }

    // The ring keeps the screen on at the user's brightness, and its end gives the screen back.
    [Test]
    public void DimmedTimer_Ends_RingsWithTheScreenOnThenGivesItBack()
    {
        OpenHabitWithDimmingOn(1);

        StartTimer();
        string started = WaitForScreen(OnAndLow, DefaultTimeout);

        WaitForElement("#alarm-overlay", TimeSpan.FromMinutes(2));
        string ringing = WaitForScreen(OnAtUserBrightness, TimeSpan.FromSeconds(4));

        string ended = WaitForScreen(GivenBack, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.EqualTo(OnAndLow), "After Start");
            Assert.That(ringing, Is.EqualTo(OnAtUserBrightness), "While the alarm rings");
            Assert.That(ended, Is.EqualTo(GivenBack), "After the ring");
        });
    }
}
