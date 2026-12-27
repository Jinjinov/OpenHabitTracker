namespace OpenHabitTracker.DeviceTests.Android;

[TestFixture]
public class FileDialogTests : AndroidTest
{
    // Every import format, read through the system picker in the Release build, where trimming and AOT apply;
    // the unit tests read the same files untrimmed.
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
    public void Import_FilePickedInTheSystemPicker_IsReadAndImported(string fixture, string deviceName, string format)
    {
        PushToDownloads(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", fixture), deviceName);

        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-database");
        WaitForElement("button:has(i.bi-box-arrow-in-right)").Click();

        Driver.Context = NativeContext;
        PickFromDownloads(deviceName);

        SwitchToWebView();
        Assert.That(ConfirmImport(), Does.StartWith(format), "The summary names another format");
    }

    // The theme is read through the system picker, saved beside the database, and applied again on the next launch.
    [Test]
    public void ImportTheme_FilePickedInTheSystemPicker_IsAppliedAgainAfterARelaunch()
    {
        PushToDownloads(ThemeFixture, "oht-theme.css");

        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenSidebar("bi-database");
        WaitForElement("button:has(i.bi-box-arrow-in-right)").Click();

        Driver.Context = NativeContext;
        PickFromDownloads("oht-theme.css");

        SwitchToWebView();
        AssertNoErrorShown();
        Assert.That(PageBackground(), Is.EqualTo(ThemeFixtureColor), "The imported theme is not applied");

        Driver.Context = NativeContext;
        TerminateApp();
        LaunchApp();
        SwitchToWebView();

        Assert.That(PageBackground(), Is.EqualTo(ThemeFixtureColor), "The theme is not applied after the relaunch");
    }

    // The export goes through the system's create-document dialog; the file it writes is pulled back and checked.
    [Test]
    public void ExportJson_SavedInTheSystemSaveDialog_FileHoldsTheData()
    {
        ClearApp();
        LaunchApp();
        SwitchToWebView();

        OpenNotesPage();
        AddItem("Exported note");

        // Export JSON
        OpenSidebar("bi-database");
        WaitForElement("[data-data-step-9]").Click();

        Driver.Context = NativeContext;
        WaitForNativeElement(By.Id("com.google.android.documentsui:id/container_save"));
        OpenDownloadsInDocumentsUi();

        string fileName = Driver.FindElement(MobileBy.AndroidUIAutomator("new UiSelector().resourceId(\"com.google.android.documentsui:id/container_save\").childSelector(new UiSelector().resourceId(\"android:id/title\"))")).Text;
        Assert.That(fileName, Does.StartWith("OpenHabitTracker.").And.EndWith(".json"));

        string path = $"/sdcard/Download/{fileName}";
        AfterTest(() => Shell("rm", "-f", path));

        Driver.FindElement(By.Id("android:id/button1")).Click();
        Assert.That(WaitUntil(() => Shell("ls", "/sdcard/Download").Contains(fileName), DefaultTimeout), Is.True, $"{path} was not written");

        string json = System.Text.Encoding.UTF8.GetString(Driver.PullFile(path));

        Assert.That(json, Does.Contain("Exported note"), "The exported file does not hold the note");
    }
}
