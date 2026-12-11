using OpenQA.Selenium.Interactions;

namespace OpenHabitTracker.DeviceTests.iOS;

// A tap on the status bar scrolls the page to the top. The page scrolls inside one of its own elements,
// which iOS never scrolls on that tap, so the app scrolls it itself.
public abstract class StatusBarTest : IosTest
{
    protected override IosBuild Build => IosBuild.Debug;

    // Native tap on the status bar, on its left half, away from the Dynamic Island.
    // The page starts below the status bar, so the status bar is the strip above the WebView. Keeps the current context.
    protected void TapStatusBar()
    {
        System.Drawing.Rectangle webView = WebViewFrame();

        Assert.That(webView.Top, Is.GreaterThan(0), "The page starts at the top of the screen, so there is no status bar above it");

        string previous = Driver.Context;
        Driver.Context = NativeContext;

        Driver.ExecuteScript("mobile: tap", new Dictionary<string, object>
        {
            ["x"] = webView.Left + webView.Width / 4.0,
            ["y"] = webView.Top / 2.0
        });

        Driver.Context = previous;
    }

    // Web context only: scrolls the element to its end and returns how far it scrolled.
    protected double ScrollToEnd(string cssSelector)
    {
        return Convert.ToDouble(RunScript("""
            const element = document.querySelector(arguments[0]);
            element.scrollTop = element.scrollHeight;
            return element.scrollTop;
            """, cssSelector));
    }

    // Web context only.
    protected double ScrollTop(string cssSelector)
    {
        return Convert.ToDouble(RunScript("return document.querySelector(arguments[0]).scrollTop;", cssSelector));
    }

    // Web context only: waits for the scroll to the top, which is animated.
    protected bool WaitForTop(string cssSelector)
    {
        return WaitUntil(() => ScrollTop(cssSelector) == 0, DefaultTimeout);
    }
}

// Narrower than 768 px the whole page scrolls inside .parent-row.
[TestFixture]
public class StatusBarTests : StatusBarTest
{
    private const string Page = ".parent-row";

    // A long note, rendered in the list, makes the notes page taller than the screen.
    private void OpenNotesPageTallerThanTheScreen()
    {
        Rotate(ScreenOrientation.Portrait);

        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        AddLongNoteAndOpenIt("Long list note");
        WaitForElement("[data-notes-step-7]").Click();
    }

    [Test]
    public void StatusBarTap_ScrollsThePageToTheTop()
    {
        OpenNotesPageTallerThanTheScreen();

        Assert.That(ScrollToEnd(Page), Is.GreaterThan(0), "The notes page is not taller than the screen");

        TapStatusBar();

        Assert.That(WaitForTop(Page), Is.True, $"The page stayed scrolled at {ScrollTop(Page)}");
    }

    // The scroll view that takes the tap must still take it after the first one.
    [Test]
    public void SecondStatusBarTap_ScrollsThePageToTheTopAgain()
    {
        OpenNotesPageTallerThanTheScreen();

        ScrollToEnd(Page);
        TapStatusBar();
        Assert.That(WaitForTop(Page), Is.True, $"The first tap left the page scrolled at {ScrollTop(Page)}");

        Assert.That(ScrollToEnd(Page), Is.GreaterThan(0), "The page did not scroll down again");

        TapStatusBar();

        Assert.That(WaitForTop(Page), Is.True, $"The second tap left the page scrolled at {ScrollTop(Page)}");
    }

    // The scroll view that takes the status bar tap lies behind the page, so a finger still scrolls the page.
    [Test]
    public void Swipe_ScrollsThePage()
    {
        OpenNotesPageTallerThanTheScreen();

        // Closing the detail leaves the page scrolled where the detail was.
        RunScript("document.querySelector(arguments[0]).scrollTop = 0;", Page);
        Assert.That(ScrollTop(Page), Is.EqualTo(0), "The page did not scroll to the top");

        System.Drawing.Rectangle webView = WebViewFrame();
        int x = webView.Left + webView.Width / 2;

        Driver.Context = NativeContext;

        PointerInputDevice finger = new(PointerKind.Touch);
        ActionSequence swipe = new(finger);

        swipe.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, x, webView.Top + webView.Height * 3 / 4, TimeSpan.Zero));
        swipe.AddAction(finger.CreatePointerDown(MouseButton.Left));
        swipe.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, x, webView.Top + webView.Height / 4, TimeSpan.FromMilliseconds(800)));
        swipe.AddAction(finger.CreatePointerUp(MouseButton.Left));

        Driver.PerformActions([swipe]);

        SwitchToWebView();

        Assert.That(WaitUntil(() => ScrollTop(Page) > 0, DefaultTimeout), Is.True, "The swipe did not scroll the page");
    }
}

// From 768 px wide the columns scroll on their own; the tap carries no position, so it scrolls every column.
[TestFixture]
public class IpadStatusBarTests : StatusBarTest
{
    // 820 points wide in portrait.
    protected override string DeviceName => "iPad Air 11-inch (M4)";

    private const string ListColumn = ".child-column:has([data-notes-step-2])";

    private const string DetailColumn = ".child-column:has([data-notes-step-8])";

    [Test]
    public void StatusBarTap_ScrollsEveryColumnToTheTop()
    {
        Rotate(ScreenOrientation.Portrait);

        ReinstallApp();
        LaunchApp();
        SwitchToWebView();

        // The long note makes both the list, which renders it, and the detail taller than the screen.
        AddLongNoteAndOpenIt("Long list note");

        Assert.That(RunScript("return getComputedStyle(document.querySelector('.parent-row')).overflowY;"), Is.EqualTo("hidden"), "The page scrolls as a whole, not in columns");

        Assert.Multiple(() =>
        {
            Assert.That(ScrollToEnd(ListColumn), Is.GreaterThan(0), "The list column is not taller than the screen");
            Assert.That(ScrollToEnd(DetailColumn), Is.GreaterThan(0), "The detail column is not taller than the screen");
        });

        TapStatusBar();

        Assert.Multiple(() =>
        {
            Assert.That(WaitForTop(ListColumn), Is.True, $"The list column stayed scrolled at {ScrollTop(ListColumn)}");
            Assert.That(WaitForTop(DetailColumn), Is.True, $"The detail column stayed scrolled at {ScrollTop(DetailColumn)}");
        });
    }
}
