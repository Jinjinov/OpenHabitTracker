namespace OpenHabitTracker.DeviceTests.iOS;

// The time a habit was done, asked for in the app's dialog and picked in the wheels WKWebView opens for its time field.
[TestFixture]
public class CompletionTimeTests : IosTest
{
    protected override IosBuild Build => IosBuild.Debug;

    // A new install asks for the time of a past day. The dialog moves the focus to its time field from script,
    // which must not open the wheels by itself; a tap does, and the time picked in them is the time stored.
    [Test]
    public void PastDay_WheelsOpenOnlyForATap_AndThePickedTimeIsStored()
    {
        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        OpenPage(HabitsPage);
        AddItem("Past habit");

        // On a phone the habit row's small calendar has room for today alone, so the past day is one of the detail's month.
        Row(HabitRows, "Past habit")!.Click();
        WaitForElement("#habit-component [data-habits-step-13] button[aria-label='Previous month']").Click();
        RunScript("arguments[0].click();", WaitForElement("#habit-component [data-habits-step-13] [role='row']:nth-child(3) button[role='gridcell']"));
        WaitForElement("#habit-component button[aria-label='Increase']").Click();

        WaitForElement("#completion-modal-time");
        Assert.That(WaitUntil(() => RunScript("return document.activeElement?.id;") as string == "completion-modal-time", DefaultTimeout), Is.True, "The time field did not get the focus");

        // A bounded wait, because what is checked is that nothing appears.
        Driver.Context = NativeContext;
        Assert.That(WaitUntil(() => Wheels().Count > 0, TimeSpan.FromSeconds(5)), Is.False, "The wheels opened without a tap");

        SwitchToWebView();
        TapNatively(WaitForElement("#completion-modal-time"));

        Assert.That(WaitUntil(() => Wheels().Count >= 2, DefaultTimeout), Is.True, "A tap on the time field opened no wheels");

        IReadOnlyList<IWebElement> wheels = Wheels();
        wheels[0].SendKeys("9");
        wheels[1].SendKeys("30");
        if (wheels.Count > 2)
            wheels[2].SendKeys("AM");

        Driver.FindElement(MobileBy.IosNSPredicate("type == 'XCUIElementTypeButton' AND name == 'Done'")).Click();

        SwitchToWebView();
        Assert.That(WaitUntil(() => WaitForElement("#completion-modal-time").GetDomProperty("value") == "09:30", DefaultTimeout), Is.True,
            $"The field shows {WaitForElement("#completion-modal-time").GetDomProperty("value")}");

        WaitForElement("#completion-modal-ok").Click();
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector("[role='dialog']")).Count == 0, DefaultTimeout), Is.True, "The dialog stayed open");

        Assert.That(WaitForElement("#habit-component input[aria-label='From']").GetDomProperty("value"), Is.EqualTo("09:30"));
    }

    // A past week asks for its date too; the day picked in the wheels of the dialog's date field is the day stored,
    // which the time list shows, also after the detail is opened again.
    [Test]
    public void PastWeek_ThePickedDateIsStored()
    {
        DateTime monday = OpenAPastWeekAndIncrease();
        DateTime picked = monday.AddDays(1);

        IWebElement date = WaitForElement("#completion-modal-date");
        Assert.That(date.GetDomProperty("value"), Is.EqualTo($"{monday.AddDays(3):yyyy-MM-dd}"), "The dialog does not start on the middle day of the week");

        PickDay(date, picked);

        SwitchToWebView();
        Assert.That(WaitUntil(() => WaitForElement("#completion-modal-date").GetDomProperty("value") == $"{picked:yyyy-MM-dd}", DefaultTimeout), Is.True,
            $"The field shows {WaitForElement("#completion-modal-date").GetDomProperty("value")}");

        WaitForElement("#completion-modal-ok").Click();
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector("[role='dialog']")).Count == 0, DefaultTimeout), Is.True, "The dialog stayed open");

        Assert.That(ReopenAndReadTheWeeksDate(monday), Is.EqualTo($"{picked:yyyy-MM-dd}"));
    }

    // The date of a week's completion in the time list opens the same wheels, and the day picked there is stored.
    [Test]
    public void PastWeek_TheDatePickedInTheTimeListIsStored()
    {
        DateTime monday = OpenAPastWeekAndIncrease();
        DateTime picked = monday.AddDays(1);

        WaitForElement("#completion-modal-ok").Click();
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector("[role='dialog']")).Count == 0, DefaultTimeout), Is.True, "The dialog stayed open");

        PickDay(WaitForElement(ListDate), picked);

        SwitchToWebView();
        Assert.That(WaitUntil(() => WaitForElement(ListDate).GetDomProperty("value") == $"{picked:yyyy-MM-dd}", DefaultTimeout), Is.True,
            $"The field shows {WaitForElement(ListDate).GetDomProperty("value")}");

        Assert.That(ReopenAndReadTheWeeksDate(monday), Is.EqualTo($"{picked:yyyy-MM-dd}"));
    }

    // The date of the first completion in the time list of the selected week.
    private const string ListDate = "#habit-component [data-habits-step-13] input[type='date']";

    // Adds a weekly habit with the large calendar in repeat periods, opens the year before in its detail, selects week 21 there,
    // and presses the + under it, which asks for the date and the time. Returns the Monday of that week.
    // The year before is in the past whenever the test runs, and its week 21 lies inside it.
    private DateTime OpenAPastWeekAndIncrease()
    {
        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-gear");
        WaitForElement("label[for='ShowLargeCalendarInRepeatPeriod']").Click();
        WaitForElement("#closeSidebar").Click();

        OpenPage(HabitsPage);
        AddItem("Weekly habit");
        Row(HabitRows, "Weekly habit")!.Click();
        SetChangedValue(WaitForElement("#habit-component [data-habits-step-15] select"), "Week");

        DateTime monday = System.Globalization.ISOWeek.ToDateTime(DateTime.Today.Year - 1, 21, DayOfWeek.Monday);

        OpenTheYearBefore();
        RunScript("arguments[0].click();", WaitForElement(WeekCell(monday)));
        WaitForElement("#habit-component button[aria-label='Increase']").Click();

        return monday;
    }

    private void OpenTheYearBefore()
    {
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector("#habit-component [data-habits-step-13] button[role='gridcell']")).Count == 56, DefaultTimeout), Is.True, "The detail does not show the weeks of a year");
        RunScript("document.querySelector(\"#habit-component [data-habits-step-13] button[aria-label='Previous year']\").click();");
    }

    // The cell of the week that starts on the Monday, by the start of its label: a fresh install is English with Monday weeks.
    private static string WeekCell(DateTime monday)
    {
        System.Globalization.CultureInfo english = System.Globalization.CultureInfo.GetCultureInfo("en-US");

        return $"#habit-component [data-habits-step-13] button[role='gridcell'][aria-label^='W{System.Globalization.ISOWeek.GetWeekOfYear(monday)}, {monday.ToString("dddd, MMMM d", english)} - ']";
    }

    // Taps the field, which opens WebKit's date wheels, month, day and year in an English install, and picks the day. Leaves the native context active.
    private void PickDay(IWebElement field, DateTime day)
    {
        TapNatively(field);

        Assert.That(WaitUntil(() => Wheels().Count >= 3, DefaultTimeout), Is.True, "A tap on the date field opened no wheels");

        IReadOnlyList<IWebElement> wheels = Wheels();
        wheels[0].SendKeys(day.ToString("MMMM", System.Globalization.CultureInfo.GetCultureInfo("en-US")));
        wheels[1].SendKeys(day.Day.ToString());
        wheels[2].SendKeys(day.Year.ToString());

        Driver.FindElement(MobileBy.IosNSPredicate("type == 'XCUIElementTypeButton' AND name == 'Done'")).Click();
    }

    // Closes and reopens the habit's detail, selects the week again, and returns the date the time list shows for it.
    private string? ReopenAndReadTheWeeksDate(DateTime monday)
    {
        WaitForElement("[data-habits-step-11]").Click();
        Row(HabitRows, "Weekly habit")!.Click();

        OpenTheYearBefore();
        RunScript("arguments[0].click();", WaitForElement(WeekCell(monday)));

        return WaitForElement(ListDate).GetDomProperty("value");
    }

    // Native context only.
    private IReadOnlyList<IWebElement> Wheels() => Driver.FindElements(MobileBy.IosClassChain("**/XCUIElementTypePickerWheel"));

    // Web context: taps a page element at its centre on the screen, as a finger would, which is what opens WebKit's input view.
    // The page's rectangles are in points from the WebView's top. Leaves the native context active.
    private void TapNatively(IWebElement element)
    {
        Dictionary<string, object> box = (Dictionary<string, object>)RunScript("""
            const r = arguments[0].getBoundingClientRect();
            return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
            """, element)!;

        System.Drawing.Rectangle webView = WebViewFrame();

        Driver.Context = NativeContext;
        Driver.ExecuteScript("mobile: tap", new Dictionary<string, object>
        {
            ["x"] = webView.Left + Convert.ToDouble(box["x"]),
            ["y"] = webView.Top + Convert.ToDouble(box["y"])
        });
    }
}
