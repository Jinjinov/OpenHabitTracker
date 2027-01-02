namespace OpenHabitTracker.DeviceTests.iOS;

[TestFixture]
public class KeyboardTests : IosTest
{
    protected override IosBuild Build => IosBuild.Debug;

    private const string NoteTitle = "Keyboard note";

    // The page runs under the home indicator, with the bottom SafeAreaEdges None, and WKWebView makes room for the keyboard itself
    // by shrinking the visible part of the page and scrolling it, not by resizing the WebView.
    // What the user needs is the end of a long note, with the buttons below it, scrolled above the keyboard.
    // Landscape is the layout where the page gets its wide columns.
    [TestCase(ScreenOrientation.Portrait, TestName = "FocusedTextarea_LongNote_PageEndsAboveTheKeyboard_Portrait")]
    [TestCase(ScreenOrientation.Landscape, TestName = "FocusedTextarea_LongNote_PageEndsAboveTheKeyboard_Landscape")]
    public void FocusedTextarea_LongNote_PageEndsAboveTheKeyboard(ScreenOrientation orientation)
    {

        // The home screen of an iPhone does not turn to landscape, so the app is turned once it is in the foreground.
        ReinstallApp();
        LaunchApp();
        Rotate(orientation);

        SwitchToWebView();
        AddLongNoteAndOpenIt(NoteTitle);

        int keyboardTop = FocusLongNoteTextarea();

        SwitchToWebView();
        Assert.That(ScrollToEndAndMeasureBottom("[data-notes-step-7]"), Is.LessThanOrEqualTo(keyboardTop), "Scrolled to the end, the Close button is still under the keyboard");
    }

    private const string NewTitle = "input[aria-required='true']";
    private const string Content = "[data-notes-step-8] textarea";

    // The title of a new note binds on input, so the page handles every change while it is typed.
    // A value set from script raises one input event and no key events, so only the soft keyboard goes this way.
    [Test]
    public void TypedOnTheSoftKeyboard_NewNoteTitle_KeepsTheTextAndTheCaret()
    {
        ReinstallApp();
        LaunchApp();

        SwitchToWebView();
        OpenNotesPage();
        WaitForElement("button.btn-plain.input-group").Click();

        OpenKeyboard(NewTitle);
        Type("hat");
        AssertTyped(NewTitle, "Hat", 3);

        // A page that writes the value back moves the caret to the end, which shows only while it is not there already.
        PutCaret(NewTitle, 1);
        Type("e");
        AssertTyped(NewTitle, "Heat", 2);

        WaitForElement("button:has(i.bi-floppy)").Click();
        WaitForNoElement("button:has(i.bi-floppy)");

        RestartOnNotesPage();
        Assert.That(Row(NoteRows, "Heat"), Is.Not.Null, "The typed title was not stored");
    }

    // The content of a note saves when the field loses the focus, and its own script handles the keys and the height meanwhile.
    [Test]
    public void TypedOnTheSoftKeyboard_NoteContent_KeepsTheTextAndTheCaret()
    {
        ReinstallApp();
        LaunchApp();

        SwitchToWebView();
        OpenNotesPage();
        AddItem(NoteTitle);
        Row(NoteRows, NoteTitle)!.Click();

        OpenKeyboard(Content);
        Type("day\nhat");
        AssertTyped(Content, "Day\nHat", 7);

        PutCaret(Content, 5);
        Type("e");
        AssertTyped(Content, "Day\nHeat", 6);

        WaitForElement("[data-notes-step-7]").Click();
        WaitForNoElement("#note-component");

        RestartOnNotesPage();
        Row(NoteRows, NoteTitle)!.Click();
        Assert.That(ValueOf(WaitForElement(Content)), Is.EqualTo("Day\nHeat"), "The typed content was not stored");
    }

    // Web context only: taps the field as a finger would, which is what opens the keyboard. The page's rectangles are in points from the WebView's top.
    private void OpenKeyboard(string cssSelector)
    {
        Dictionary<string, object> box = (Dictionary<string, object>)RunScript("""
            arguments[0].scrollIntoView({ block: 'center' });
            const r = arguments[0].getBoundingClientRect();
            return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
            """, WaitForElement(cssSelector))!;

        System.Drawing.Rectangle webView = WebViewFrame();

        Driver.Context = NativeContext;
        Driver.ExecuteScript("mobile: tap", new Dictionary<string, object>
        {
            ["x"] = webView.Left + Convert.ToDouble(box["x"]),
            ["y"] = webView.Top + Convert.ToDouble(box["y"])
        });

        Assert.That(WaitUntil(() => Driver.ExecuteScript("mobile: isKeyboardShown") is true, DefaultTimeout), Is.True, "The soft keyboard did not open");

        SwitchToWebView();
    }

    // Web context only: taps the keys of the soft keyboard one by one. They are named after what they type,
    // in upper case while the keyboard capitalizes the next letter.
    private void Type(string text)
    {
        Driver.Context = NativeContext;

        foreach (char character in text)
        {
            string key = character == '\n' ? "name ==[c] 'return'" : $"type == 'XCUIElementTypeKey' AND name ==[c] '{character}'";
            WaitForNativeElement(MobileBy.IosClassChain($"**/XCUIElementTypeKeyboard/**/XCUIElementTypeAny[`{key}`]")).Click();
        }

        SwitchToWebView();
    }

    // Web context only: the next start of the app reads what the database holds.
    private void RestartOnNotesPage()
    {
        Driver.Context = NativeContext;
        TerminateApp();
        LaunchApp();
        SwitchToWebView();
        OpenNotesPage();
    }

    // Taps the long note's textarea natively, as a finger would, which is what opens the soft keyboard; focusing from script does not.
    // Returns the top of what the keyboard covers, in points: the form toolbar WKWebView shows above the keyboard on a phone.
    // The keyboard's own frame is no measure, because XCTest reports it unrotated in landscape.
    // Leaves the native context active.
    private int FocusLongNoteTextarea()
    {
        // The accessibility tree takes a moment to carry the new content, so the native lookup waits for it.
        Driver.Context = NativeContext;
        WaitForNativeElement(MobileBy.IosNSPredicate("type == 'XCUIElementTypeTextView' AND value BEGINSWITH 'Line 01'")).Click();

        Assert.That(WaitUntil(() => Driver.ExecuteScript("mobile: isKeyboardShown") is true, DefaultTimeout), Is.True, "The soft keyboard did not open");

        // The toolbar slides in with the keyboard, so its frame is read once it stops moving.
        int? top = null;
        WaitUntil(() =>
        {
            int? previous = top;
            top = Driver.FindElements(MobileBy.IosClassChain("**/XCUIElementTypeToolbar")).Select(toolbar => (int?)toolbar.Rect.Top).FirstOrDefault();
            return top is not null && top == previous;
        }, DefaultTimeout);

        Assert.That(top, Is.Not.Null, "The keyboard's form toolbar is not in the accessibility tree");

        return top!.Value;
    }
}
