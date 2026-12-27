using System.Runtime.InteropServices;

namespace OpenHabitTracker.DeviceTests.Windows;

// A running timer with the alarm on keeps the display on: the MSIX through MAUI's DeviceDisplay, WinForms through the Screen Wake Lock API in WebView2.
// Windows reports a display request in the system's execution state, which any process can read;
// powercfg /requests names the process too, but only from an elevated prompt.
[TestFixture(WindowsHost.Msix)]
[TestFixture(WindowsHost.WinForms)]
public class ScreenTests(WindowsHost host) : WindowsTest(host)
{
    private const string Title = "Read";

    private const int SystemExecutionState = 16;

    private const uint DisplayRequired = 0x2;

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int informationLevel, nint inputBuffer, uint inputBufferLength, out uint outputBuffer, uint outputBufferLength);

    private static bool IsDisplayRequired()
    {
        Assert.That(CallNtPowerInformation(SystemExecutionState, 0, 0, out uint state, sizeof(uint)), Is.Zero, "Windows did not report its execution state");

        return (state & DisplayRequired) != 0;
    }

    // A display that is still held can be another program's doing, one that started during the test.
    // Windows drops a process's requests when it ends, so the app is ended with its WebView2: a request that outlives both is not the app's.
    private static void AssertTheAppLetsTheDisplaySleep(string message)
    {
        if (WaitUntil(() => !IsDisplayRequired(), DefaultTimeout))
            return;

        StopApp();

        // WebView2 runs as processes of its own, which name their app in the command line.
        RunToEnd("powershell.exe", "-NoProfile", "-Command",
            "Get-CimInstance Win32_Process -Filter \"Name='msedgewebview2.exe'\" | Where-Object CommandLine -like '*--webview-exe-name=OpenHT.exe*' | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }");

        Assume.That(WaitUntil(() => !IsDisplayRequired(), DefaultTimeout), Is.True, "Another program started to hold the display on, so the app's request cannot be told apart");

        Assert.Fail(message);
    }

    private void Click(string cssSelector)
    {
        WaitForElement(cssSelector).Click();
    }

    // The alarm on, then a habit with a duration of 30 minutes, open in its detail.
    private void OpenHabitWithTheAlarmOn()
    {
        // The state is the whole system's, so another program holding the display on, a video playing for one, would hide the app's request.
        Assume.That(IsDisplayRequired(), Is.False, "Another program holds the display on, so the app's request cannot be told apart");

        ClearData();
        StartApp();
        SwitchToWebView();

        OpenSidebar("bi-gear");
        Click("label[for='TimerAlarm']");
        Click("#closeSidebar");

        OpenPage(HabitsPage);
        AddItem(Title);
        Row(HabitRows, Title)!.Click();
        WaitForElement("#habit-component [data-habits-step-18] select");
        SetChangedValue(Driver.FindElements(By.CssSelector("#habit-component [data-habits-step-18] select"))[1], "30");
    }

    [Test]
    public void Timer_WithTheAlarm_KeepsTheDisplayOnWhileItRuns()
    {
        OpenHabitWithTheAlarmOn();

        Click("[data-habits-step-21] button:has(i.bi-play)");
        Assert.That(WaitUntil(IsDisplayRequired, DefaultTimeout), Is.True, "Start did not keep the display on");

        Click("[data-habits-step-21] button:has(i.bi-pause)");
        AssertTheAppLetsTheDisplaySleep("Pause did not let the display sleep");

        Click("[data-habits-step-21] button:has(i.bi-play)");
        Assert.That(WaitUntil(IsDisplayRequired, DefaultTimeout), Is.True, "Resume did not keep the display on again");

        Click("[data-habits-step-21] button:has(i.bi-stop)");
        AssertTheAppLetsTheDisplaySleep("Stop did not let the display sleep");
    }

    [Test]
    public void Timer_AppClosedWhileItRuns_LetsTheDisplaySleep()
    {
        OpenHabitWithTheAlarmOn();

        Click("[data-habits-step-21] button:has(i.bi-play)");
        Assert.That(WaitUntil(IsDisplayRequired, DefaultTimeout), Is.True, "Start did not keep the display on");

        CloseApp();

        AssertTheAppLetsTheDisplaySleep("The display stays on after the app closed");
    }
}
