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
