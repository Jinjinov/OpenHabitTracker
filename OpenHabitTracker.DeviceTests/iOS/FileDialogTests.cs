namespace OpenHabitTracker.DeviceTests.iOS;

[TestFixture]
public class FileDialogTests : IosTest
{
    protected override IosBuild Build => IosBuild.Debug;

    // Every import format, read through the Files picker.
    [TestCase("Examples/example.json", "oht-example.json", "JSON (.json)")]
    [TestCase("Examples/example.tsv", "oht-example.tsv", "TSV (.tsv)")]
    [TestCase("Examples/example.yaml", "oht-example.yaml", "YAML (.yaml)")]
    [TestCase("Examples/example.md", "oht-example.md", "Markdown (.md)")]
    [TestCase("Importers/takeout.zip", "oht-takeout.zip", "Google Keep (.zip)")]
    [TestCase("Importers/loop-backup.db", "oht-loop-backup.db", "Loop Habit Tracker (.db)")]
    [TestCase("Importers/loop-export.zip", "oht-loop-export.zip", "Loop Habit Tracker (.zip)")]
    [TestCase("Importers/habitnow.hn", "oht-habitnow.hn", "HabitNow (.hn)")]
    [TestCase("Importers/habitica.json", "oht-habitica.json", "Habitica (.json)")]
    [TestCase("Importers/habitify.db", "oht-habitify.db", "Habitify (.db)")]
    public void Import_FilePickedInTheFilesPicker_IsReadAndImported(string fixture, string deviceName, string format)
    {
        PushToOnMyIPhone(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", fixture), deviceName);

        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-database");
        WaitForElement("button:has(i.bi-box-arrow-in-right)").Click();

        Driver.Context = NativeContext;
        PickFromOnMyIPhone(deviceName);

        SwitchToWebView();
        Assert.That(ConfirmImport(), Does.StartWith(format), "The summary names another format");
    }

    // Closing the picker imports nothing and shows no error, and the next pick is read.
    [TestCase(false, TestName = "Import_PickerCancelled_ImportsNothingAndTheNextPickIsRead")]
    [TestCase(true, TestName = "Import_PickerSwipedAway_ImportsNothingAndTheNextPickIsRead")]
    public void Import_PickerClosed_ImportsNothingAndTheNextPickIsRead(bool swipe)
    {
        PushToOnMyIPhone(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "Examples/example.json"), "oht-example.json");

        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-database");
        WaitForElement("button:has(i.bi-box-arrow-in-right)").Click();

        Driver.Context = NativeContext;
        By navigationBar = MobileBy.IosClassChain("**/XCUIElementTypeNavigationBar[`name == 'FullDocumentManagerViewControllerNavigationBar'`]");
        IWebElement bar = WaitForNativeElement(navigationBar);

        if (swipe)
        {
            int x = bar.Location.X + bar.Size.Width / 2;
            int y = bar.Location.Y + 10;
            Driver.ExecuteScript("mobile: dragFromToForDuration", new Dictionary<string, object> { ["duration"] = 0.1, ["fromX"] = x, ["fromY"] = y, ["toX"] = x, ["toY"] = y + 700 });
        }
        else
        {
            WaitForNativeElement(MobileBy.IosClassChain("**/XCUIElementTypeNavigationBar[`name == 'FullDocumentManagerViewControllerNavigationBar'`]/**/XCUIElementTypeButton[`name == 'Cancel'`]")).Click();
        }

        Assert.That(WaitUntil(() => Driver.FindElements(navigationBar).Count == 0, DefaultTimeout), Is.True, "The Files picker did not close");

        SwitchToWebView();
        AssertNoErrorShown();
        Assert.That(Driver.FindElements(By.CssSelector("[data-import-summary]")), Is.Empty, "A cancelled pick was read");

        WaitForElement("button:has(i.bi-box-arrow-in-right)").Click();

        Driver.Context = NativeContext;
        PickFromOnMyIPhone("oht-example.json");

        SwitchToWebView();
        Assert.That(ConfirmImport(), Does.StartWith("JSON (.json)"), "The summary names another format");
    }

    // The theme is read through the Files picker, saved beside the database, and applied again on the next launch.
    [Test]
    public void ImportTheme_FilePickedInTheFilesPicker_IsAppliedAgainAfterARelaunch()
    {
        PushToOnMyIPhone(ThemeFixture, "oht-theme.css");

        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-database");
        WaitForElement("button:has(i.bi-box-arrow-in-right)").Click();

        Driver.Context = NativeContext;
        PickFromOnMyIPhone("oht-theme.css");

        SwitchToWebView();
        AssertNoErrorShown();
        Assert.That(PageBackground(), Is.EqualTo(ThemeFixtureColor), "The imported theme is not applied");

        Driver.Context = NativeContext;
        TerminateApp();
        LaunchApp();
        SwitchToWebView();

        Assert.That(PageBackground(), Is.EqualTo(ThemeFixtureColor), "The theme is not applied after the relaunch");
    }

    // The export goes through the Files save dialog into On My iPhone; the file it writes is read back and checked.
    [Test]
    public void ExportJson_SavedInTheFilesSaveDialog_FileHoldsTheData()
    {
        string folder = OnMyIPhoneOnHost();
        DeleteExports();
        AfterTest(DeleteExports);

        void DeleteExports()
        {
            foreach (string export in Directory.GetFiles(folder, "OpenHabitTracker.*.json"))
                File.Delete(export);
        }

        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        OpenNotesPage();
        AddItem("Exported note");

        // Export JSON
        OpenSidebar("bi-database");
        WaitForElement("[data-data-step-9]").Click();

        // The save dialog's navigation bar ends with its Save button.
        Driver.Context = NativeContext;
        OpenOnMyIPhoneInPicker();
        WaitForNativeElement(MobileBy.IosClassChain("**/XCUIElementTypeNavigationBar[`name == 'FullDocumentManagerViewControllerNavigationBar'`]/**/XCUIElementTypeButton[-1]")).Click();

        string? path = null;
        Assert.That(WaitUntil(() => (path = Directory.GetFiles(folder, "OpenHabitTracker.*.json").FirstOrDefault()) is not null, DefaultTimeout), Is.True, $"Nothing was written to {folder}");

        string json = File.ReadAllText(path!);

        Assert.That(json, Does.Contain("Exported note"), "The exported file does not hold the note");
    }
}
