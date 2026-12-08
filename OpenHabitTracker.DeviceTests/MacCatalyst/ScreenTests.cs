using System.Diagnostics;

namespace OpenHabitTracker.DeviceTests.MacCatalyst;

// A running timer with the alarm on keeps the display on through MAUI's DeviceDisplay, which on macCatalyst disables UIKit's idle timer.
// macOS reports it as a power assertion of the app's process, which pmset lists without elevation.
// The Mac2 host holds display assertions of its own while the session runs, so only the ones of OpenHT count.
[TestFixture]
public class ScreenTests : MacCatalystTest
{
    private const string Title = "Read";

    private static bool IsDisplayKeptOn()
    {
        ProcessStartInfo start = new("pmset", ["-g", "assertions"])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false
        };

        using Process pmset = Process.Start(start)!;
        string assertions = pmset.StandardOutput.ReadToEnd();
        pmset.WaitForExit();

        Assert.That(pmset.ExitCode, Is.Zero, "pmset did not list the power assertions");

        return assertions.Split('\n').Any(line => line.Contains("(OpenHT)") && line.Contains("PreventUserIdleDisplaySleep"));
    }

    // The alarm on, then a habit with a duration of 30 minutes, open in its detail.
    private void OpenHabitWithTheAlarmOn()
    {
        ResetApp();
        LaunchApp();

        WaitForNativeElement(Labelled(LinkType, "Habits"), StartupTimeout);

        OpenMenuEntry("Settings");
        // The checkbox is a switch labelled with its label's text, and a click on the switch does not toggle it;
        // the label's text, a static text carrying the words as its value, toggles it through the label's for.
        By alarm = Labelled(SwitchType, "Ring when the timer ends");
        ScrollIntoWindow("Settings, region", MobileBy.IosNSPredicate($"elementType == {StaticTextType} AND value == 'Ring when the timer ends'")).Click();
        Assert.That(WaitUntil(() => Driver.FindElement(alarm).GetAttribute("value") == "1", DefaultTimeout), Is.True, "The alarm did not switch on");
        CloseSidebar("Settings, region");

        WaitForNativeElement(Labelled(LinkType, "Habits")).Click();
        WaitForNativeElement(Labelled(ButtonType, "Add new habit")).Click();
        WaitForNativeElement(Labelled(TextFieldType, "Habit title")).SendKeys(Title);
        WaitForNativeElement(Labelled(ButtonType, "Save")).Click();
        WaitForNativeElement(Labelled(ButtonType, Title)).Click();

        WaitForNativeElement(Labelled(PopUpButtonType, "Duration minutes")).Click();
        // A menu item's identifier is its option's value.
        WaitForNativeElement(MobileBy.IosNSPredicate($"elementType == {MenuItemType} AND identifier == '30'")).Click();
    }

    [Test]
    public void Timer_WithTheAlarm_KeepsTheDisplayOnWhileItRuns()
    {
        OpenHabitWithTheAlarmOn();

        bool before = IsDisplayKeptOn();

        WaitForNativeElement(Labelled(ButtonType, "Start")).Click();
        bool started = WaitUntil(IsDisplayKeptOn, DefaultTimeout);

        WaitForNativeElement(Labelled(ButtonType, "Pause")).Click();
        bool paused = WaitUntil(() => !IsDisplayKeptOn(), DefaultTimeout);

        WaitForNativeElement(Labelled(ButtonType, "Resume")).Click();
        bool resumed = WaitUntil(IsDisplayKeptOn, DefaultTimeout);

        WaitForNativeElement(Labelled(ButtonType, "Stop")).Click();
        bool stopped = WaitUntil(() => !IsDisplayKeptOn(), DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False, "The display is kept on before the timer starts");
            Assert.That(started, Is.True, "Start did not keep the display on");
            Assert.That(paused, Is.True, "Pause did not let the display sleep");
            Assert.That(resumed, Is.True, "Resume did not keep the display on again");
            Assert.That(stopped, Is.True, "Stop did not let the display sleep");
        });
    }

    [Test]
    public void Timer_DetailClosedWhileItRuns_LetsTheDisplaySleep()
    {
        OpenHabitWithTheAlarmOn();

        WaitForNativeElement(Labelled(ButtonType, "Start")).Click();
        bool started = WaitUntil(IsDisplayKeptOn, DefaultTimeout);

        WaitForNativeElement(Labelled(ButtonType, "Close")).Click();
        bool closed = WaitUntil(() => !IsDisplayKeptOn(), DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.True, "Start did not keep the display on");
            Assert.That(closed, Is.True, "The display stays on after the detail closed");
        });
    }
}
