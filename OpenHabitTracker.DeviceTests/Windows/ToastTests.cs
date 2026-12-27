using System.Globalization;

namespace OpenHabitTracker.DeviceTests.Windows;

[TestFixture(WindowsHost.Msix)]
[TestFixture(WindowsHost.WinForms)]
public class ToastTests(WindowsHost host) : WindowsTest(host)
{
    // The app changes the queue toast by toast, some time after the click that changes them.
    private static readonly TimeSpan RebuildTimeout = TimeSpan.FromMinutes(1);

    // The toasts a test schedules stay in Windows' queue without the app and its data.
    [SetUp]
    public void RemoveToastsAfterTest()
    {
        AfterTest(RemoveScheduledToasts);
    }

    // A reminder fires at its time with the app closed, and clicking it starts the app on the task's page.
    // Windows starts the app itself, with C:\Windows\system32 as the working directory, which no other start does.
    [Test]
    public void Reminder_ClickedWithTheAppClosed_OpensItsTask()
    {
        string title = $"Reminder {DateTime.Now:HHmmss}";

        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        DateTime plannedAt = MinutesAhead(3);

        OpenPage(TasksPage);
        AddItem(title);
        Row(TaskRows, title)!.Click();
        SetChangedValue(WaitForElement("[data-tasks-step-12] input[type='date']"), plannedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        SetChangedValue(WaitForElement("[data-tasks-step-12] input[type='time']"), plannedAt.ToString("HH:mm", CultureInfo.InvariantCulture));
        WaitForElement("[data-tasks-step-10]").Click();

        CloseApp();

        ClickNotification(title, plannedAt);

        // The task's detail shows the title in its title box, which WebView2 exposes to UI Automation as an edit's value.
        AttachToApp();
        Assert.That(WaitUntil(() => Driver.FindElements(By.TagName("Edit")).Any(edit => edit.GetAttribute("Value") == title), StartupTimeout), Is.True,
            "The click did not open the reminder's task");
    }

    // A habit's reminder fires at its time with the app closed, and clicking it starts the app on the habit.
    [Test]
    public void HabitReminder_ClickedWithTheAppClosed_OpensItsHabit()
    {
        string title = $"Habit reminder {DateTime.Now:HHmmss}";

        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        DateTime plannedAt = MinutesAhead(3);
        Assume.That(plannedAt.Date, Is.EqualTo(DateTime.Today), "The planned time crosses midnight");

        OpenPage(HabitsPage);
        AddHabitPlannedAt(title, plannedAt);

        CloseApp();

        ClickNotification(title, plannedAt);

        // The habit's detail shows the title in its title box, which WebView2 exposes to UI Automation as an edit's value.
        AttachToApp();
        Assert.That(WaitUntil(() => Driver.FindElements(By.TagName("Edit")).Any(edit => edit.GetAttribute("Value") == title), StartupTimeout), Is.True,
            "The click did not open the reminder's habit");
    }

    // The queue holds a habit's reminder for each day ahead; done today, today's leaves the queue and tomorrow's stays.
    [Test]
    public void HabitReminder_DoneToday_TodaysToastLeavesTheQueue()
    {
        string title = $"Done before its time {DateTime.Now:HHmmss}";

        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        DateTime plannedAt = MinutesAhead(30);
        Assume.That(plannedAt.Date, Is.EqualTo(DateTime.Today), "The planned time crosses midnight");

        OpenPage(HabitsPage);
        string habitId = AddHabitPlannedAt(title, plannedAt).Split('/').Last();
        string today = $"habit-{habitId}-{DateTime.Today:yyyyMMdd}";
        string tomorrow = $"habit-{habitId}-{DateTime.Today.AddDays(1):yyyyMMdd}";

        Assert.That(WaitUntil(() => ScheduledToasts() is Dictionary<string, string> toasts && toasts.ContainsKey(today) && toasts.ContainsKey(tomorrow), DefaultTimeout), Is.True,
            $"Today's and tomorrow's reminders are not in the queue: {string.Join(", ", ScheduledToasts().Keys)}");
        Assert.That(ScheduledToasts()[today], Does.Contain(title));

        CompleteToday(title);

        Assert.That(WaitUntil(() => ScheduledToasts() is Dictionary<string, string> toasts && !toasts.ContainsKey(today) && toasts.ContainsKey(tomorrow), DefaultTimeout), Is.True,
            $"Done today did not leave only tomorrow's reminder: {string.Join(", ", ScheduledToasts().Keys)}");
    }

    // The queue after a run of completions is the one a rebuild from nothing sets, which reminders off and on again is.
    // The planned times are ahead today, so each completion takes today's toast of its habit away.
    [Test]
    public void HabitReminders_AfterCompletions_AreTheOnesARebuildFromNothingSets()
    {
        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        DateTime first = MinutesAhead(60);
        Assume.That(first.AddMinutes(6).Date, Is.EqualTo(DateTime.Today), "The planned times cross midnight");

        OpenPage(HabitsPage);
        for (int i = 0; i < 6; i++)
            AddHabitPlannedAt($"Timed {i:D2}", first.AddMinutes(i));

        for (int i = 0; i < 6; i += 2)
            MeasureDayClick($"Timed {i:D2}");

        // Each of the six on each of the 32 days from today, without today's of the three done.
        string today = $"-{DateTime.Today:yyyyMMdd}";
        Dictionary<string, string> moments = [];
        Assert.That(WaitUntil(() => (moments = ToastMoments()).Count == 6 * 32 - 3 && moments.Keys.Count(tag => tag.EndsWith(today)) == 3, RebuildTimeout), Is.True,
            $"The completions did not leave every toast but today's of the habits done: {moments.Count}, today's: {string.Join(", ", moments.Keys.Where(tag => tag.EndsWith(today)))}");

        Dictionary<string, string> afterCompletions = ScheduledToasts();

        OpenSidebar("bi-gear");
        WaitForElement("label[for='NotificationLead']").Click();
        WaitForElement("#closeSidebar").Click();

        Assert.That(WaitUntil(() => ScheduledToasts().Count == 0, DefaultTimeout), Is.True, "Reminders off left toasts in the queue");

        SetReminderLeadMinutes("1");

        Dictionary<string, string> rebuiltMoments = [];
        WaitUntil(() => (rebuiltMoments = ToastMoments()).Count == moments.Count && rebuiltMoments.All(toast => moments.GetValueOrDefault(toast.Key) == toast.Value), RebuildTimeout);

        Dictionary<string, string> rebuilt = ScheduledToasts();

        Assert.Multiple(() =>
        {
            Assert.That(rebuiltMoments, Is.EquivalentTo(moments));
            Assert.That(rebuilt.Keys, Is.EquivalentTo(afterCompletions.Keys));
            Assert.That(rebuilt.Where(toast => afterCompletions.GetValueOrDefault(toast.Key) != toast.Value).Select(toast => toast.Key), Is.Empty, "Toasts whose content differs");
        });
    }

    // A habit meant for two weekdays has a toast for each of those days in the 32 days ahead, a minute before its time,
    // and a changed time moves every one of them.
    [Test]
    public void HabitReminders_TwoWeekdays_QueuedForEachOfTheirDaysAndMovedWithTheTime()
    {
        string title = $"Two weekdays {DateTime.Now:HHmmss}";
        DateTime tomorrow = DateTime.Today.AddDays(1);
        DateTime later = DateTime.Today.AddDays(3);

        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        OpenPage(HabitsPage);
        AddItem(title);
        Row(HabitRows, title)!.Click();
        SetChangedValue(WaitForElement("#habit-component [data-habits-step-15] select"), "Week");
        ToggleWeekday(tomorrow);
        ToggleWeekday(later);
        Assert.That(WaitUntil(() => WaitForElement("#habit-component [data-habits-step-15] input[type='number']").GetDomProperty("value") == "2", DefaultTimeout), Is.True, "The days were not chosen");

        IWebElement time = WaitForElement("#habit-component [data-habits-step-17] input[type='time']");
        SetChangedValue(time, "07:30");
        string habitId = (RunScript("return location.pathname;") as string ?? "").Split('/').Last();

        List<string> days = Enumerable.Range(0, 32)
            .Select(offset => DateTime.Today.AddDays(offset))
            .Where(day => day.DayOfWeek == tomorrow.DayOfWeek || day.DayOfWeek == later.DayOfWeek)
            .Select(day => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture))
            .ToList();

        Dictionary<string, string> Expected(string at) => days.ToDictionary(day => $"habit-{habitId}-{day}", day => $"{DateTime.ParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture):yyyy-MM-dd} {at}");

        Assert.That(WaitUntil(() => HabitMoments(habitId).OrderBy(toast => toast.Key).SequenceEqual(Expected("07:29").OrderBy(toast => toast.Key)), DefaultTimeout), Is.True,
            $"The queue does not hold the habit's days at 07:29: {string.Join(", ", HabitMoments(habitId).Select(toast => $"{toast.Key} {toast.Value}"))}");

        SetChangedValue(time, "18:00");

        Assert.That(WaitUntil(() => HabitMoments(habitId).OrderBy(toast => toast.Key).SequenceEqual(Expected("17:59").OrderBy(toast => toast.Key)), DefaultTimeout), Is.True,
            $"The queue did not follow the changed time: {string.Join(", ", HabitMoments(habitId).Select(toast => $"{toast.Key} {toast.Value}"))}");
    }

    // A pasted title can hold a control character, which a toast's XML refuses: its toast is queued without it,
    // and the toasts queued after it are there too.
    [Test]
    public void HabitReminder_TitleWithAControlCharacter_QueuedWithTheOnesAfterIt()
    {
        string stamp = DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture);

        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        DateTime plannedAt = MinutesAhead(60);
        Assume.That(plannedAt.AddMinutes(1).Date, Is.EqualTo(DateTime.Today), "The planned times cross midnight");

        OpenPage(HabitsPage);
        string bell = AddHabitPlannedAt($"Bell\u0007ring {stamp}", plannedAt).Split('/').Last();
        string after = AddHabitPlannedAt($"After the bell {stamp}", plannedAt.AddMinutes(1)).Split('/').Last();

        string bellToday = $"habit-{bell}-{DateTime.Today:yyyyMMdd}";
        string afterToday = $"habit-{after}-{DateTime.Today:yyyyMMdd}";

        Assert.That(WaitUntil(() => ScheduledToasts() is Dictionary<string, string> toasts && toasts.ContainsKey(bellToday) && toasts.ContainsKey(afterToday), DefaultTimeout), Is.True,
            $"The toasts of both habits are not in the queue: {string.Join(", ", ScheduledToasts().Keys)}");
        Assert.That(ScheduledToasts()[bellToday], Does.Contain($"Bellring {stamp}"));
    }

    // The weekdays start on Monday, the app's first day of the week on a first start.
    private void ToggleWeekday(DateTime day)
    {
        WaitForElement("#habit-component [data-habits-step-16] button");
        Driver.FindElements(By.CssSelector("#habit-component [data-habits-step-16] button"))[((int)day.DayOfWeek + 6) % 7].Click();
    }

    // The habit's scheduled toasts by tag, with the local moment Windows shows each one at.
    private Dictionary<string, string> HabitMoments(string habitId)
    {
        return ToastMoments()
            .Where(toast => toast.Key.StartsWith($"habit-{habitId}-", StringComparison.Ordinal))
            .ToDictionary(toast => toast.Key, toast => toast.Value);
    }

    // The app's scheduled toasts by tag, with the local moment Windows shows each one at.
    private Dictionary<string, string> ToastMoments()
    {
        string output = RunOnTheQueue("""
            $scheduled | ForEach-Object { $_.Tag + "`t" + $_.DeliveryTime.LocalDateTime.ToString('yyyy-MM-dd HH:mm') }
            """);

        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('\t', 2))
            .ToDictionary(parts => parts[0], parts => parts[1]);
    }

    // Ten daily habits with a planned time are a toast for each of them on each day ahead.
    // Their times are ahead today, so each completion takes today's toast of its habit away.
    [Test]
    [Explicit("Measurement: prints how long a click on a day takes to show, with ten habits reminding and with reminders off")]
    public void DayClick_TenHabitsReminding_MeasuredAgainstRemindersOff()
    {
        ClearData();
        StartApp();
        SwitchToWebView();

        SetReminderLeadMinutes("1");

        DateTime first = MinutesAhead(60);
        Assume.That(first.AddMinutes(10).Date, Is.EqualTo(DateTime.Today), "The planned times cross midnight");

        OpenPage(HabitsPage);

        for (int i = 0; i < 10; i++)
            AddHabitPlannedAt($"Reminding {i:D2}", first.AddMinutes(i));

        for (int i = 0; i < 5; i++)
            AddItem($"Clicked {i:D2}");

        int queued = ScheduledToasts().Count;

        List<(double Cell, double Row)> reminding = Enumerable.Range(0, 5).Select(i => MeasureDayClick($"Reminding {i:D2}")).ToList();

        OpenSidebar("bi-gear");
        // The checkbox turns the reminders off; the clear button only sets the time before to zero.
        WaitForElement("label[for='NotificationLead']").Click();
        WaitForElement("#closeSidebar").Click();

        Assert.That(WaitUntil(() => ScheduledToasts().Count == 0, DefaultTimeout), Is.True, "Reminders off left toasts in the queue");

        List<(double Cell, double Row)> off = Enumerable.Range(0, 5).Select(i => MeasureDayClick($"Clicked {i:D2}")).ToList();

        TestContext.Out.WriteLine($"{Host}, {queued} toasts queued");
        TestContext.Out.WriteLine($"Reminding: cell {string.Join(", ", reminding.Select(click => $"{click.Cell:F0}"))} ms, row {string.Join(", ", reminding.Select(click => $"{click.Row:F0}"))} ms");
        TestContext.Out.WriteLine($"Off: cell {string.Join(", ", off.Select(click => $"{click.Cell:F0}"))} ms, row {string.Join(", ", off.Select(click => $"{click.Row:F0}"))} ms");
    }

    // Web context: turns on the reminder before a planned time and sets its minutes.
    private void SetReminderLeadMinutes(string minutes)
    {
        OpenSidebar("bi-gear");
        WaitForElement("label[for='NotificationLead']").Click();
        SetChangedValue(Driver.FindElements(By.CssSelector("[data-settings-step-39] select"))[1], minutes);
        WaitForElement("#closeSidebar").Click();
    }

    // At least the given minutes ahead, on a whole minute.
    private static DateTime MinutesAhead(int minutes)
    {
        DateTime ahead = DateTime.Now.AddMinutes(minutes + 1);

        return new DateTime(ahead.Year, ahead.Month, ahead.Day, ahead.Hour, ahead.Minute, 0);
    }

    // The summaries waiting in Windows' queue list a habit on the days it is meant for, and a changed weekday moves it to another day's summary.
    // Three days ahead the habit meant for tomorrow is overdue and listed anyway, so the move shows on tomorrow's summary.
    [Test]
    public void DailySummary_WeekdayChanged_MovesTheHabitInTheQueue()
    {
        string title = $"Meant for a weekday {DateTime.Now:HHmmss}";
        DateTime tomorrow = DateTime.Today.AddDays(1);
        DateTime later = DateTime.Today.AddDays(3);

        ClearData();
        StartApp();
        SwitchToWebView();

        OpenSidebar("bi-gear");
        SetChangedValue(WaitForElement("[data-settings-step-35] input[type='time']"), "08:00");
        WaitForElement("#closeSidebar").Click();

        OpenPage(HabitsPage);
        AddItem(title);
        Row(HabitRows, title)!.Click();
        SetChangedValue(WaitForElement("#habit-component [data-habits-step-15] select"), "Week");

        ToggleWeekday(tomorrow);
        Assert.That(WaitUntil(() => SummaryOf(tomorrow).Contains(title), DefaultTimeout), Is.True, "Tomorrow's summary does not list the habit meant for tomorrow");

        ToggleWeekday(later);
        ToggleWeekday(tomorrow);
        Assert.That(WaitUntil(() => !SummaryOf(tomorrow).Contains(title) && SummaryOf(later).Contains(title), DefaultTimeout), Is.True,
            $"The habit did not move from tomorrow's summary to the summary of {later:d}: {string.Join(" | ", ScheduledToasts().Values)}");
    }

    // The content of the day's summary in the queue, empty when there is none.
    private string SummaryOf(DateTime day)
    {
        return ScheduledToasts().GetValueOrDefault($"digest-{day:yyyyMMdd}", string.Empty);
    }

    // The app's scheduled toasts by tag, with their content on one line.
    private Dictionary<string, string> ScheduledToasts()
    {
        string output = RunOnTheQueue("""
            $scheduled | ForEach-Object { $_.Tag + "`t" + ($_.Content.GetXml() -replace "`r?`n", ' ') }
            """);

        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('\t', 2))
            .ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : string.Empty);
    }

    // The summaries would fire on this PC at their time, with the app installed or not.
    private void RemoveScheduledToasts()
    {
        RunOnTheQueue("""
            $scheduled | ForEach-Object { $notifier.RemoveFromSchedule($_) }
            """);
    }

    // Runs the script with the app's $notifier and its $scheduled toasts, through WinRT, which only Windows PowerShell loads.
    // A new install has no queue until the app registers with Windows on its first schedule; until then Windows finds no such app (0x80070490), and the queue is empty.
    // The script goes encoded, so its quotes and lines reach Windows PowerShell unchanged.
    // Its error stream comes back serialized, progress records included, so a failure is told by the exit code.
    private string RunOnTheQueue(string script)
    {
        string aumid = Host == WindowsHost.Msix ? Aumid : "velopack.OpenHT";

        string full = $$"""
            $ErrorActionPreference = 'Stop'
            [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] > $null
            $notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{{aumid}}')
            try {
                $scheduled = @($notifier.GetScheduledToastNotifications())
            }
            catch {
                if ($_.Exception.InnerException.HResult -ne 0x80070490) { throw }
                $scheduled = @()
            }
            {{script}}
            """;

        string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(full));

        System.Diagnostics.ProcessStartInfo start = new("powershell.exe", ["-NoProfile", "-EncodedCommand", encoded])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!;

        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();

        Assert.That(process.WaitForExit(TimeSpan.FromMinutes(1)), Is.True, "Windows PowerShell did not finish");
        Assert.That(process.ExitCode, Is.Zero, $"Windows PowerShell failed: {error.Result}");

        return output;
    }

    // Native: the notification lands in the Action Center at its time, whether or not Windows also pops it up:
    // Focus Assist, on by schedule or by a rule, holds the popup back. So once it is due, the Action Center is opened and the notification clicked there.
    // Its text holds the reminder's title. A search of the whole desktop is slow, and windows: getWindows leaves the Action Center out,
    // so the shell's CoreWindows are found as elements and searched.
    // The Windows key + A toggles the Action Center, and a failed run can leave it open, so the search runs before the first toggle and after each of two.
    private static void ClickNotification(string title, DateTime plannedAt)
    {
        DateTime due = plannedAt.AddMinutes(-1).AddSeconds(5);
        Assert.That(WaitUntil(() => DateTime.Now >= due, due - DateTime.Now + DefaultTimeout), Is.True);

        using WincoreDriver desktop = StartDesktopSession();

        IWebElement? notification = FindNotification(desktop, title, TimeSpan.Zero);

        for (int toggle = 0; toggle < 2 && notification is null; toggle++)
        {
            ToggleActionCenter(desktop);
            notification = FindNotification(desktop, title, DefaultTimeout);
        }

        Assert.That(notification, Is.Not.Null, "The reminder is not in the Action Center");

        notification!.Click();
        desktop.Quit();
    }

    private static IWebElement? FindNotification(WincoreDriver desktop, string title, TimeSpan timeout)
    {
        IWebElement? notification = null;

        WaitUntil(() =>
        {
            // A closed Action Center keeps its notifications in the tree, off screen, where a click starts nothing.
            foreach (IWebElement window in desktop.FindElements(By.ClassName("Windows.UI.Core.CoreWindow")))
            {
                notification = window.FindElements(By.XPath($".//*[contains(@Name, '{title}')]")).FirstOrDefault(element => element.Displayed);

                if (notification is not null)
                    return true;
            }

            return false;
        }, timeout);

        return notification;
    }

    // Windows key + A
    private static void ToggleActionCenter(WincoreDriver desktop)
    {
        desktop.ExecuteScript("windows: keys", new Dictionary<string, object>
        {
            ["actions"] = new object[]
            {
                new Dictionary<string, object> { ["virtualKeyCode"] = 0x5B, ["down"] = true },
                new Dictionary<string, object> { ["virtualKeyCode"] = 0x41 },
                new Dictionary<string, object> { ["virtualKeyCode"] = 0x5B, ["down"] = false }
            }
        });
    }
}
