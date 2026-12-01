namespace OpenHabitTracker.DeviceTests.MacCatalyst;

[TestFixture]
public class TimeInputTests : MacCatalystTest
{
    // WebKit opens <input type="time"> in a wheels-style UIDatePicker, which the Mac idiom forbids: UIKit throws and the app
    // terminates. The app gives that picker the Pad idiom; this is the guard that WebKit still sets the style the way the app
    // expects, so a WebKit update cannot bring the crash back unnoticed.
    // The wheels are 352 x 246 points; any other style the Mac idiom allows is at most 155 x 76, too small to use.
    // The page is reachable only through the accessibility tree, so its English labels are the locators.
    [Test]
    public void TaskTimeField_Clicked_OpensTheWheelsWithoutCrashing()
    {
        ResetApp();
        LaunchApp();

        // The Tasks link wraps an inner link of the same label at the same place; either one opens the page.
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 42 AND label == 'Tasks'"), StartupTimeout).Click();

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Add new task'")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 49 AND label == 'Task title'")).SendKeys("Time field task");
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Save'")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Time field task'")).Click();

        // The time input shows in the tree as a static text carrying the input's label.
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 48 AND label == 'Time'")).Click();

        // The picker opens in a popover; the wheels would have ended the app before it appeared.
        bool pickerShown = WaitUntil(() => Driver.FindElements(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Count > 0, DefaultTimeout);

        Assert.That(AppCrash(), Is.Null, "The app crashed when the time field opened its picker");
        Assert.That(AppState(), Is.EqualTo(4), "The app left the foreground");
        Assert.That(pickerShown, Is.True, "No time picker opened");

        System.Drawing.Rectangle picker = Driver.FindElement(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Rect;
        Assert.That(picker.Height, Is.GreaterThan(200), $"The time picker is {picker.Width} x {picker.Height} points, not the wheels");

        Driver.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new[] { "XCUIKeyboardKeyEscape" } });
    }

    // The habit's time of day is the same kind of input, in the habit's detail.
    [Test]
    public void HabitTimeField_Clicked_OpensTheWheelsWithoutCrashing()
    {
        ResetApp();
        LaunchApp();

        // The Habits link wraps an inner link of the same label at the same place; either one opens the page.
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 42 AND label == 'Habits'"), StartupTimeout).Click();

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Add new habit'")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 49 AND label == 'Habit title'")).SendKeys("Time field habit");
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Save'")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Time field habit'")).Click();

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 48 AND label == 'Planned at'")).Click();

        bool pickerShown = WaitUntil(() => Driver.FindElements(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Count > 0, DefaultTimeout);

        Assert.That(AppCrash(), Is.Null, "The app crashed when the time field opened its picker");
        Assert.That(AppState(), Is.EqualTo(4), "The app left the foreground");
        Assert.That(pickerShown, Is.True, "No time picker opened");

        System.Drawing.Rectangle picker = Driver.FindElement(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Rect;
        Assert.That(picker.Height, Is.GreaterThan(200), $"The time picker is {picker.Width} x {picker.Height} points, not the wheels");

        Driver.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new[] { "XCUIKeyboardKeyEscape" } });
    }

    // The time field of the dialog that asks when a habit was done opens the same wheels, inside the app's dialog,
    // and the app stays usable after Escape closes them: OK then stores the day's completion.
    // A new install asks for the time of a past day. In a wide window a habit's day cells are groups labelled with the day.
    [Test]
    public void CompletionTimeField_Clicked_OpensTheWheelsWithoutCrashing()
    {
        ResetApp();
        LaunchApp();

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 42 AND label == 'Habits'"), StartupTimeout).Click();

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Add new habit'")).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 49 AND label == 'Habit title'")).SendKeys("Time field habit");
        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'Save'")).Click();

        string day = DateTime.Today.AddDays(-1).ToString("dddd, MMMM d", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        WaitForNativeElement(MobileBy.IosNSPredicate($"label BEGINSWITH '{day} — 0 times done'")).Click();

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 48 AND label == 'Done at'")).Click();

        bool pickerShown = WaitUntil(() => Driver.FindElements(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Count > 0, DefaultTimeout);

        Assert.That(AppCrash(), Is.Null, "The app crashed when the time field opened its picker");
        Assert.That(AppState(), Is.EqualTo(4), "The app left the foreground");
        Assert.That(pickerShown, Is.True, "No time picker opened");

        System.Drawing.Rectangle picker = Driver.FindElement(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Rect;
        Assert.That(picker.Height, Is.GreaterThan(200), $"The time picker is {picker.Width} x {picker.Height} points, not the wheels");

        Driver.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new[] { "XCUIKeyboardKeyEscape" } });

        Assert.That(WaitUntil(() => Driver.FindElements(MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker")).Count == 0, DefaultTimeout), Is.True, "Escape left the wheels open");

        WaitForNativeElement(MobileBy.IosNSPredicate("elementType == 9 AND label == 'OK'")).Click();

        Assert.Multiple(() =>
        {
            Assert.That(AppCrash(), Is.Null, "The app crashed after the wheels closed");
            Assert.That(WaitUntil(() => Driver.FindElements(MobileBy.IosNSPredicate($"label BEGINSWITH '{day} — 1 times done'")).Count > 0, DefaultTimeout), Is.True, "OK stored no completion");
        });
    }

    // The date fields of a week, the one of the dialog that asks when a habit was done and the one of the time list,
    // open WebKit's date picker inside the app's dialog and in the detail, and the app stays usable after Escape closes it.
    // A new install asks for the date and the time of a past week; week 21 of the year before is in the past whenever the test runs.
    [Test]
    public void PeriodDateFields_Clicked_OpenTheirPickerWithoutCrashing()
    {
        ResetApp();
        LaunchApp();

        WaitForNativeElement(Labelled(LinkType, "Habits"), StartupTimeout);

        OpenMenuEntry("Settings");
        // The checkbox is a switch labelled with its label's text, and a click on the switch does not toggle it;
        // the label's text, a static text carrying the words as its value, toggles it through the label's for.
        By largeInPeriods = Labelled(SwitchType, "Large calendar in repeat periods");
        ScrollIntoWindow("Settings, region", MobileBy.IosNSPredicate($"elementType == {StaticTextType} AND value == 'Large calendar in repeat periods'")).Click();
        Assert.That(WaitUntil(() => Driver.FindElement(largeInPeriods).GetAttribute("value") == "1", DefaultTimeout), Is.True, "The large calendar did not switch to repeat periods");
        CloseSidebar("Settings, region");

        WaitForNativeElement(Labelled(LinkType, "Habits")).Click();
        WaitForNativeElement(Labelled(ButtonType, "Add new habit")).Click();
        WaitForNativeElement(Labelled(TextFieldType, "Habit title")).SendKeys("Weekly habit");
        WaitForNativeElement(Labelled(ButtonType, "Save")).Click();
        WaitForNativeElement(Labelled(ButtonType, "Weekly habit")).Click();

        WaitForNativeElement(Labelled(PopUpButtonType, "Repeat period")).Click();
        // A menu item's identifier is its option's value.
        WaitForNativeElement(MobileBy.IosNSPredicate($"elementType == {MenuItemType} AND identifier == 'week'")).Click();

        WaitForNativeElement(Labelled(ButtonType, "Previous year")).Click();

        DateTime monday = System.Globalization.ISOWeek.ToDateTime(DateTime.Today.Year - 1, 21, DayOfWeek.Monday);
        System.Globalization.CultureInfo english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        string week = $"W21, {monday.ToString("dddd, MMMM d", english)} - {monday.AddDays(6).ToString("dddd, MMMM d", english)}";

        WaitForNativeElement(MobileBy.IosNSPredicate($"elementType IN {{3, {ButtonType}}} AND label BEGINSWITH '{week} — 0 times done'")).Click();
        WaitForNativeElement(Labelled(ButtonType, "Increase")).Click();

        // The date input shows in the tree as a static text carrying the label of its field.
        WaitForNativeElement(Labelled(StaticTextType, "Date")).Click();
        AssertThePickerOpenedAndClose("the dialog's date field");

        WaitForNativeElement(Labelled(ButtonType, "OK")).Click();
        Assert.That(WaitUntil(() => Driver.FindElements(MobileBy.IosNSPredicate($"label BEGINSWITH '{week} — 1 times done'")).Count > 0, DefaultTimeout), Is.True, "OK stored no completion");

        // The time list's row has the label in front of the input, so the input is the last element carrying it.
        Driver.FindElements(Labelled(StaticTextType, "Date")).Last().Click();
        AssertThePickerOpenedAndClose("the time list's date field");
    }

    // The date picker opens in a popover, whatever its style; a crash would have ended the app before it appeared.
    private void AssertThePickerOpenedAndClose(string field)
    {
        By picker = MobileBy.IosClassChain("**/XCUIElementTypePopover/**/XCUIElementTypeDatePicker");

        bool pickerShown = WaitUntil(() => Driver.FindElements(picker).Count > 0, DefaultTimeout);

        Assert.That(AppCrash(), Is.Null, $"The app crashed when {field} opened its picker");
        Assert.That(AppState(), Is.EqualTo(4), "The app left the foreground");
        Assert.That(pickerShown, Is.True, $"No date picker opened for {field}");

        Driver.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new[] { "XCUIKeyboardKeyEscape" } });

        Assert.That(WaitUntil(() => Driver.FindElements(picker).Count == 0, DefaultTimeout), Is.True, $"Escape left the picker of {field} open");
    }
}
