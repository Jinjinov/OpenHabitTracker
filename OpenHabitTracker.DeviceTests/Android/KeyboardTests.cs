namespace OpenHabitTracker.DeviceTests.Android;

[TestFixture]
public class KeyboardTests : AndroidTest
{
    private const string NoteTitle = "Keyboard note";

    // Since .NET 10, MAUI draws Android edge-to-edge and makes room for the keyboard only on an edge whose
    // SafeAreaEdges includes SoftInput. Without it the WebView keeps its full height with the keyboard open,
    // and the end of a long note, with the buttons below it, cannot be scrolled above the keyboard.
    // Landscape is the layout where the navigation bar moves to the side and the page gets its wide columns.
    [TestCase(0, TestName = "FocusedTextarea_LongNote_PageEndsAboveTheKeyboard_Portrait")]
    [TestCase(1, TestName = "FocusedTextarea_LongNote_PageEndsAboveTheKeyboard_Landscape")]
    public void FocusedTextarea_LongNote_PageEndsAboveTheKeyboard(int rotation)
    {
        Rotate(rotation);

        ClearApp();
        LaunchApp();

        SwitchToWebView();
        AddLongNoteAndOpenIt(NoteTitle);

        int keyboardTop = FocusLongNoteTextarea();

        // The window shrinks after the keyboard's animation, so the frame is polled rather than read once.
        WaitUntil(() => WebViewFrame().Bottom <= keyboardTop, TimeSpan.FromSeconds(10));

        Assert.That(WebViewFrame().Bottom, Is.LessThanOrEqualTo(keyboardTop), "The WebView still runs under the keyboard");

        // What the user sees: scrolled to the end, the Close button below the note sits above the keyboard.
        Assert.That(ScrollToEndAndMeasureBottom("[data-notes-step-7]"), Is.LessThanOrEqualTo(keyboardTop), "Scrolled to the end, the Close button is still under the keyboard");
    }

    private const string NewTitle = "input[aria-required='true']";
    private const string Content = "[data-notes-step-8] textarea";

    // The title of a new note binds on input, so the page handles every letter and every suggestion while the keyboard goes on typing.
    // Only the soft keyboard goes this way: a value set from script raises one input event, and Chromedriver's typing arrives as hardware keys.
    [Test]
    public void TypedOnTheSoftKeyboard_NewNoteTitle_KeepsTheTextAndTheCaret()
    {
        ClearApp();
        LaunchApp();

        SwitchToWebView();
        OpenNotesPage();
        WaitForElement("button.btn-plain.input-group").Click();

        OpenKeyboard(NewTitle);
        Type("hel");
        AssertTyped(NewTitle, "Hel", 3);

        // A suggestion completes the word and adds a space.
        TapSuggestion("Hello");
        AssertTyped(NewTitle, "Hello ", 6);

        Type("hat");
        AssertTyped(NewTitle, "Hello hat", 9);

        // A page that writes the value back moves the caret to the end, which shows only while it is not there already.
        PutCaret(NewTitle, 7);
        Type("e");
        AssertTyped(NewTitle, "Hello heat", 8);

        WaitForElement("button:has(i.bi-floppy)").Click();
        WaitForNoElement("button:has(i.bi-floppy)");

        RestartOnNotesPage();
        Assert.That(Row(NoteRows, "Hello heat"), Is.Not.Null, "The typed title was not stored");
    }

    // The content of a note saves when the field loses the focus, and its own script handles the keys and the height meanwhile.
    [Test]
    public void TypedOnTheSoftKeyboard_NoteContent_KeepsTheTextAndTheCaret()
    {
        ClearApp();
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

    // Web context only: taps the field as a finger would, which is what opens the keyboard.
    private void OpenKeyboard(string cssSelector)
    {
        TapNatively(WaitForElement(cssSelector));
        Assert.That(WaitUntil(IsKeyboardShown, DefaultTimeout), Is.True, "The soft keyboard did not open");

        // The keyboard is a window of its own, which Appium searches only with this setting, and only by XPath, not by UiSelector.
        Driver.SetSetting("enableMultiWindows", true);
        AfterTest(() => Driver.SetSetting("enableMultiWindows", false));

        Driver.Context = WebViewContext;
    }

    // Web context only: taps the keys of the soft keyboard one by one. They are named after what they type,
    // in upper case while the keyboard capitalizes the next letter.
    private void Type(string text)
    {
        Driver.Context = NativeContext;

        foreach (char character in text)
        {
            string key = character == '\n' ? "@content-desc='Enter'" : $"@content-desc='{character}' or @content-desc='{char.ToUpperInvariant(character)}'";
            WaitForNativeElement(By.XPath($"//*[contains(@resource-id, ':id/key_pos_') and ({key})]")).Click();
        }

        Driver.Context = WebViewContext;
    }

    // Web context only: taps a word in the row of suggestions above the keys.
    private void TapSuggestion(string word)
    {
        Driver.Context = NativeContext;
        WaitForNativeElement(By.XPath($"//*[contains(@package, 'inputmethod') and @content-desc='{word}' and @clickable='true']")).Click();
        Driver.Context = WebViewContext;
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
}
