using System.Globalization;

namespace OpenHabitTracker.DeviceTests.MacCatalyst;

[TestFixture]
public class NotificationTests : MacCatalystTest
{
    // On the Mac, notification banners and the permission request live in Notification Center, another app.
    private const string NotificationCenter = "com.apple.notificationcenterui";

    // A reminder fires at its time, and clicking its banner opens its task: with the app in the background,
    // and with the app quit, where the click starts the app and arrives before the page exists.
    // The task's detail is closed before the banner, so only the click can open it again.
    [TestCase(false, TestName = "Reminder_BannerClickedWithTheAppInTheBackground_OpensItsTask")]
    [TestCase(true, TestName = "Reminder_BannerClickedWithTheAppQuit_OpensItsTask")]
    public void Reminder_BannerClicked_OpensItsTask(bool quit)
    {
        string title = $"Reminder {DateTime.Now:HHmmss}";
        AfterTest(() => RemoveNotifications(title));

        ResetApp();
        LaunchApp();
        TurnOnRemindersOneMinuteBefore();

        DateTime plannedAt = MinutesAhead(3);

        // The Tasks link wraps an inner link of the same label at the same place; either one opens the page.
        WaitForNativeElement(Labelled(LinkType, "Tasks")).Click();
        WaitForNativeElement(Labelled(ButtonType, "Add new task")).Click();
        WaitForNativeElement(Labelled(TextFieldType, "Task title")).SendKeys(title);
        WaitForNativeElement(Labelled(ButtonType, "Save")).Click();
        WaitForNativeElement(Labelled(ButtonType, title)).Click();

        SetPlannedDate(plannedAt);
        SetPlannedTime("Time", plannedAt);

        WaitForNativeElement(Labelled(ButtonType, "Close")).Click();
        Assert.That(WaitUntil(() => Driver.FindElements(Labelled(TextFieldType, "Task title")).Count == 0, DefaultTimeout), Is.True, "The task detail did not close");

        LeaveApp(quit);
        ClickBanner(title);

        Assert.That(WaitUntil(() => Driver.FindElements(Labelled(TextFieldType, "Task title")).Any(field => field.GetAttribute("value") == title), StartupTimeout), Is.True,
            "The click did not open the task");
        Assert.That(AppCrash(), Is.Null, "The app crashed");
    }

    // A habit with a planned time reminds like a task, scheduled from the thread pool, and clicking its banner opens the habit.
    [TestCase(false, TestName = "HabitReminder_BannerClickedWithTheAppInTheBackground_OpensItsHabit")]
    [TestCase(true, TestName = "HabitReminder_BannerClickedWithTheAppQuit_OpensItsHabit")]
    public void HabitReminder_BannerClicked_OpensItsHabit(bool quit)
    {
        string title = $"Habit reminder {DateTime.Now:HHmmss}";
        AfterTest(() => RemoveNotifications(title));

        ResetApp();
        LaunchApp();
        TurnOnRemindersOneMinuteBefore();

        DateTime plannedAt = MinutesAhead(3);
        Assume.That(plannedAt.Date, Is.EqualTo(DateTime.Today), "The planned time crosses midnight");

        AddTimedHabit(title, plannedAt);

        LeaveApp(quit);
        ClickBanner(title);

        Assert.That(WaitUntil(() => Driver.FindElements(Labelled(TextFieldType, "Habit title")).Any(field => field.GetAttribute("value") == title), StartupTimeout), Is.True,
            "The click did not open the habit");
        Assert.That(AppCrash(), Is.Null, "The app crashed");
    }

    // A save changes only the requests that change, so a reminder in Notification Center is not taken out of it.
    // The other habit is added first and done from today's cell of its own row, the first one from its title down:
    // beside the title in a wide window, below it in a narrow one.
    [Test]
    public void HabitReminder_InNotificationCenterWhenAnotherHabitIsDone_StaysThere()
    {
        string title = $"In Notification Center {DateTime.Now:HHmmss}";
        AfterTest(() => RemoveNotifications(title));
        const string Another = "Another habit";

        ResetApp();
        LaunchApp();
        TurnOnRemindersOneMinuteBefore();

        DateTime plannedAt = MinutesAhead(2);
        Assume.That(plannedAt.Date, Is.EqualTo(DateTime.Today), "The planned time crosses midnight");

        OpenHabitsPage();
        WaitForNativeElement(Labelled(ButtonType, "Add new habit")).Click();
        WaitForNativeElement(Labelled(TextFieldType, "Habit title")).SendKeys(Another);
        WaitForNativeElement(Labelled(ButtonType, "Save")).Click();

        AddTimedHabit(title, plannedAt);

        By banner = MobileBy.IosNSPredicate($"elementType == 3 AND label CONTAINS '{title}'");

        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = NotificationCenter });
        Assert.That(WaitUntil(() => Driver.FindElements(banner).Count > 0, TimeSpan.FromMinutes(4)), Is.True, "The reminder never arrived");

        Assert.That(InNotificationCenter(title), Is.True, "The reminder is not in Notification Center");

        // A day cell is a group in the accessibility tree, or a button.
        string today = $"{DateTime.Today.ToString("dddd, MMMM d", CultureInfo.GetCultureInfo("en-US"))} \u2014";
        WaitForNativeElement(Labelled(ButtonType, Another));
        System.Drawing.Rectangle anotherTitle = Driver.FindElement(Labelled(ButtonType, Another)).Rect;
        AppiumElement todayCell = Driver.FindElements(MobileBy.IosNSPredicate($"elementType IN {{3, {ButtonType}}} AND label BEGINSWITH '{today}'"))
            .Where(cell => cell.Rect.Top >= anotherTitle.Top)
            .OrderBy(cell => cell.Rect.Top)
            .First();

        // Both rows' cells carry the same label before; the done one's label changes.
        string before = todayCell.GetAttribute("label");
        By undoneCells = MobileBy.IosNSPredicate($"elementType IN {{3, {ButtonType}}} AND label == '{before}'");
        int undone = Driver.FindElements(undoneCells).Count;
        todayCell.Click();

        Assert.That(WaitUntil(() => Driver.FindElements(undoneCells).Count < undone, DefaultTimeout), Is.True, "The other habit was not done");

        Assert.That(WaitUntil(() => !InNotificationCenter(title), TimeSpan.FromSeconds(10)), Is.False, "A completion of another habit took the reminder out of Notification Center");

        Assert.That(AppCrash(), Is.Null, "The app crashed");
    }

    // macOS keeps what the app scheduled, for a month ahead, and what it delivered, when the app's data is deleted.
    // Started with reminders off, as it is without data, the app takes both out itself.
    private void RemoveNotifications(string title)
    {
        ResetApp();
        LaunchApp();
        WaitForNativeElement(Labelled(ButtonType, "Toggle menu"), StartupTimeout);

        Assert.That(WaitUntil(() => !InNotificationCenter(title), StartupTimeout), Is.True, "The reminder stayed in Notification Center");
    }

    // Opens the Notification Center list with a click on the menu bar clock, looks for the notification in it, closes it,
    // and brings the app back to the front.
    // Activating Notification Center alone shows only the banners still on screen, which macOS takes away after a few seconds.
    // The clock is Control Center's; each notification in the list is a group labelled with the app's name, its title and its body.
    private bool InNotificationCenter(string title)
    {
        By clock = MobileBy.AccessibilityId("com.apple.menuextra.clock");
        By widgets = MobileBy.AccessibilityId("widget-editor-button");

        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = "com.apple.controlcenter" });
        WaitForNativeElement(clock).Click();

        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = NotificationCenter });
        Assert.That(WaitUntil(() => Driver.FindElements(widgets).Count > 0, DefaultTimeout), Is.True, "Notification Center did not open");

        bool found = WaitUntil(() => Driver.FindElements(MobileBy.IosNSPredicate($"elementType == 3 AND label CONTAINS '{title}'")).Count > 0, TimeSpan.FromSeconds(3));

        Driver.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new[] { "XCUIKeyboardKeyEscape" } });
        Assert.That(WaitUntil(() => Driver.FindElements(widgets).Count == 0, DefaultTimeout), Is.True, "Notification Center did not close");

        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = BundleId });

        return found;
    }

    // Remind 1 minute before the planned time; turning reminders on asks for the permission the first time.
    private void TurnOnRemindersOneMinuteBefore()
    {
        OpenMenuEntry("Settings");
        By remindSwitch = Labelled(SwitchType, "Remind before the planned time");
        ScrollIntoWindow("Settings, region", remindSwitch).Click();
        AllowNotificationsIfAsked(remindSwitch);

        ScrollIntoWindow("Settings, region", Labelled(PopUpButtonType, "Remind minutes")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate($"elementType == {MenuItemType} AND identifier == '1'")).Click();
        Assert.That(WaitUntil(() => Driver.FindElement(Labelled(PopUpButtonType, "Remind minutes")).GetAttribute("value") == "1", DefaultTimeout), Is.True, "The reminder lead did not change to 1 minute");

        CloseSidebar("Settings, region");
    }

    // At least the given minutes ahead, rounded up to a whole minute.
    private static DateTime MinutesAhead(int minutes)
    {
        DateTime ahead = DateTime.Now.AddMinutes(minutes + 1);

        return new DateTime(ahead.Year, ahead.Month, ahead.Day, ahead.Hour, ahead.Minute, 0);
    }

    // The Habits link wraps an inner link of the same label at the same place; either one opens the page.
    private void OpenHabitsPage()
    {
        WaitForNativeElement(Labelled(LinkType, "Habits")).Click();
        WaitForNativeElement(Labelled(ButtonType, "Add new habit"));
    }

    // Adds a habit, gives it the time of day in its detail, and closes the detail before the banner, so only the click can open it again.
    private void AddTimedHabit(string title, DateTime plannedAt)
    {
        OpenHabitsPage();
        WaitForNativeElement(Labelled(ButtonType, "Add new habit")).Click();
        WaitForNativeElement(Labelled(TextFieldType, "Habit title")).SendKeys(title);
        WaitForNativeElement(Labelled(ButtonType, "Save")).Click();
        WaitForNativeElement(Labelled(ButtonType, title)).Click();

        SetPlannedTime("Planned at", plannedAt);

        WaitForNativeElement(Labelled(ButtonType, "Close")).Click();
        Assert.That(WaitUntil(() => Driver.FindElements(Labelled(TextFieldType, "Habit title")).Count == 0, DefaultTimeout), Is.True, "The habit detail did not close");
    }

    private void LeaveApp(bool quit)
    {
        if (quit)
            TerminateApp();
        else
            Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = "com.apple.finder" });

        Assert.That(WaitUntil(() => AppState() != 4, DefaultTimeout), Is.True, "The app is still in the foreground");
    }

    // The banner stays in Notification Center, named after the reminder's title among its texts.
    private void ClickBanner(string title)
    {
        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = NotificationCenter });
        By banner = MobileBy.IosNSPredicate($"elementType == 3 AND label CONTAINS '{title}'");
        Assert.That(WaitUntil(() => Driver.FindElements(banner).Count > 0, TimeSpan.FromMinutes(5)), Is.True, "The reminder never arrived");
        Driver.FindElement(banner).Click();

        Assert.That(WaitUntil(() => AppState() == 4, StartupTimeout), Is.True, "The click did not bring the app to the foreground");
        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = BundleId });
    }

    // The permission request is a banner in Notification Center: hover it, open its Options menu, choose Allow.
    // Once allowed, macOS keeps the answer for the bundle id in a store the test cannot reset, so later runs are not asked,
    // and the switch turns on by itself.
    private void AllowNotificationsIfAsked(By remindSwitch)
    {
        if (WaitUntil(() => Driver.FindElement(remindSwitch).GetAttribute("value") == "1", TimeSpan.FromSeconds(5)))
            return;

        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = NotificationCenter });

        IWebElement request = WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 3 AND label CONTAINS 'Notifications may include'"));
        Driver.ExecuteScript("macos: hover", new Dictionary<string, object> { ["elementId"] = ((AppiumElement)request).Id });
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 16 AND title == 'Options'")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate($"elementType == {MenuItemType} AND title == 'Allow'")).Click();

        Driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = BundleId });

        Assert.That(WaitUntil(() => Driver.FindElement(remindSwitch).GetAttribute("value") == "1", DefaultTimeout), Is.True,
            "Reminders did not turn on; the notification permission may be refused for the test app in System Settings");
    }

    // The date input opens a calendar popover; its day cells are labelled like "Thursday, 19 November", today's with a "Today, " prefix.
    private void SetPlannedDate(DateTime date)
    {
        WaitForNativeElement(Labelled(StaticTextType, "Planned at")).Click();

        string day = $", {date.Day} {CultureInfo.GetCultureInfo("en-US").DateTimeFormat.GetMonthName(date.Month)}";
        By cell = MobileBy.IosNSPredicate($"elementType == 75 AND label ENDSWITH '{day}'");

        // The calendar opens on the current month, and the planned day is in the next one only right before a month ends.
        if (!WaitUntil(() => Driver.FindElements(cell).Count > 0, TimeSpan.FromSeconds(5)))
            WaitForNativeElement(MobileBy.AccessibilityId("DatePicker.NextMonth")).Click();

        WaitForNativeElement(cell).Click();
        ClosePopover();
    }

    // The time input, found by its label, opens a popover with an hour and a minute wheel, set to the current time.
    private void SetPlannedTime(string label, DateTime time)
    {
        WaitForNativeElement(Labelled(StaticTextType, label)).Click();

        Assert.That(WaitUntil(() => Driver.FindElements(Wheels).Count == 2 && PlannedTime(label) is not null, DefaultTimeout), Is.True, "The time input did not open an hour and a minute wheel");

        TurnWheel(label, 0, time.Hour, planned => planned.Hour);
        TurnWheel(label, 1, time.Minute, planned => planned.Minute);

        ClosePopover();

        Assert.That(PlannedTime(label), Is.EqualTo(TimeOnly.FromDateTime(time)), "Closing the picker changed the planned time");
    }

    private static readonly By Wheels = MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypePickerWheel");

    // Turns a wheel by clicking the row below its middle, which moves it one row on, until the input shows the value.
    // The wheel's own value is a row number, so the input is what is read. Digits are not typed, because the wheels
    // do not always take keyboard focus from a click.
    private void TurnWheel(string label, int index, int target, Func<TimeOnly, int> part)
    {
        const int RowHeight = 32;

        System.Drawing.Rectangle wheel = Driver.FindElements(Wheels)[index].Rect;

        for (int row = 0; row < 60; row++)
        {
            TimeOnly? before = PlannedTime(label);

            if (before is not null && part(before.Value) == target)
                return;

            Driver.ExecuteScript("macos: click", new Dictionary<string, object> { ["x"] = wheel.Left + wheel.Width / 2, ["y"] = wheel.Top + wheel.Height / 2 + RowHeight });

            Assert.That(WaitUntil(() => PlannedTime(label) != before, DefaultTimeout), Is.True, $"The wheel did not turn from {before}");
        }

        Assert.Fail($"The wheel did not reach {target}");
    }

    private TimeOnly? PlannedTime(string label)
    {
        return TimeOnly.TryParseExact(Driver.FindElement(Labelled(StaticTextType, label)).GetAttribute("value"), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly time) ? time : null;
    }

    // Escape closes a picker's popover, but the first one only takes the keyboard focus from the wheels when they have it,
    // and a click elsewhere while the popover is open only dismisses it.
    private void ClosePopover()
    {
        By popover = MobileBy.IosClassChain("**/XCUIElementTypePopover");

        bool closed = WaitUntil(() =>
        {
            if (Driver.FindElements(popover).Count == 0)
                return true;

            Driver.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new[] { "XCUIKeyboardKeyEscape" } });
            return WaitUntil(() => Driver.FindElements(popover).Count == 0, TimeSpan.FromSeconds(2));
        }, DefaultTimeout);

        Assert.That(closed, Is.True, "The picker's popover did not close");
    }
}
