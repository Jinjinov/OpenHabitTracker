namespace OpenHabitTracker.DeviceTests.Windows;

// The MSIX opens files through WinRT's picker, which no test drives, so the theme is put where the app keeps it.
[TestFixture]
public class CustomThemeTests() : WindowsTest(WindowsHost.Msix)
{
    [Test]
    public void CustomTheme_InTheDataFolderAndPicked_IsApplied()
    {
        ClearData();
        AfterTest(() => File.Delete(Path.Combine(DataFolder, "CustomTheme.css")));

        // The first start creates the database and its settings.
        StartApp();
        SwitchToWebView();
        CloseApp();

        File.Copy(ThemeFixture, Path.Combine(DataFolder, "CustomTheme.css"));
        PickCustomThemeInDatabase(Path.Combine(DataFolder, "OpenHT.db"));

        StartApp();
        SwitchToWebView();

        Assert.That(PageBackground(), Is.EqualTo(ThemeFixtureColor), "The theme in the data folder is not applied");
    }
}
