namespace OpenHabitTracker.DeviceTests.MacCatalyst;

[TestFixture]
public class CustomThemeTests : MacCatalystTest
{
    // No test drives the document picker here, so the theme is put where the app keeps it.
    // The page is reachable only through the accessibility tree, so the theme's color is read from the window's pixels,
    // with room for the display's color profile.
    [Test]
    public void CustomTheme_InTheLibraryAndPicked_IsApplied()
    {
        ResetApp();

        // The first launch creates the database and its settings.
        LaunchApp();
        WaitForNativeElement(Labelled(ButtonType, "Toggle menu"), StartupTimeout);
        TerminateApp();
        Assert.That(WaitUntil(() => AppState() == 1, DefaultTimeout), Is.True, "The app did not quit");

        File.Copy(ThemeFixture, Path.Combine(AppLibrary, "CustomTheme.css"));
        PickCustomThemeInDatabase(Path.Combine(AppLibrary, "OpenHT.db"));

        LaunchApp();
        WaitForNativeElement(Labelled(ButtonType, "Toggle menu"), StartupTimeout);

        (int Red, int Green, int Blue) pixel = default;
        bool themed = WaitUntil(() => (pixel = WindowMiddlePixel()) is { Red: > 230, Green: < 25, Blue: > 230 }, DefaultTimeout);

        Assert.That(themed, Is.True, $"The middle of the window is {pixel}, not the theme's color");
    }
}
