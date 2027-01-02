using OpenQA.Selenium.Support.UI;

namespace OpenHabitTracker.DeviceTests;

// What every fixture does the same way whatever host it drives: the waits, and the page in the web context,
// reached with the selectors the e2e uses.
public abstract class DeviceTest<TDriver> where TDriver : AppiumDriver
{
    protected static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    protected TDriver Driver = null!;

    // For the SetUp of a platform whose tests share a session: when the session no longer answers, starts a new one,
    // so a session that dies in one test does not fail every test after it.
    // A start that fails leaves no driver, so the next test starts over instead of using a half-started session.
    protected void UseLiveSession(Action ask, Action start)
    {
        if (Driver is not null)
        {
            try
            {
                ask();
                return;
            }
            catch (WebDriverException)
            {
            }
        }

        QuitDriver();

        try
        {
            start();
        }
        catch
        {
            QuitDriver();
            throw;
        }
    }

    // A dead session refuses to quit, and its driver is of no use either way.
    protected void QuitDriver()
    {
        try
        {
            Driver?.Quit();
        }
        catch (WebDriverException)
        {
        }

        Driver?.Dispose();
        Driver = null!;
    }

    private readonly Stack<Action> _cleanups = new();

    // Registers what undoes a change the test makes. It runs after the test whether it passed or failed, newest first.
    protected void AfterTest(Action cleanup)
    {
        _cleanups.Push(cleanup);
    }

    // Each platform's TearDown calls it at its own point. A cleanup leaves the stack only once it has run,
    // so the ones a dead session stopped run after the next test.
    protected void RunCleanups()
    {
        while (_cleanups.Count > 0)
        {
            _cleanups.Peek()();
            _cleanups.Pop();
        }
    }

    // An empty folder for what a failed test leaves to look at, so nothing in it is from an earlier failure.
    // Named after the test with its class, because platforms share test names; a test case's name carries its arguments, quotes and slashes included.
    protected static string NewArtifactFolder()
    {
        string name = string.Concat(TestContext.CurrentContext.Test.FullName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        string folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "artifacts", name);

        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);

        Directory.CreateDirectory(folder);

        return folder;
    }

    // Polls the condition and returns whether it became true in time, so the caller can assert with the values it measured.
    // Needs no session, so it also waits on what happens outside one, like a file the app writes.
    protected static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        DefaultWait<bool> wait = new(true) { Timeout = timeout, PollingInterval = TimeSpan.FromMilliseconds(500) };
        wait.IgnoreExceptionTypes(typeof(NotFoundException));

        try
        {
            return wait.Until(_ => condition());
        }
        catch (WebDriverTimeoutException)
        {
            return false;
        }
    }

    // Native context only.
    protected IWebElement WaitForNativeElement(By locator, TimeSpan? timeout = null)
    {
        WebDriverWait wait = new(Driver, timeout ?? DefaultTimeout);
        wait.IgnoreExceptionTypes(typeof(NoSuchElementException), typeof(StaleElementReferenceException));

        return wait.Until(driver => driver.FindElement(locator));
    }

    // Web context only: waits until the selector matches a displayed element.
    protected IWebElement WaitForElement(string cssSelector, TimeSpan? timeout = null)
    {
        WebDriverWait wait = new(Driver, timeout ?? DefaultTimeout);
        wait.IgnoreExceptionTypes(typeof(NoSuchElementException), typeof(StaleElementReferenceException));

        return wait.Until(driver =>
        {
            IWebElement element = driver.FindElement(By.CssSelector(cssSelector));
            return element.Displayed ? element : null;
        })!;
    }

    // Web context only: waits until nothing matches the selector, which for a form or a detail is once its save has finished.
    protected void WaitForNoElement(string cssSelector)
    {
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector(cssSelector)).Count == 0, DefaultTimeout), Is.True, $"{cssSelector} is still there");
    }

    // Web context only: clicks the element the selector matches. Right after a start the page can replace an element
    // between finding it and clicking it, which clicks nothing, so the element is found again.
    protected void ClickElement(string cssSelector)
    {
        bool clicked = WaitUntil(() =>
        {
            try
            {
                WaitForElement(cssSelector).Click();
                return true;
            }
            catch (StaleElementReferenceException)
            {
                return false;
            }
        }, DefaultTimeout);

        Assert.That(clicked, Is.True, $"{cssSelector} never took a click");
    }

    // Web context only.
    protected object? RunScript(string script, params object[] args)
    {
        return Driver.ExecuteScript(script, args);
    }

    // Main nav steps, as the e2e uses them.
    protected const string HomePage = "[data-main-step-2]";
    protected const string NotesPage = "[data-main-step-3]";
    protected const string TasksPage = "[data-main-step-4]";
    protected const string HabitsPage = "[data-main-step-5]";

    // Title buttons of the list rows, per page.
    protected const string NoteRows = "[data-notes-step-2]";
    protected const string TaskRows = "[data-tasks-step-2]";
    protected const string HabitRows = "[data-habits-step-2]";

    // The elapsed time a habit row shows before its first completion.
    protected const string NeverDone = "⊘";

    // Web context only: a page through its main nav step.
    // A native host renders the new page some time after the click, and until then the old one takes clicks and answers queries,
    // so the wait ends only when the old page's column has left the document. A click on the page already open replaces nothing.
    protected void OpenPage(string navStep)
    {
        IWebElement link = WaitForElement(navStep);

        RunScript("""
            window.deviceTestOldPage = arguments[0].getAttribute('aria-current') === 'page'
                ? null
                : document.querySelector('main#main-content > .child-column:not(#sidebar-container)');
            """, link);

        link.Click();

        bool opened = WaitUntil(() => RunScript("""
            return location.pathname === new URL(document.querySelector(arguments[0]).href).pathname
                && !window.deviceTestOldPage?.isConnected;
            """, navStep) is true, DefaultTimeout);

        Assert.That(opened, Is.True, $"The page of {navStep} did not open");
    }

    // Web context only.
    protected void OpenNotesPage()
    {
        OpenPage(NotesPage);
    }

    // Web context only: sets a field's value and raises the input event that typing raises, without typing.
    // Chromedriver's typing reaches Android as hardware key events, after which Gboard opens as its small
    // hardware-keyboard toolbar instead of the soft keyboard, for every later field.
    protected void SetValue(IWebElement field, string value)
    {
        RunScript("arguments[0].value = arguments[1]; arguments[0].dispatchEvent(new Event('input', { bubbles: true }));", field, value);
    }

    // Web context only: sets a field's value and raises the change event, for the fields that save on change.
    protected void SetChangedValue(IWebElement field, string value)
    {
        RunScript("arguments[0].value = arguments[1]; arguments[0].dispatchEvent(new Event('change', { bubbles: true }));", field, value);
    }

    // Web context only. Selenium returns every string with the line breaks of the machine the test runs on.
    protected static string? ValueOf(IWebElement field)
    {
        return field.GetDomProperty("value")?.ReplaceLineEndings("\n");
    }

    // Web context only: puts the caret of a field that has the focus after the given number of characters.
    protected void PutCaret(string cssSelector, int position)
    {
        RunScript("arguments[0].setSelectionRange(arguments[1], arguments[1]);", WaitForElement(cssSelector), position);
    }

    // Web context only: what was typed on a soft keyboard is in the field, with the caret where the typing left it.
    protected void AssertTyped(string cssSelector, string text, int caret)
    {
        IWebElement field = WaitForElement(cssSelector);

        // The keys reach the page one after another, so the last one can still be on its way.
        WaitUntil(() => ValueOf(field) == text, DefaultTimeout);

        Assert.Multiple(() =>
        {
            Assert.That(ValueOf(field), Is.EqualTo(text));
            Assert.That(Convert.ToInt32(RunScript("return arguments[0].selectionStart;", field)), Is.EqualTo(caret), "The caret is somewhere else");
        });
    }

    // Web context only: adds a note, task or habit through the current page's add form, the same way the e2e adds items.
    // The form closes only after the save has finished.
    protected void AddItem(string title)
    {
        WaitForElement("button.btn-plain.input-group").Click();
        SetValue(WaitForElement("input[aria-required='true']"), title);

        IWebElement save = WaitForElement("button:has(i.bi-floppy)");
        new WebDriverWait(Driver, DefaultTimeout).Until(driver => save.Enabled);
        save.Click();

        new WebDriverWait(Driver, DefaultTimeout).Until(driver => driver.FindElements(By.CssSelector("button:has(i.bi-floppy)")).Count == 0);
    }

    // Web context only: clicks today's cell in the habit row's small calendar, which records a completion.
    // The cell shows the count before the save finishes; the elapsed time changes only after it, so that is what the wait is on.
    protected void CompleteToday(string habitTitle)
    {
        Assert.That(Row(HabitRows, habitTitle), Is.Not.Null, $"The habit {habitTitle} is not in the list");

        WaitForElement("[data-habits-step-6] button[role='gridcell'].border-primary-subtle").Click();

        Assert.That(WaitUntil(() => !WaitForElement("[data-habits-step-3]").Text.Contains(NeverDone), DefaultTimeout), Is.True, "The completion was not saved");
    }

    // Web context only, on the habits page: how far today's cell, the last one of the small calendar, reaches past the screen, in CSS pixels.
    protected double TodaysCellPastTheScreen()
    {
        return Convert.ToDouble(RunScript("""
            const today = document.querySelector("[data-habits-step-6] button[role='gridcell']:last-child");
            return today.getBoundingClientRect().right - document.documentElement.clientWidth;
            """), System.Globalization.CultureInfo.InvariantCulture);
    }

    // Web context only, on the habits page: adds a habit, gives it the time of day, and returns the route of its detail.
    protected string AddHabitPlannedAt(string title, DateTime plannedAt)
    {
        AddItem(title);
        Row(HabitRows, title)!.Click();
        SetChangedValue(WaitForElement("#habit-component [data-habits-step-17] input[type='time']"), plannedAt.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));

        string route = RunScript("return location.pathname;") as string ?? "";

        WaitForElement("[data-habits-step-11]").Click();

        // Selecting a habit closes the add form, so a form opened before the close has landed closes again.
        new WebDriverWait(Driver, DefaultTimeout).Until(driver => driver.FindElements(By.CssSelector("#habit-component")).Count == 0);

        return route;
    }

    // Web context only: clicks today's cell in the habit row's small calendar from script and returns, in milliseconds,
    // when the cell showed the completion, in its label, which carries the count, and when the row's elapsed time did.
    // The cell renders at the first save; the row renders once the whole click is handled, the rebuild of the notifications included.
    // The habit must never have been done, so its elapsed time changes.
    // A completion can move the row, and the rows' elements are reused by position, so the row is found again at each change of the page.
    protected (double Cell, double Row) MeasureDayClick(string habitTitle)
    {
        RunScript("""
            const title = arguments[0];
            const todayCell = index => document.querySelectorAll("[data-habits-step-6] button[role='gridcell'].border-primary-subtle")[index];
            const elapsed = index => document.querySelectorAll('[data-habits-step-3]')[index];
            const rowIndex = () => [...document.querySelectorAll('[data-habits-step-2]')].findIndex(row => row.getAttribute('title') === title);
            const before = todayCell(rowIndex()).getAttribute('aria-label');
            const measured = window.deviceTestDayClick = { cell: null, row: null };
            let start = 0;
            const observer = new MutationObserver(() => {
                const index = rowIndex();
                const now = performance.now() - start;
                if (measured.cell === null && todayCell(index).getAttribute('aria-label') !== before)
                    measured.cell = now;
                if (measured.row === null && !elapsed(index).textContent.includes('⊘'))
                    measured.row = now;
                if (measured.cell !== null && measured.row !== null)
                    observer.disconnect();
            });
            observer.observe(document.querySelector('main#main-content'), { childList: true, characterData: true, subtree: true });
            start = performance.now();
            todayCell(rowIndex()).click();
            """, habitTitle);

        Dictionary<string, object>? measured = null;

        bool shown = WaitUntil(() => (measured = RunScript("return window.deviceTestDayClick.row === null ? null : window.deviceTestDayClick;") as Dictionary<string, object>) is not null, DefaultTimeout);

        Assert.That(shown, Is.True, $"The row of {habitTitle} never showed the completion");
        Assert.That(measured!["cell"], Is.Not.Null, $"The cell of {habitTitle} never showed the completion");

        return (Convert.ToDouble(measured["cell"]), Convert.ToDouble(measured["row"]));
    }

    // Web context only: fails if the page shows an error. The error boundaries and the database error render role="alert",
    // and an exception outside them shows Blazor's own #blazor-error-ui bar.
    protected void AssertNoErrorShown()
    {
        IWebElement? alert = Driver.FindElements(By.CssSelector("[role='alert']")).FirstOrDefault(element => element.Displayed);
        Assert.That(alert?.Text, Is.Null, "The page shows an error");

        bool errorBar = Driver.FindElements(By.CssSelector("#blazor-error-ui")).Any(element => element.Displayed);
        Assert.That(errorBar, Is.False, "The page shows Blazor's unhandled error bar");
    }

    // Web context only: a sidebar from the menu, by the icon on its menu entry, as the e2e opens them.
    protected void OpenSidebar(string iconClass)
    {
        ClickElement("[data-main-step-1]");
        ClickElement($"button:has(i.{iconClass})");
        WaitForElement("#closeSidebar");
    }

    // Web context only: the list row title whose text contains the title, or null once the wait runs out.
    protected IWebElement? Row(string rows, string title, TimeSpan? timeout = null)
    {
        IWebElement? row = null;

        WaitUntil(() =>
        {
            try
            {
                row = Driver.FindElements(By.CssSelector(rows)).FirstOrDefault(element => element.Text.Contains(title));
            }
            catch (StaleElementReferenceException)
            {
                row = null;
            }

            return row is not null;
        }, timeout ?? DefaultTimeout);

        return row;
    }

    // The CSS fixture paints every element, its text and its borders in this one color, so any pixel of the page shows it.
    protected static string ThemeFixture => Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "Themes", "CustomTheme.css");

    protected const string ThemeFixtureColor = "rgb(255, 0, 255)";

    // Web context only: the page's background color once it is the theme fixture's, or the color it has when the wait runs out.
    protected string PageBackground()
    {
        string background = string.Empty;

        WaitUntil(() => (background = RunScript("return getComputedStyle(document.body).backgroundColor;") as string ?? string.Empty) == ThemeFixtureColor, DefaultTimeout);

        return background;
    }

    // Picks the custom theme in the database of a host that has started once and stopped, as a backup from another device would.
    // Without pooling the connection closes the file when it is disposed, before the app opens it again.
    protected static void PickCustomThemeInDatabase(string database)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = new($"Data Source={database};Pooling=False");
        connection.Open();

        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE Settings SET Theme = 'custom'";

        Assert.That(command.ExecuteNonQuery(), Is.EqualTo(1), $"{database} has no settings to pick the theme in");
    }

    // Web context only.
    protected bool IsErrorShown()
    {
        return Driver.FindElements(By.CssSelector("[role='alert'], #blazor-error-ui")).Any(element => element.Displayed);
    }

    // Web context only: waits for the import summary, confirms it, and returns the format it named.
    // The summary names the format it recognized, in text that is not localized.
    protected string ConfirmImport()
    {
        WaitUntil(() => Driver.FindElements(By.CssSelector("[data-import-summary], [role='alert'], #blazor-error-ui")).Any(element => element.Displayed), DefaultTimeout);
        AssertNoErrorShown();

        string format = WaitForElement("[data-import-summary] small").Text;

        WaitForElement("[data-import-summary] .btn-primary").Click();
        Assert.That(WaitUntil(() => Driver.FindElements(By.CssSelector("[data-import-summary]")).Count == 0, DefaultTimeout), Is.True, "The import did not finish");
        AssertNoErrorShown();

        return format;
    }
}
