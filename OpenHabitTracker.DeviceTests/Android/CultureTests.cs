namespace OpenHabitTracker.DeviceTests.Android;

[TestFixture]
public class CultureTests : AndroidTest
{
    // The keys of the app's languages.
    private static readonly string[] Languages = ["cs", "da", "de", "en", "es", "fi", "fr", "hr", "it", "ja", "ko", "nl", "no", "pl", "pt", "sk", "sl", "sr", "sv", "zh"];

    // Each language, with the device's locale for the app set to it as well: on Android, culture data comes from the OS,
    // and the dev machine, where every other test runs, always has all of it.
    // Every page renders its dates, numbers and statistics with the examples loaded.
    [TestCaseSource(nameof(Languages))]
    public void Language_AppAndDeviceLocale_EveryPageRendersWithoutErrors(string language)
    {
        RestoreAfterTest(() => Shell("cmd", "locale", "set-app-locales", AppPackage, "--locales", "en"));

        ClearApp();
        Shell("cmd", "locale", "set-app-locales", AppPackage, "--locales", language == "sr" ? "sr-Latn" : language);

        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-database");
        WaitForElement("[data-data-step-1]").Click();
        WaitForElement("#closeSidebar").Click();

        OpenSidebar("bi-gear");
        IWebElement select = WaitForElement("[data-settings-step-20] select");
        RunScript("arguments[0].value = arguments[1]; arguments[0].dispatchEvent(new Event('change', { bubbles: true }));", select, language);
        WaitForElement("#closeSidebar").Click();

        // The page carries the culture's name, which for Serbian names the Latin script.
        string pageLanguage = language == "sr" ? "sr-Latn" : language;
        Assert.That(WaitUntil(() => RunScript("return document.documentElement.lang;") as string == pageLanguage, DefaultTimeout), Is.True,
            $"The page language is {RunScript("return document.documentElement.lang;")}");

        foreach ((string page, string[] lists) in new[] { (HomePage, new[] { NoteRows, TaskRows, HabitRows }), (NotesPage, [NoteRows]), (TasksPage, [TaskRows]), (HabitsPage, [HabitRows]) })
        {
            OpenPage(page);

            // The rows, which carry the dates and the numbers, render after the page's data has loaded.
            WaitUntil(() => IsErrorShown() || lists.All(rows => Driver.FindElements(By.CssSelector(rows)).Count > 0), DefaultTimeout);
            AssertNoErrorShown();

            foreach (string rows in lists)
                WaitForElement(rows);
        }
    }

    // A month cell of the small calendar shows the month's short name from the culture data the packaged app has:
    // missing data would show the English name, or the invariant culture's.
    [TestCase("ja")]
    [TestCase("sl")]
    public void Language_TheMonthCellsOfTheSmallCalendar_AreInTheLanguage(string language)
    {
        RestoreAfterTest(() => Shell("cmd", "locale", "set-app-locales", AppPackage, "--locales", "en"));

        ClearApp();
        Shell("cmd", "locale", "set-app-locales", AppPackage, "--locales", language);

        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-gear");
        WaitForElement("label[for='ShowSmallCalendarInRepeatPeriod']").Click();
        IWebElement select = WaitForElement("[data-settings-step-20] select");
        RunScript("arguments[0].value = arguments[1]; arguments[0].dispatchEvent(new Event('change', { bubbles: true }));", select, language);
        WaitForElement("#closeSidebar").Click();

        OpenPage(HabitsPage);
        AddItem("Monthly habit");
        Row(HabitRows, "Monthly habit")!.Click();
        SetChangedValue(WaitForElement("#habit-component [data-habits-step-15] select"), "Month");
        WaitForElement("[data-habits-step-11]").Click();

        // The strip ends on the current month.
        string expected = DateTime.Today.ToString("MMM", System.Globalization.CultureInfo.GetCultureInfo(language));
        string? LastLabel() => RunScript("""
            const cells = document.querySelectorAll("[data-habits-step-6] button[role='gridcell']");
            return cells.length ? cells[cells.length - 1].firstElementChild.textContent.trim() : null;
            """) as string;

        Assert.That(WaitUntil(() => LastLabel() == expected, DefaultTimeout), Is.True, $"The current month reads {LastLabel()}, not {expected}");
    }
}
