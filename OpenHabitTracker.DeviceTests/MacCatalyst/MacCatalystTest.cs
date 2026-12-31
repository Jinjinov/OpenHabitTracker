using OpenQA.Selenium.Appium.Mac;

namespace OpenHabitTracker.DeviceTests.MacCatalyst;

// Prerequisites: Scripts/start-appium.ps1 is running and Scripts/install-apple-builds.ps1 has built maccatalyst/debug.
// The Debug build, because the Release bundle is signed for the App Store and cannot launch on this Mac.
// Mac2 has no web context for WKWebView, so the page is reachable only through the accessibility tree.
// One Appium session for all fixtures (MacSession), started on no app; each test resets the app's data (ResetApp, then LaunchApp),
// and leaves the app closed and without data.
// The fixtures drive the live desktop, clicks and keys included, so the Mac is not used while they run.
[Category("MacCatalyst")]
public abstract class MacCatalystTest : DeviceTest<MacDriver>
{
    // The test build's own bundle id: an everyday install of net.openhabittracker is never touched.
    public const string BundleId = "net.openhabittracker.uitest.debug";

    // Launched by its path, because a build of the same bundle id also sits in the work folder's bin.
    protected static readonly string BuildUnderTest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenHabitTracker.DeviceTests", "maccatalyst", "debug", "OpenHT.app");

    // The sandbox container's Library, where the app keeps OpenHT.db, Window.yaml, Error.log and CustomTheme.css.
    protected static readonly string AppLibrary = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Containers", BundleId, "Data", "Library");

    // A first launch runs every migration before the page renders.
    protected static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(3);

    // The window UIKit gives the app's scene; its identifier is not localized.
    protected static readonly By SceneWindow = MobileBy.AccessibilityId("SceneWindow");

    [OneTimeSetUp]
    public void UseSharedSession()
    {
        Assert.That(Directory.Exists(BuildUnderTest), Is.True, $"{BuildUnderTest} is missing; build it with Scripts/install-apple-builds.ps1");
        BuildRecord.AssertCurrent(Path.GetDirectoryName(BuildUnderTest)!, "OpenHabitTracker.Blazor.Maui", "install-apple-builds.ps1");

        Driver = MacSession.Driver;
    }

    // The new session replaces the shared one, so the fixtures after this one use it too.
    [SetUp]
    public void UseLiveSharedSession()
    {
        UseLiveSession(() => AppState(), () =>
        {
            MacSession.StartSession();
            Driver = MacSession.Driver;
        });
    }

    [TearDown]
    public void SaveArtifactsAndCleanUp()
    {
        // Without a session the test never started, and the app cannot be closed.
        if (Driver is null)
            return;

        try
        {
            SaveArtifactsOnFailure();
        }
        finally
        {
            try
            {
                RunCleanups();
            }
            finally
            {
                ResetApp();
            }
        }
    }

    private void SaveArtifactsOnFailure()
    {
        if (TestContext.CurrentContext.Result.Outcome.Status != NUnit.Framework.Interfaces.TestStatus.Failed)
            return;

        string folder = NewArtifactFolder();

        try
        {
            Driver.GetScreenshot().SaveAsFile(Path.Combine(folder, "screen.png"));
            File.WriteAllText(Path.Combine(folder, "native.xml"), Driver.PageSource);

            string errorLog = Path.Combine(AppLibrary, "Error.log");
            if (File.Exists(errorLog))
                File.Copy(errorLog, Path.Combine(folder, "Error.log"), overwrite: true);
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(folder, "artifact-error.txt"), exception.ToString());
        }

        TestContext.Out.WriteLine($"Artifacts: {folder}");
    }

    // A first launch: the app's own files, the preferences, and the window state macOS saves for it, all gone.
    // Only the app's files are deleted, never the container itself, which macOS keeps its own metadata in.
    protected void ResetApp()
    {
        TerminateApp();

        foreach (string file in new[] { "OpenHT.db", "OpenHT.db-wal", "OpenHT.db-shm", "Window.yaml", "Error.log", "CustomTheme.css" })
            File.Delete(Path.Combine(AppLibrary, file));

        string savedState = Path.Combine(AppLibrary, "Saved Application State", $"{BundleId}~iosmac.savedState");
        if (Directory.Exists(savedState))
            Directory.Delete(savedState, recursive: true);

        string preferences = Path.Combine(AppLibrary, "Preferences", $"{BundleId}.plist");
        File.Delete(preferences);
    }

    protected void LaunchApp()
    {
        LaunchedAt = DateTime.Now;

        Driver.ExecuteScript("macos: launchApp", new Dictionary<string, object> { ["path"] = BuildUnderTest });

        Assert.That(WaitUntil(() => AppState() == 4, TimeSpan.FromSeconds(45)), Is.True, $"{BundleId} did not come to the foreground");
    }

    protected DateTime LaunchedAt { get; private set; }

    // queryAppState: 1 is not running, 4 running in the foreground.
    protected int AppState()
    {
        return Convert.ToInt32(Driver.ExecuteScript("macos: queryAppState", new Dictionary<string, object> { ["bundleId"] = BundleId }));
    }

    // Whether macOS shows the app in front, asked from macOS itself: queryAppState can keep its old answer
    // when something other than the session, like a click on a notification, brings the app to the front.
    protected static bool IsInFront()
    {
        return LsAppInfo("info", "-only", "bundleid", LsAppInfo("front").Trim()).Contains($"\"{BundleId}\"");
    }

    private static string LsAppInfo(params string[] options)
    {
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("lsappinfo", options) { RedirectStandardOutput = true })!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return output;
    }

    protected void TerminateApp()
    {
        Driver.ExecuteScript("macos: terminateApp", new Dictionary<string, object> { ["bundleId"] = BundleId });
    }

    // The app's crash report since its last launch, or null.
    protected string? AppCrash()
    {
        return AppleCrashReports.Newest(BundleId, LaunchedAt);
    }

    protected System.Drawing.Rectangle WindowFrame()
    {
        WaitForNativeElement(SceneWindow);

        return Driver.FindElement(SceneWindow).Rect;
    }

    // The color at the middle of the app's window, from a screenshot of the window.
    // .NET has no portable PNG decoder, so sips, which ships with macOS, turns the screenshot into a BMP first.
    protected (int Red, int Green, int Blue) WindowMiddlePixel()
    {
        string png = Path.Combine(Path.GetTempPath(), $"oht-window-{Guid.NewGuid():N}.png");
        string bmp = Path.ChangeExtension(png, ".bmp");

        try
        {
            ((ITakesScreenshot)WaitForNativeElement(SceneWindow)).GetScreenshot().SaveAsFile(png);

            using (System.Diagnostics.Process sips = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sips", ["-s", "format", "bmp", png, "--out", bmp]) { UseShellExecute = false, RedirectStandardOutput = true })!)
            {
                sips.StandardOutput.ReadToEnd();
                sips.WaitForExit();

                Assert.That(sips.ExitCode, Is.Zero, "sips did not turn the screenshot into a BMP");
            }

            byte[] bytes = File.ReadAllBytes(bmp);

            // A BMP header gives where the pixels start, the size, and the bits per pixel; its rows are padded to 4 bytes,
            // run bottom up when the height is positive, and hold each pixel as blue, green, red.
            int start = BitConverter.ToInt32(bytes, 10);
            int width = BitConverter.ToInt32(bytes, 18);
            int height = BitConverter.ToInt32(bytes, 22);
            int bitsPerPixel = BitConverter.ToInt16(bytes, 28);

            int rows = Math.Abs(height);
            int row = height > 0 ? rows - 1 - rows / 2 : rows / 2;
            int stride = (width * bitsPerPixel + 31) / 32 * 4;
            int pixel = start + row * stride + width / 2 * (bitsPerPixel / 8);

            return (bytes[pixel + 2], bytes[pixel + 1], bytes[pixel]);
        }
        finally
        {
            File.Delete(png);
            File.Delete(bmp);
        }
    }

    // Drags with the mouse, in screen points.
    protected void Drag(int startX, int startY, int endX, int endY)
    {
        Driver.ExecuteScript("macos: clickAndDrag", new Dictionary<string, object>
        {
            ["startX"] = startX,
            ["startY"] = startY,
            ["endX"] = endX,
            ["endY"] = endY,
            ["duration"] = 0.5
        });
    }

    // The page's elements, found by their element type and English label.
    protected static By Labelled(int elementType, string label)
    {
        return MobileBy.IosNSPredicate($"elementType == {elementType} AND label == '{label}'");
    }

    protected const int ButtonType = 9;
    protected const int StaticTextType = 48;
    protected const int TextFieldType = 49;
    protected const int SwitchType = 40;
    protected const int PopUpButtonType = 14;
    protected const int LinkType = 42;
    protected const int MenuItemType = 54;

    // Opens a sidebar from the menu. The entries are static texts carrying the entry's name as their label;
    // the welcome note's markdown carries the same words as values.
    protected void OpenMenuEntry(string entry)
    {
        WaitForNativeElement(Labelled(ButtonType, "Toggle menu")).Click();
        WaitForNativeElement(Labelled(StaticTextType, entry)).Click();
        WaitForNativeElement(MobileBy.IosNSPredicate($"label == '{entry}, region'"));
    }

    // XCTest does not scroll an element into view before clicking it, and a click outside the window does nothing,
    // so the sidebar region is scrolled until the element lies inside the window.
    protected IWebElement ScrollIntoWindow(string region, By locator)
    {
        IWebElement scroller = WaitForNativeElement(MobileBy.IosNSPredicate($"label == '{region}'"));
        IWebElement element = WaitForNativeElement(locator);
        System.Drawing.Rectangle window = WindowFrame();

        for (int i = 0; i < 20; i++)
        {
            System.Drawing.Rectangle frame = Driver.FindElement(locator).Rect;

            if (frame.Top >= window.Top + 40 && frame.Bottom <= window.Bottom)
                return element;

            Driver.ExecuteScript("macos: scroll", new Dictionary<string, object>
            {
                ["elementId"] = ((AppiumElement)scroller).Id,
                ["deltaX"] = 0,
                ["deltaY"] = frame.Top < window.Top + 40 ? 300 : -300
            });
        }

        Assert.Fail($"{locator} could not be scrolled into the window");
        return element;
    }

    protected void CloseSidebar(string region)
    {
        ScrollIntoWindow(region, Labelled(ButtonType, "Close sidebar")).Click();
        Assert.That(WaitUntil(() => Driver.FindElements(MobileBy.IosNSPredicate($"label == '{region}'")).Count == 0, DefaultTimeout), Is.True, $"{region} did not close");
    }
}
