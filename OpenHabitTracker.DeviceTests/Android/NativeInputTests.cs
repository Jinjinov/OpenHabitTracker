using System.Globalization;

namespace OpenHabitTracker.DeviceTests.Android;

[TestFixture]
public class NativeInputTests : AndroidTest
{
    // The tests pick times on the dial of a 12-hour clock with its AM and PM, whatever clock the device is set to.
    [SetUp]
    public void UseTwelveHourClock()
    {
        const string Setting = "time_12_24";

        string previous = Shell("settings", "get", "system", Setting).Trim();

        // A device that never had it set reads null, and takes the clock of its language.
        AfterTest(() =>
        {
            if (previous == "null")
                Shell("settings", "delete", "system", Setting);
            else
                Shell("settings", "put", "system", Setting, previous);
        });

        Shell("settings", "put", "system", Setting, "12");
    }

    // input type=time opens Android's clock dialog, and the value it hands back must reach the task.
    // Reopening the detail renders the field from the task again, not from what the input last showed.
    // Persisting the value is the e2e's EditTask_PlannedAt_PersistedAfterReload.
    [Test]
    public void PlannedTime_SetInTheSystemClockDialog_ReachesTheTask()
    {
        OpenNewTask("Timed task");

        TapNatively(WaitForElement("[data-tasks-step-12] input[type='time']"));

        // The dial's numbers are found by their digits, which do not change with the system language.
        WaitForNativeElement(By.Id("android:id/timePicker"));
        DialNumber("9").Click();
        DialNumber("30").Click();
        Driver.FindElement(By.Id("android:id/pm_label")).Click();
        Driver.FindElement(By.Id("android:id/button1")).Click();

        AssertTaskField("input[type='time']", "21:30");
    }

    // The habit's time of day goes through the same clock dialog.
    [Test]
    public void PlannedTime_SetInTheSystemClockDialog_ReachesTheHabit()
    {
        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenPage(HabitsPage);
        AddItem("Timed habit");
        Row(HabitRows, "Timed habit")!.Click();

        TapNatively(WaitForElement("#habit-component [data-habits-step-17] input[type='time']"));

        WaitForNativeElement(By.Id("android:id/timePicker"));
        DialNumber("7").Click();
        DialNumber("15").Click();
        Driver.FindElement(By.Id("android:id/am_label")).Click();
        Driver.FindElement(By.Id("android:id/button1")).Click();

        SwitchToWebView();
        Assert.That(WaitUntil(() => WaitForElement("#habit-component [data-habits-step-17] input[type='time']").GetDomProperty("value") == "07:15", DefaultTimeout), Is.True,
            $"The field shows {WaitForElement("#habit-component [data-habits-step-17] input[type='time']").GetDomProperty("value")}");

        // Reopened, the detail renders the field from the habit again.
        WaitForElement("[data-habits-step-11]").Click();
        Row(HabitRows, "Timed habit")!.Click();

        Assert.That(WaitForElement("#habit-component [data-habits-step-17] input[type='time']").GetDomProperty("value"), Is.EqualTo("07:15"), "The habit did not keep the time");
    }

    // input type=date opens Android's calendar dialog.
    [Test]
    public void PlannedDate_SetInTheSystemCalendarDialog_ReachesTheTask()
    {
        OpenNewTask("Dated task");

        TapNatively(WaitForElement("[data-tasks-step-12] input[type='date']"));

        // The 15th of the month the dialog opens on, which is the current one for an empty field.
        WaitForNativeElement(By.Id("android:id/datePicker"));
        Driver.FindElement(MobileBy.AndroidUIAutomator("new UiSelector().resourceId(\"android:id/month_view\").childSelector(new UiSelector().text(\"15\"))")).Click();
        Driver.FindElement(By.Id("android:id/button1")).Click();

        AssertTaskField("input[type='date']", $"{DeviceNow():yyyy-MM}-15");
    }

    // A select element opens as Android's own list; the option picked there must reach the note.
    [Test]
    public void Category_PickedInTheSystemList_ReachesTheNote()
    {
        ClearApp();
        LaunchApp();
        SwitchToWebView();

        // A category of its own, whose name, unlike the Welcome category's, does not change with the language.
        OpenSidebar("bi-tag");
        IWebElement categoryTitle = WaitForElement("[data-categories-step-1] input");
        SetValue(categoryTitle, "Picked category");
        WaitForElement("[data-categories-step-1] button:has(i.bi-plus-square)").Click();
        WaitForElement("#closeSidebar").Click();

        AddLongNoteAndOpenIt("Categorized note", lines: 1);

        TapNatively(WaitForElement("[data-notes-step-9] select"));
        WaitForNativeElement(MobileBy.AndroidUIAutomator("new UiSelector().text(\"Picked category\")")).Click();

        SwitchToWebView();
        Assert.That(WaitUntil(() => SelectedText("[data-notes-step-9] select") == "Picked category", DefaultTimeout), Is.True,
            $"The select shows {SelectedText("[data-notes-step-9] select")}");

        // Reopened, the detail renders the select from the note again.
        WaitForElement("[data-notes-step-7]").Click();
        Row(NoteRows, "Categorized note")!.Click();

        Assert.That(SelectedText("[data-notes-step-9] select"), Is.EqualTo("Picked category"), "The note did not keep the category");
    }

    // A new install asks for the time of a past day; the time picked in Android's clock dialog, opened from the dialog's field,
    // is the time the completion is stored at, which the detail's time list shows.
    // On a phone the habit row's small calendar has room for today alone, so the past day is one of the detail's month.
    [Test]
    public void CompletionTime_PickedInTheSystemClockDialogForAPastDay_IsStored()
    {
        OpenNewHabit("Past habit");

        RunScript("document.querySelector(\"#habit-component [data-habits-step-13] button[aria-label='Previous month']\").click();");
        IncreaseOn(WaitForElement("#habit-component [data-habits-step-13] [role='row']:nth-child(3) button[role='gridcell']"));

        PickTime(WaitForElement("#completion-modal-time"), hour: "9", minute: "30", pm: false);

        Assert.That(ConfirmAndReadTheTimeList("09:30"), Is.EqualTo(new[] { "09:30" }));
    }

    // On today the field has a max of the minute the dialog opened; the clock dialog still opens, and an earlier time picked in it is stored.
    [Test]
    public void CompletionTime_PickedInTheSystemClockDialogForTodayUnderAMax_IsStored()
    {
        OpenNewHabit("Today habit");

        OpenSidebar("bi-gear");
        SetChangedValue(WaitForElement("[data-settings-step-27] select"), "Always");
        WaitForElement("#closeSidebar").Click();

        IncreaseOn(WaitForElement("#habit-component [data-habits-step-13] button[role='gridcell'].border-primary-subtle"));

        IWebElement time = WaitForElement("#completion-modal-time");
        Assert.That(time.GetDomAttribute("max"), Is.Not.Null.And.Not.Empty, "The field of today has no max");

        // 12:00 AM is midnight, which is never later than now
        PickTime(time, hour: "12", minute: "0", pm: false);

        Assert.That(ConfirmAndReadTheTimeList("00:00"), Is.EqualTo(new[] { "00:00" }));
    }

    // A past week asks for its date too; the day picked in Android's calendar dialog, opened from the dialog's date field,
    // is the day the completion is stored on, which the time list shows, also after the detail is opened again.
    [Test]
    public void CompletionDate_PickedInTheSystemCalendarDialogForAPastWeek_IsStored()
    {
        DateTime monday = OpenAPastWeekAndIncrease();
        DateTime picked = AnotherDayOfTheMonthOfItsMiddle(monday);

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

    // The date of a week's completion in the time list goes through the same calendar dialog, and the day picked there is stored.
    [Test]
    public void TimeListDate_PickedInTheSystemCalendarDialog_IsStored()
    {
        DateTime monday = OpenAPastWeekAndIncrease();
        DateTime picked = AnotherDayOfTheMonthOfItsMiddle(monday);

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
        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-gear");
        WaitForElement("label[for='ShowLargeCalendarInRepeatPeriod']").Click();
        WaitForElement("#closeSidebar").Click();

        OpenPage(HabitsPage);
        AddItem("Weekly habit");
        Row(HabitRows, "Weekly habit")!.Click();
        SetChangedValue(WaitForElement("#habit-component [data-habits-step-15] select"), "Week");

        DateTime monday = ISOWeek.ToDateTime(DeviceNow().Year - 1, 21, DayOfWeek.Monday);

        OpenTheYearBefore();
        IncreaseOn(WaitForElement(WeekCell(monday)));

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
        CultureInfo english = CultureInfo.GetCultureInfo("en-US");

        return $"#habit-component [data-habits-step-13] button[role='gridcell'][aria-label^='W{ISOWeek.GetWeekOfYear(monday)}, {monday.ToString("dddd, MMMM d", english)} - ']";
    }

    // A day of the week other than its middle one, in the month the calendar dialog opens on: the Monday, or the Friday when the Monday is in the month before.
    private static DateTime AnotherDayOfTheMonthOfItsMiddle(DateTime monday) => monday.Month == monday.AddDays(3).Month ? monday : monday.AddDays(4);

    // Taps the field natively, which opens Android's calendar dialog on the month of the field's value, and picks the day. Leaves the native context active.
    private void PickDay(IWebElement field, DateTime day)
    {
        TapNatively(field);

        WaitForNativeElement(By.Id("android:id/datePicker"));
        Driver.FindElement(MobileBy.AndroidUIAutomator($"new UiSelector().resourceId(\"android:id/month_view\").childSelector(new UiSelector().text(\"{day.Day}\"))")).Click();
        Driver.FindElement(By.Id("android:id/button1")).Click();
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

    // Adds a habit and opens its detail, whose month opens on today's.
    private void OpenNewHabit(string title)
    {
        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenPage(HabitsPage);
        AddItem(title);

        Row(HabitRows, title)!.Click();
        WaitForElement("#habit-component [data-habits-step-13] button[role='gridcell']");
    }

    // Selects the day in the detail's month and presses the + under it, which asks for the time.
    private void IncreaseOn(IWebElement day)
    {
        RunScript("arguments[0].click();", day);
        WaitForElement("#habit-component button[aria-label='Increase']").Click();
    }

    // Taps the field natively, which opens Android's clock dialog, and picks the time on its dial.
    // The dial's numbers are found by their digits, which do not change with the system language. Leaves the native context active.
    private void PickTime(IWebElement field, string hour, string minute, bool pm)
    {
        TapNatively(field);

        WaitForNativeElement(By.Id("android:id/timePicker"));
        DialNumber(hour).Click();
        DialNumber(minute).Click();
        Driver.FindElement(By.Id(pm ? "android:id/pm_label" : "android:id/am_label")).Click();
        Driver.FindElement(By.Id("android:id/button1")).Click();
    }

    // Checks the field took the picked time, presses OK, and returns the start of each completion the day's time list shows.
    private string[] ConfirmAndReadTheTimeList(string picked)
    {
        SwitchToWebView();
        Assert.That(WaitUntil(() => WaitForElement("#completion-modal-time").GetDomProperty("value") == picked, DefaultTimeout), Is.True,
            $"The field shows {WaitForElement("#completion-modal-time").GetDomProperty("value")}");

        WaitForElement("#completion-modal-ok").Click();
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector("[role='dialog']")).Count == 0, DefaultTimeout), Is.True, "The dialog stayed open");

        WaitForElement("#habit-component input[aria-label='From']");

        return [.. Driver.FindElements(By.CssSelector("#habit-component input[aria-label='From']")).Select(input => input.GetDomProperty("value") ?? "")];
    }

    private string? SelectedText(string select)
    {
        return RunScript("const s = document.querySelector(arguments[0]); return s.options[s.selectedIndex].text;", select) as string;
    }

    private void OpenNewTask(string title)
    {
        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenPage(TasksPage);
        AddItem(title);

        IWebElement? row = Row(TaskRows, title);
        Assert.That(row, Is.Not.Null, $"The task {title} is not in the list");
        row!.Click();
    }

    private IWebElement DialNumber(string number)
    {
        return WaitForNativeElement(MobileBy.AndroidUIAutomator($"new UiSelector().resourceId(\"android:id/radial_picker\").childSelector(new UiSelector().description(\"{number}\"))"));
    }

    // Closes and reopens the task's detail and reads the field again.
    private void AssertTaskField(string input, string expected)
    {
        SwitchToWebView();
        Assert.That(WaitUntil(() => WaitForElement($"[data-tasks-step-12] {input}").GetDomProperty("value") == expected, DefaultTimeout), Is.True,
            $"The field shows {WaitForElement($"[data-tasks-step-12] {input}").GetDomProperty("value")}");

        WaitForElement("[data-tasks-step-10]").Click();
        Row(TaskRows, "task")!.Click();

        Assert.That(WaitForElement($"[data-tasks-step-12] {input}").GetDomProperty("value"), Is.EqualTo(expected), "The task did not keep the value");
    }
}
