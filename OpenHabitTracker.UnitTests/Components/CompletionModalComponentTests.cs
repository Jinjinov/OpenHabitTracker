using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor.Components;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;
using LocalDataAccess = OpenHabitTracker.EntityFrameworkCore.DataAccess;

namespace OpenHabitTracker.UnitTests.Components;

// The past day is a week back, so no test depends on the time of day it runs at.
[TestFixture]
[SetCulture("en-US")]
public class CompletionModalComponentTests
{
    private static readonly DateTime _pastDay = DateTime.Today.AddDays(-7);

    private AppTestContext _app = null!;
    private HabitModel _habit = null!;
    private List<HabitModel> _recorded = null!;

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();
        _recorded = [];
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private async Task StartWith(CompletionTimePrompt prompt, DisplayMetric metric = DisplayMetric.Repetitions, Action<HabitModel>? habit = null, Action<SettingsModel>? settings = null)
    {
        ClientState clientState = await _app.Start(x =>
        {
            x.CompletionTimePrompt = prompt;
            settings?.Invoke(x);
        });

        HabitModel model = new() { Title = "Run", DisplayMetric = metric, TargetQuantity = 5, RepeatCount = 1, RepeatInterval = 1, RepeatPeriod = Period.Day };
        habit?.Invoke(model);

        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [model] }]);

        await _app.Get<IHabitService>().Initialize();

        _habit = clientState.Habits!.Values.Single();
    }

    private IRenderedComponent<CompletionModalComponent> Render() =>
        _app.Ctx.Render<CompletionModalComponent>(parameters => parameters.Add(p => p.OnRecorded, (HabitModel habit) => _recorded.Add(habit)));

    private static Task Record(IRenderedComponent<CompletionModalComponent> cut, HabitModel habit, DateTime day) => cut.InvokeAsync(() => cut.Instance.Record(habit, Period.Day, day));

    private static Task MarkAsDone(IRenderedComponent<CompletionModalComponent> cut, HabitModel habit) => cut.InvokeAsync(() => cut.Instance.MarkAsDone(habit));

    private async Task<List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)>> Stored() =>
        (await _app.Store.GetTimes(_habit.Id)).Select(x => (x.StartedAt, x.CompletedAt, x.Quantity)).ToList();

    private static bool IsOpen(IRenderedComponent<CompletionModalComponent> cut) => cut.FindAll("[role='dialog']").Count == 1;

    private static IElement Time(IRenderedComponent<CompletionModalComponent> cut) => cut.Find("#completion-modal-time");

    private static IElement Quantity(IRenderedComponent<CompletionModalComponent> cut) => cut.Find("#completion-modal-quantity");

    private static IElement Ok(IRenderedComponent<CompletionModalComponent> cut) => cut.Find("#completion-modal-ok");

    private static string Title(IRenderedComponent<CompletionModalComponent> cut) => cut.Find("#completion-modal-title").TextContent;

    private static string Minute(DateTime moment) => moment.ToString("HH:mm:00");

    private static IEnumerable<TestCaseData> FieldCases()
    {
        foreach (CompletionTimePrompt prompt in Enum.GetValues<CompletionTimePrompt>())
        {
            foreach (DisplayMetric metric in Enum.GetValues<DisplayMetric>())
            {
                foreach (bool today in new[] { false, true })
                {
                    bool askTime = prompt == CompletionTimePrompt.Always || (prompt == CompletionTimePrompt.PastDays && !today);
                    bool askQuantity = metric == DisplayMetric.Quantity;

                    yield return new TestCaseData(prompt, metric, today, askTime, askQuantity).SetArgDisplayNames(prompt.ToString(), metric.ToString(), today ? "today" : "past day");
                }
            }
        }
    }

    [TestCaseSource(nameof(FieldCases))]
    public async Task Record_EachValueMetricAndDay_ShowsTheFieldsItAsksForOrStoresAtOnce(CompletionTimePrompt prompt, DisplayMetric metric, bool today, bool askTime, bool askQuantity)
    {
        await StartWith(prompt, metric);

        IRenderedComponent<CompletionModalComponent> cut = Render();
        DateTime day = today ? DateTime.Today : _pastDay;

        DateTime before = DateTime.Now;
        await Record(cut, _habit, day);
        DateTime after = DateTime.Now;

        if (!askTime && !askQuantity)
        {
            List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

            Assert.Multiple(() =>
            {
                Assert.That(IsOpen(cut), Is.False);
                Assert.That(stored, Has.Count.EqualTo(1));
                Assert.That(stored[0].CompletedAt, today ? Is.InRange(before, after) : Is.EqualTo(_pastDay.AddHours(12)));
                Assert.That(_recorded, Is.EqualTo(new[] { _habit }));
            });

            return;
        }

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(IsOpen(cut), Is.True);
            Assert.That(cut.FindAll("#completion-modal-time"), Has.Count.EqualTo(askTime ? 1 : 0));
            Assert.That(cut.FindAll("#completion-modal-quantity"), Has.Count.EqualTo(askQuantity ? 1 : 0));
            Assert.That(Title(cut), Is.EqualTo(!askTime ? "Quantity" : today ? "Today" : $"{_pastDay:dddd}, {_pastDay.ToShortDateString()}"));
            Assert.That(cut.FindAll("button[aria-label='Cancel']"), Has.Count.EqualTo(1));
            Assert.That(await Stored(), Is.Empty);
            Assert.That(_recorded, Is.Empty);
        });

        if (askTime)
            Assert.That(Time(cut).GetAttribute("value"), today ? Is.AnyOf(Minute(before), Minute(after)) : Is.EqualTo("12:00:00"));

        if (askQuantity)
            Assert.That(Quantity(cut).GetAttribute("value"), Is.EqualTo("5"));
    }

    [TestCase(CompletionTimePrompt.Never)]
    [TestCase(CompletionTimePrompt.PastDays)]
    [TestCase(CompletionTimePrompt.Always)]
    public async Task Record_FutureDay_DoesNothing(CompletionTimePrompt prompt)
    {
        await StartWith(prompt, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, DateTime.Today.AddDays(7));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(await Stored(), Is.Empty);
            Assert.That(_recorded, Is.Empty);
        });
    }

    // A label for each field once there are two of them, and the field's own name when it is alone.
    [Test]
    public async Task Record_TimeAndQuantity_EachFieldHasAVisibleLabel()
    {
        await StartWith(CompletionTimePrompt.Always, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("label[for='completion-modal-time']").TextContent, Is.EqualTo("Done at"));
            Assert.That(cut.Find("label[for='completion-modal-quantity']").TextContent, Is.EqualTo("Quantity"));
        });
    }

    [Test]
    public async Task Record_QuantityAlone_IsNamedByItsAriaLabel()
    {
        await StartWith(CompletionTimePrompt.Never, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        Assert.That(Quantity(cut).GetAttribute("aria-label"), Is.EqualTo("Quantity"));
    }

    [Test]
    [SetCulture("de-DE")]
    public async Task Record_PastDay_TitleIsTheWeekdayAndTheDateOfTheCulture()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, new DateTime(2026, 3, 3));

        Assert.That(Title(cut), Is.EqualTo("Dienstag, 03.03.2026"));
    }

    [Test]
    public async Task Record_PastDay_TitleInEnglish()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, new DateTime(2026, 3, 3));

        Assert.That(Title(cut), Is.EqualTo("Tuesday, 3/3/2026"));
    }

    [Test]
    public async Task Record_Today_MaxIsTheMinuteOfOpening_AndAPastDayHasNone()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> today = Render();

        DateTime before = DateTime.Now;
        await Record(today, _habit, DateTime.Today);
        DateTime after = DateTime.Now;

        IRenderedComponent<CompletionModalComponent> pastDay = Render();

        await Record(pastDay, _habit, _pastDay);

        Assert.Multiple(() =>
        {
            Assert.That(Time(today).GetAttribute("max"), Is.AnyOf(before.ToString("HH:mm"), after.ToString("HH:mm")));
            Assert.That(Time(pastDay).HasAttribute("max"), Is.False);
        });
    }

    [Test]
    public async Task Ok_UnchangedTimeOnToday_StoresTheMomentOfOpening()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        DateTime before = DateTime.Now;
        await Record(cut, _habit, DateTime.Today);
        DateTime after = DateTime.Now;

        await Ok(cut).ClickAsync(new MouseEventArgs());

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That(stored[0].CompletedAt, Is.InRange(before, after));
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(_recorded, Is.EqualTo(new[] { _habit }));
        });
    }

    [TestCase(null, 12, 0)]
    [TestCase(18, 18, 0)]
    public async Task Ok_UnchangedTimeOnAPastDay_StoresMiddayOrThePlannedTime(int? plannedHour, int hour, int minute)
    {
        await StartWith(CompletionTimePrompt.Always, habit: x => x.PlannedTime = plannedHour is int planned ? new TimeOnly(planned, 0) : null);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        Assert.That(Time(cut).GetAttribute("value"), Is.EqualTo($"{hour:00}:{minute:00}:00"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        DateTime expected = _pastDay.AddHours(hour).AddMinutes(minute);

        Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
    }

    [Test]
    public async Task Ok_ChosenTimeOnAPastDay_StoresItWithoutSeconds()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);
        Time(cut).Change("09:15");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        DateTime expected = _pastDay.AddHours(9).AddMinutes(15);

        Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
    }

    [Test]
    public async Task Ok_MidnightOnToday_StoresIt()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, DateTime.Today);
        Time(cut).Change("00:00");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (DateTime.Today, (DateTime?)DateTime.Today, 5.0) }));
    }

    [Test]
    public async Task Ok_ClearedTime_IsRefusedUntilATimeIsSetAgain()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        Assert.Multiple(() =>
        {
            Assert.That(Time(cut).GetAttribute("aria-invalid"), Is.EqualTo("false"));
            Assert.That(Time(cut).ClassList, Does.Not.Contain("is-invalid"));
            Assert.That(Ok(cut).GetAttribute("aria-disabled"), Is.EqualTo("false"));
            Assert.That(Ok(cut).ClassList, Does.Not.Contain("disabled"));
        });

        Time(cut).Change("");

        Assert.Multiple(() =>
        {
            Assert.That(Time(cut).GetAttribute("aria-invalid"), Is.EqualTo("true"));
            Assert.That(Time(cut).ClassList, Does.Contain("is-invalid"));
            Assert.That(Ok(cut).GetAttribute("aria-disabled"), Is.EqualTo("true"));
            Assert.That(Ok(cut).ClassList, Does.Contain("disabled"));
            Assert.That(Ok(cut).HasAttribute("disabled"), Is.False);
        });

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.Empty);
            Assert.That(IsOpen(cut), Is.True);
            Assert.That(_recorded, Is.Empty);
        });

        Time(cut).Change("09:15");

        Assert.That(Ok(cut).GetAttribute("aria-disabled"), Is.EqualTo("false"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        DateTime expected = _pastDay.AddHours(9).AddMinutes(15);

        Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
    }

    // Enter moves the focus to OK before pressing it, so that the field commits what was typed.
    [Test]
    public async Task Enter_InEitherField_PressesOkThroughTheFocus()
    {
        await StartWith(CompletionTimePrompt.Always, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        await Time(cut).KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        await Quantity(cut).KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        await Quantity(cut).KeyDownAsync(new KeyboardEventArgs { Key = "a" });

        await _app.JsInterop.Received(2).FocusAndClick(Arg.Any<ElementReference>());
    }

    [TestCase("2.5", 2.5)]
    [TestCase("0", 0.0)]
    public async Task Ok_TimeAndQuantityChanged_StoresBoth(string typed, double quantity)
    {
        await StartWith(CompletionTimePrompt.Always, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);
        Time(cut).Change("07:45");
        Quantity(cut).Change(typed);
        await Ok(cut).ClickAsync(new MouseEventArgs());

        DateTime expected = _pastDay.AddHours(7).AddMinutes(45);

        Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, quantity) }));
    }

    // The quantity alone records the moment OK is pressed, as it always has.
    [Test]
    public async Task Ok_QuantityAloneOnAPastDay_StoresMiddayWithTheQuantity()
    {
        await StartWith(CompletionTimePrompt.Never, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);
        Quantity(cut).Change("3");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (_pastDay.AddHours(12), (DateTime?)_pastDay.AddHours(12), 3.0) }));
    }

    private async Task<IRenderedComponent<CompletionModalComponent>> OpenWithItemsAndNotifications()
    {
        _app.Notifications.CanNotify.Returns(true);

        await StartWith(CompletionTimePrompt.Always,
            habit: x => x.Items = [new ItemModel { Title = "Shoes", DoneAt = _pastDay }],
            settings: x => { x.UncheckAllItemsOnHabitDone = true; x.NotificationTime = new TimeOnly(8, 0); });

        await ((NotificationScheduler)_app.Get<INotificationScheduler>()).WhenIdle();
        _app.Notifications.ClearReceivedCalls();

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        return cut;
    }

    private async Task AssertNothingHappened(IRenderedComponent<CompletionModalComponent> cut)
    {
        await ((NotificationScheduler)_app.Get<INotificationScheduler>()).WhenIdle();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(await Stored(), Is.Empty);
            Assert.That((await _app.Store.GetItems(_habit.Id)).Single().DoneAt, Is.EqualTo(_pastDay));
            Assert.That(_recorded, Is.Empty);
            await _app.Get<IAppReview>().DidNotReceive().RecordEngagement(Arg.Any<EngagementKind>());
            await _app.Notifications.DidNotReceive().Replace(Arg.Any<IReadOnlyList<NotificationRequest>>());
        });
    }

    [Test]
    public async Task Cancel_StoresNothingUnchecksNothingAndRebuildsNothing()
    {
        IRenderedComponent<CompletionModalComponent> cut = await OpenWithItemsAndNotifications();

        await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());

        await AssertNothingHappened(cut);
    }

    [Test]
    public async Task Escape_StoresNothingUnchecksNothingAndRebuildsNothing()
    {
        IRenderedComponent<CompletionModalComponent> cut = await OpenWithItemsAndNotifications();

        await cut.Find("div.modal").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        await AssertNothingHappened(cut);
    }

    [Test]
    public async Task Ok_UnchecksTheItemsRecordsOneEngagementAndRebuildsOnce()
    {
        IRenderedComponent<CompletionModalComponent> cut = await OpenWithItemsAndNotifications();

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await ((NotificationScheduler)_app.Get<INotificationScheduler>()).WhenIdle();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Has.Count.EqualTo(1));
            Assert.That((await _app.Store.GetItems(_habit.Id)).Single().DoneAt, Is.Null);
            await _app.Get<IAppReview>().Received(1).RecordEngagement(EngagementKind.Completed);
            await _app.Notifications.Received(1).Replace(Arg.Any<IReadOnlyList<NotificationRequest>>());
        });
    }

    [Test]
    public async Task OtherKey_LeavesTheDialogOpen()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);
        await cut.Find("div.modal").KeyDownAsync(new KeyboardEventArgs { Key = "a" });

        Assert.That(IsOpen(cut), Is.True);
    }

    [Test]
    public async Task SecondCall_WhileOpen_ChangesNeitherTheDayNorTheHabit()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);
        await Record(cut, _habit, _pastDay.AddDays(-1));
        await MarkAsDone(cut, _habit);

        Assert.That(Title(cut), Is.EqualTo($"{_pastDay:dddd}, {_pastDay.ToShortDateString()}"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (_pastDay.AddHours(12), (DateTime?)_pastDay.AddHours(12), 5.0) }));
    }

    [Test]
    public async Task Ok_WhileTheSaveIsPending_TheDialogIsAlreadyClosedAndASecondPressFindsNothing()
    {
        IHabitService habitService = Substitute.For<IHabitService>();
        TaskCompletionSource save = new();
        habitService.AddTimeDone(Arg.Any<HabitModel>(), Arg.Any<DateTime>(), Arg.Any<double?>()).Returns(save.Task);
        _app.Ctx.Services.AddSingleton(habitService);

        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        IElement ok = Ok(cut);
        Task press = ok.ClickAsync(new MouseEventArgs());

        Assert.That(IsOpen(cut), Is.False);

        save.SetResult();
        await press;

        await habitService.Received(1).AddTimeDone(_habit, _pastDay.AddHours(12), null);
    }

    [Test]
    public async Task Ok_SaveThrows_TheDialogStaysClosedAndTheExceptionSurfaces()
    {
        IHabitService habitService = Substitute.For<IHabitService>();
        habitService.AddTimeDone(Arg.Any<HabitModel>(), Arg.Any<DateTime>(), Arg.Any<double?>()).ThrowsAsync(new HttpRequestException());
        _app.Ctx.Services.AddSingleton(habitService);

        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        Assert.ThrowsAsync<HttpRequestException>(() => Ok(cut).ClickAsync(new MouseEventArgs()));

        Assert.Multiple(() =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(_recorded, Is.Empty);
        });
    }

    // The entry the timer completed is stored already, so the quantity is asked for without a time and without Cancel.
    [Test]
    public async Task AskQuantity_StoresTheQuantityOnThatEntryAndCannotBeCancelled()
    {
        await StartWith(CompletionTimePrompt.Always, DisplayMetric.Quantity);

        DateTime started = _pastDay.AddHours(7);
        await _app.Get<IHabitService>().AddTimeDone(_habit, started.AddMinutes(30));
        TimeModel stopped = _habit.TimesDone!.Single();

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await cut.InvokeAsync(() => cut.Instance.AskQuantity(_habit, stopped));

        Assert.Multiple(() =>
        {
            Assert.That(Title(cut), Is.EqualTo("Quantity"));
            Assert.That(cut.FindAll("#completion-modal-time"), Is.Empty);
            Assert.That(cut.FindAll("button[aria-label='Cancel']"), Is.Empty);
        });

        await cut.Find("div.modal").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        Assert.That(IsOpen(cut), Is.True);

        Quantity(cut).Change("4");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (started.AddMinutes(30), (DateTime?)started.AddMinutes(30), 4.0) }));
            Assert.That(stopped.Quantity, Is.EqualTo(4.0));
            Assert.That(_recorded, Is.EqualTo(new[] { _habit }));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Open_SavesTrapsAndMovesTheFocusToTheFirstField(bool askTime)
    {
        await StartWith(askTime ? CompletionTimePrompt.Always : CompletionTimePrompt.Never, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        await _app.JsInterop.Received(1).SaveFocus();
        await _app.JsInterop.Received(1).TrapFocus(Arg.Any<ElementReference>());
        await _app.JsInterop.Received(1).FocusElement(Arg.Is<ElementReference>(x => x.Id == (askTime ? cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputDate<TimeOnly?>>().Instance.Element!.Value.Id : cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputNumber<double>>().Instance.Element!.Value.Id)));
        await _app.JsInterop.DidNotReceive().RestoreFocus();
    }

    // On a touch screen a focused date or time field opens its picker by itself, so no date or time field gets the focus.
    [TestCase(CompletionTimePrompt.Always, Period.Day, DisplayMetric.Repetitions, "dialog")]
    [TestCase(CompletionTimePrompt.Always, Period.Week, DisplayMetric.Repetitions, "dialog")]
    [TestCase(CompletionTimePrompt.Always, Period.Month, DisplayMetric.Time, "dialog")]
    [TestCase(CompletionTimePrompt.Always, Period.Day, DisplayMetric.Quantity, "quantity")]
    [TestCase(CompletionTimePrompt.Always, Period.Year, DisplayMetric.Quantity, "quantity")]
    [TestCase(CompletionTimePrompt.Never, Period.Day, DisplayMetric.Quantity, "quantity")]
    public async Task Open_OnATouchScreen_FocusesTheQuantityFieldOrTheDialog(CompletionTimePrompt prompt, Period unit, DisplayMetric metric, string focused)
    {
        await StartWith(prompt, metric);
        _app.JsInterop.IsTouchScreen().Returns(true);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, unit, unit == Period.Day ? _pastDay : new DateTime(2025, 1, 6));

        ElementReference dialog = (ElementReference)_app.JsInterop.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(OpenHabitTracker.Blazor.IJsInterop.TrapFocus)).GetArguments()[0]!;
        string expected = focused == "dialog" ? dialog.Id : cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputNumber<double>>().Instance.Element!.Value.Id;

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(cut.Find("#completion-modal").GetAttribute("tabindex"), Is.EqualTo("-1"));
            await _app.JsInterop.Received(1).FocusElement(Arg.Is<ElementReference>(x => x.Id == expected));
            await _app.JsInterop.Received(1).FocusElement(Arg.Any<ElementReference>());
        });
    }

    [TestCase("OK")]
    [TestCase("Cancel")]
    [TestCase("Escape")]
    public async Task Close_RestoresTheFocusOnce(string how)
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        if (how == "OK")
            await Ok(cut).ClickAsync(new MouseEventArgs());
        else if (how == "Cancel")
            await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());
        else
            await cut.Find("div.modal").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        await _app.JsInterop.Received(1).RestoreFocus();
    }

    // A refresh replaces every model, and the completion goes to the one on screen.
    [Test]
    public async Task Ok_AfterARefresh_StoresOnTheHabitAndTheModelOnScreenHoldsIt()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        await _app.ClientState.RefreshState();

        HabitModel onScreen = _app.ClientState.Habits![_habit.Id];

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(onScreen, Is.Not.SameAs(_habit));
            Assert.That(await Stored(), Is.EqualTo(new[] { (_pastDay.AddHours(12), (DateTime?)_pastDay.AddHours(12), 5.0) }));
            Assert.That(onScreen.TimesDone!.Select(x => x.CompletedAt), Is.EqualTo(new DateTime?[] { _pastDay.AddHours(12) }));
            Assert.That(onScreen.LastTimeDoneAt, Is.EqualTo(_pastDay.AddHours(12)));
            Assert.That(_recorded, Is.EqualTo(new[] { onScreen }));
        });
    }

    [Test]
    public async Task Ok_HabitDeletedWhileOpen_StoresNothingAndCloses()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        await _app.Get<IHabitService>().DeleteHabit(_habit);

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(await Stored(), Is.Empty);
            Assert.That(_recorded, Is.Empty);
        });
    }

    [Test]
    public async Task Ok_HabitGoneFromTheStoreWhileOpen_StoresNothingAndCloses()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        await _app.Store.RemoveHabit(_habit.Id);
        await _app.ClientState.RefreshState();

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(await Stored(), Is.Empty);
            Assert.That(_recorded, Is.Empty);
        });
    }

    // After a sign-in or a sign-out the same id names a habit of another store.
    [Test]
    public async Task Ok_DataLocationChangedWhileOpen_StoresNothing()
    {
        // ClientState takes every registered store; the remote one, registered last, is also what Store resolves.
        IDataAccess remote = Substitute.For<IDataAccess>();
        remote.DataLocation.Returns(DataLocation.Remote);
        _app.Ctx.Services.AddScoped(_ => remote);

        await _app.Get<LocalDataAccess>().Initialize();

        await StartWith(CompletionTimePrompt.Always);

        remote.GetUsers().Returns(Task.FromResult<IReadOnlyList<UserEntity>>([new UserEntity { Id = 1, UserName = "remote" }]));
        remote.GetSettings().Returns(Task.FromResult<IReadOnlyList<SettingsEntity>>([new SettingsEntity { Id = 1, CompletionTimePrompt = CompletionTimePrompt.Always }]));
        remote.GetCategories().Returns(Task.FromResult<IReadOnlyList<CategoryEntity>>([]));
        remote.GetHabits().Returns(Task.FromResult<IReadOnlyList<HabitEntity>>([new HabitEntity { Id = _habit.Id, Title = "Another", RepeatCount = 1, RepeatInterval = 1 }]));
        remote.GetTimes().Returns(Task.FromResult<IReadOnlyList<TimeEntity>>([]));
        remote.GetNotes().Returns(Task.FromResult<IReadOnlyList<NoteEntity>>([]));
        remote.GetTasks().Returns(Task.FromResult<IReadOnlyList<TaskEntity>>([]));

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);

        await _app.ClientState.SetDataLocationAndRefresh(DataLocation.Remote);

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(await _app.Get<LocalDataAccess>().GetTimes(_habit.Id), Is.Empty);
            await remote.DidNotReceive().AddTime(Arg.Any<TimeEntity>());
            Assert.That(_recorded, Is.Empty);
        });
    }

    [TestCase(CompletionTimePrompt.Never, false)]
    [TestCase(CompletionTimePrompt.PastDays, false)]
    [TestCase(CompletionTimePrompt.Always, true)]
    public async Task MarkAsDone_AsksForTheTimeOnlyWhenAlways(CompletionTimePrompt prompt, bool asks)
    {
        await StartWith(prompt);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        DateTime before = DateTime.Now;
        await MarkAsDone(cut, _habit);
        DateTime after = DateTime.Now;

        if (!asks)
        {
            List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

            Assert.Multiple(() =>
            {
                Assert.That(IsOpen(cut), Is.False);
                Assert.That(stored.Single().CompletedAt, Is.InRange(before, after));
                Assert.That(_recorded, Is.EqualTo(new[] { _habit }));
            });

            return;
        }

        Assert.Multiple(() =>
        {
            Assert.That(Title(cut), Is.EqualTo("Today"));
            Assert.That(Time(cut).GetAttribute("value"), Is.AnyOf(Minute(before), Minute(after)));
        });

        Time(cut).Change("00:00");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (DateTime.Today, (DateTime?)DateTime.Today, 5.0) }));
    }

    // A running entry ends with the timer's own end, so no time is asked for, and no second entry is added.
    [TestCase(DisplayMetric.Repetitions)]
    [TestCase(DisplayMetric.Quantity)]
    public async Task MarkAsDone_WithARunningEntry_CompletesItWithoutATime(DisplayMetric metric)
    {
        await StartWith(CompletionTimePrompt.Always, metric);

        await _app.Get<IHabitService>().Start(_habit);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await MarkAsDone(cut, _habit);

        if (metric == DisplayMetric.Quantity)
        {
            Assert.Multiple(() =>
            {
                Assert.That(cut.FindAll("#completion-modal-time"), Is.Empty);
                Assert.That(Title(cut), Is.EqualTo("Quantity"));
            });

            Quantity(cut).Change("2");
            await Ok(cut).ClickAsync(new MouseEventArgs());
        }

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That(stored[0].CompletedAt, Is.Not.Null);
            Assert.That(stored[0].Quantity, Is.EqualTo(metric == DisplayMetric.Quantity ? 2.0 : 5.0));
        });
    }

    [Test]
    public async Task MarkAsDone_QuantityAlone_StoresTheQuantityAtNow()
    {
        await StartWith(CompletionTimePrompt.PastDays, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await MarkAsDone(cut, _habit);

        Assert.That(cut.FindAll("#completion-modal-time"), Is.Empty);

        Quantity(cut).Change("1.5");

        DateTime before = DateTime.Now;
        await Ok(cut).ClickAsync(new MouseEventArgs());
        DateTime after = DateTime.Now;

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That(stored.Single().CompletedAt, Is.InRange(before, after));
            Assert.That(stored.Single().Quantity, Is.EqualTo(1.5));
        });
    }

    [Test]
    public async Task Record_TimeHabitWithADuration_StartsTheDurationBeforeTheChosenTimeWithinTheDay()
    {
        await StartWith(CompletionTimePrompt.Always, DisplayMetric.Time, habit: x => x.Duration = new TimeOnly(0, 30));

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, _pastDay);
        Time(cut).Change("09:15");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Record(cut, _habit, _pastDay.AddDays(-1));
        Time(cut).Change("00:10");
        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[]
        {
            (_pastDay.AddHours(8).AddMinutes(45), (DateTime?)_pastDay.AddHours(9).AddMinutes(15), 5.0),
            (_pastDay.AddDays(-1), (DateTime?)_pastDay.AddDays(-1).AddMinutes(10), 5.0)
        }));
    }

    // --- The day of a week, month or year ---

    private static Task Record(IRenderedComponent<CompletionModalComponent> cut, HabitModel habit, Period unit, DateTime start) => cut.InvokeAsync(() => cut.Instance.Record(habit, unit, start));

    private static IElement Date(IRenderedComponent<CompletionModalComponent> cut) => cut.Find("#completion-modal-date");

    // Week 10 of 2025, March 2025 and 2024: their first day, their middle day and their last day.
    private static readonly object[] _pastPeriods =
    [
        new object[] { Period.Week, new DateTime(2025, 3, 3), new DateTime(2025, 3, 6), new DateTime(2025, 3, 9), "W10, 3/3/2025 - 3/9/2025" },
        new object[] { Period.Month, new DateTime(2025, 3, 1), new DateTime(2025, 3, 15), new DateTime(2025, 3, 31), "March 2025" },
        new object[] { Period.Year, new DateTime(2024, 1, 1), new DateTime(2024, 7, 1), new DateTime(2024, 12, 31), "2024" }
    ];

    private static DateTime PeriodOf(Period unit, DateTime day) => unit switch
    {
        Period.Week => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        Period.Month => new DateTime(day.Year, day.Month, 1),
        _ => new DateTime(day.Year, 1, 1)
    };

    private static DateTime Next(Period unit, DateTime start) => unit switch
    {
        Period.Week => start.AddDays(7),
        Period.Month => start.AddMonths(1),
        _ => start.AddYears(1)
    };

    [TestCaseSource(nameof(_pastPeriods))]
    public async Task Record_PastPeriodWithTheTimeAsked_ShowsTheDateOfItsMiddleDayWithinThePeriod(Period unit, DateTime first, DateTime middle, DateTime last, string title)
    {
        await StartWith(CompletionTimePrompt.PastDays);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, unit, first);

        Assert.Multiple(() =>
        {
            Assert.That(Title(cut), Is.EqualTo(title));
            Assert.That(Date(cut).GetAttribute("value"), Is.EqualTo(middle.ToString("yyyy-MM-dd")));
            Assert.That(Date(cut).GetAttribute("min"), Is.EqualTo(first.ToString("yyyy-MM-dd")));
            Assert.That(Date(cut).GetAttribute("max"), Is.EqualTo(last.ToString("yyyy-MM-dd")));
            Assert.That(Time(cut).GetAttribute("value"), Is.EqualTo("12:00:00"));
            Assert.That(Time(cut).HasAttribute("max"), Is.False);
            Assert.That(cut.FindAll("label[for='completion-modal-date']").Select(x => x.TextContent), Is.EqualTo(new[] { "Date" }));
        });
    }

    [TestCaseSource(nameof(_pastPeriods))]
    public async Task Record_PastPeriodOfAHabitWithAPlannedTime_StartsOnThePlannedTime(Period unit, DateTime first, DateTime middle, DateTime last, string title)
    {
        await StartWith(CompletionTimePrompt.PastDays, habit: x => x.PlannedTime = new TimeOnly(18, 30));

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, unit, first);

        Assert.That(Time(cut).GetAttribute("value"), Is.EqualTo("18:30:00"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (middle.AddHours(18).AddMinutes(30), (DateTime?)middle.AddHours(18).AddMinutes(30), 5.0) }));
    }

    // The current period starts on today, at the minute the dialog opened, and the date goes up to today only.
    [TestCase(Period.Week)]
    [TestCase(Period.Month)]
    [TestCase(Period.Year)]
    public async Task Record_CurrentPeriodAlways_StartsOnTodayAndStoresTheMomentItOpened(Period unit)
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        DateTime before = DateTime.Now;
        await Record(cut, _habit, unit, PeriodOf(unit, before));
        DateTime after = DateTime.Now;

        Assume.That(after.Date, Is.EqualTo(before.Date), "midnight passed during the test");

        string today = before.ToString("yyyy-MM-dd");
        string min = PeriodOf(unit, before).ToString("yyyy-MM-dd");
        string dateValue = Date(cut).GetAttribute("value")!;
        string max = Date(cut).GetAttribute("max")!;
        string dateMin = Date(cut).GetAttribute("min")!;
        string? timeMax = Time(cut).GetAttribute("max");

        await Ok(cut).ClickAsync(new MouseEventArgs());

        List<(DateTime StartedAt, DateTime? CompletedAt, double Quantity)> stored = await Stored();

        Assert.Multiple(() =>
        {
            Assert.That((dateValue, dateMin, max), Is.EqualTo((today, min, today)));
            Assert.That(timeMax, Is.AnyOf(before.ToString("HH:mm"), after.ToString("HH:mm")));
            Assert.That(stored.Single().CompletedAt, Is.InRange(before, after));
        });
    }

    private static IEnumerable<TestCaseData> PromptCases()
    {
        foreach (Period unit in new[] { Period.Week, Period.Month, Period.Year })
        {
            yield return new TestCaseData(unit, CompletionTimePrompt.Never, new[] { false, false, false });
            yield return new TestCaseData(unit, CompletionTimePrompt.PastDays, new[] { true, false, false });
            yield return new TestCaseData(unit, CompletionTimePrompt.Always, new[] { true, true, false });
        }
    }

    // The period before, the current one and the next one; nothing opens for the next one, and nothing is stored there.
    [TestCaseSource(nameof(PromptCases))]
    public async Task Record_EachValue_AsksForThePeriodsItSays(Period unit, CompletionTimePrompt prompt, bool[] asks)
    {
        await StartWith(prompt);

        DateTime today = DateTime.Today;
        DateTime current = PeriodOf(unit, today);

        List<bool> asked = [];
        List<int> stored = [];

        foreach (DateTime start in new[] { PeriodOf(unit, current.AddDays(-1)), current, Next(unit, current) })
        {
            IRenderedComponent<CompletionModalComponent> cut = Render();

            await Record(cut, _habit, unit, start);

            asked.Add(cut.FindAll("#completion-modal-date").Count == 1);
            stored.Add((await Stored()).Count);
        }

        Assume.That(DateTime.Today, Is.EqualTo(today), "midnight passed during the test");

        Assert.Multiple(() =>
        {
            Assert.That(asked, Is.EqualTo(asks));
            Assert.That(stored[^1], Is.EqualTo(stored[^2]), "the next period");
        });
    }

    [TestCase(Period.Week)]
    [TestCase(Period.Year)]
    public async Task Record_PeriodWithTheQuantityAlone_AsksForNoDate(Period unit)
    {
        await StartWith(CompletionTimePrompt.Never, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, unit, new DateTime(2024, 1, 1));

        Assert.Multiple(() =>
        {
            Assert.That(IsOpen(cut), Is.True);
            Assert.That(cut.FindAll("#completion-modal-date"), Is.Empty);
            Assert.That(cut.FindAll("#completion-modal-time"), Is.Empty);
            Assert.That(Title(cut), Is.EqualTo("Quantity"));
        });
    }

    [Test]
    public async Task Record_DayWithTheTimeAsked_AsksForNoDate()
    {
        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Day, _pastDay);

        Assert.That(cut.FindAll("#completion-modal-date"), Is.Empty);
    }

    [TestCase("", "", 2025, 3, 6, 12, 0)]
    [TestCase("2025-03-04", "", 2025, 3, 4, 12, 0)]
    [TestCase("", "09:15", 2025, 3, 6, 9, 15)]
    [TestCase("2025-03-08", "07:45", 2025, 3, 8, 7, 45)]
    [TestCase("2025-03-03", "00:00", 2025, 3, 3, 0, 0)]
    [TestCase("2025-03-09", "23:59", 2025, 3, 9, 23, 59)]
    public async Task Ok_DateOrTimeChangedOrNot_StoresTheChosenMoment(string date, string time, int year, int month, int day, int hour, int minute)
    {
        await StartWith(CompletionTimePrompt.PastDays);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Week, new DateTime(2025, 3, 3));

        if (date != "")
            Date(cut).Change(date);

        if (time != "")
            Time(cut).Change(time);

        await Ok(cut).ClickAsync(new MouseEventArgs());

        DateTime expected = new(year, month, day, hour, minute, 0);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.EqualTo(new[] { (expected, (DateTime?)expected, 5.0) }));
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(_recorded, Is.EqualTo(new[] { _habit }));
        });
    }

    // The day before the period, the day after it, an empty date, and in the current year a day after today.
    [TestCase("2025-03-02")]
    [TestCase("2025-03-10")]
    [TestCase("")]
    public async Task Ok_DateOutsideThePeriod_StoresNothingUntilADayOfThePeriodIsChosen(string date)
    {
        await StartWith(CompletionTimePrompt.PastDays);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Week, new DateTime(2025, 3, 3));

        Date(cut).Change(date);

        (string? Class, string? Invalid, string? Disabled) state = (Date(cut).GetAttribute("class"), Date(cut).GetAttribute("aria-invalid"), Ok(cut).GetAttribute("aria-disabled"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        int storedWhileInvalid = (await Stored()).Count;
        bool openWhileInvalid = IsOpen(cut);

        Date(cut).Change("2025-03-05");
        (string? Invalid, string? Disabled) valid = (Date(cut).GetAttribute("aria-invalid"), Ok(cut).GetAttribute("aria-disabled"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(state.Class, Does.Contain("is-invalid"));
            Assert.That((state.Invalid, state.Disabled), Is.EqualTo(("true", "true")));
            Assert.That((storedWhileInvalid, openWhileInvalid), Is.EqualTo((0, true)));
            Assert.That(valid, Is.EqualTo(("false", "false")));
            Assert.That(await Stored(), Is.EqualTo(new[] { (new DateTime(2025, 3, 5, 12, 0, 0), (DateTime?)new DateTime(2025, 3, 5, 12, 0, 0), 5.0) }));
        });
    }

    [Test]
    public async Task Ok_DayAfterTodayInTheCurrentYear_StoresNothing()
    {
        DateTime today = DateTime.Today;

        Assume.That(today.Month != 12 || today.Day != 31, "the year has no day after today");

        await StartWith(CompletionTimePrompt.Always);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Year, new DateTime(today.Year, 1, 1));

        Date(cut).Change(today.AddDays(1).ToString("yyyy-MM-dd"));

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(Date(cut).GetAttribute("aria-invalid"), Is.EqualTo("true"));
            Assert.That(await Stored(), Is.Empty);
            Assert.That(IsOpen(cut), Is.True);
        });
    }

    [Test]
    public async Task Ok_DateTimeAndQuantity_StoresAllThree()
    {
        await StartWith(CompletionTimePrompt.PastDays, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Month, new DateTime(2025, 3, 1));

        Date(cut).Change("2025-03-04");
        Time(cut).Change("06:30");
        Quantity(cut).Change("2.5");

        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (new DateTime(2025, 3, 4, 6, 30, 0), (DateTime?)new DateTime(2025, 3, 4, 6, 30, 0), 2.5) }));
    }

    [TestCase("Cancel")]
    [TestCase("Escape")]
    public async Task Close_AfterChangingDateTimeAndQuantity_StoresNothing(string how)
    {
        await StartWith(CompletionTimePrompt.PastDays, DisplayMetric.Quantity);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Month, new DateTime(2025, 3, 1));

        Date(cut).Change("2025-03-04");
        Time(cut).Change("06:30");
        Quantity(cut).Change("2.5");

        if (how == "Cancel")
            await cut.Find("button[aria-label='Cancel']").ClickAsync(new MouseEventArgs());
        else
            await cut.Find("div.modal").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Stored(), Is.Empty);
            Assert.That(IsOpen(cut), Is.False);
            Assert.That(_recorded, Is.Empty);
        });
    }

    [Test]
    public async Task Open_PeriodWithTheTimeAsked_FocusesTheDateAndEnterInItPressesOk()
    {
        await StartWith(CompletionTimePrompt.PastDays);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Week, new DateTime(2025, 3, 3));

        string dateId = cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputDate<DateTime?>>().Instance.Element!.Value.Id!;

        await Date(cut).KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        await Assert.MultipleAsync(async () =>
        {
            await _app.JsInterop.Received(1).FocusElement(Arg.Is<ElementReference>(x => x.Id == dateId));
            await _app.JsInterop.Received(1).FocusAndClick(Arg.Any<ElementReference>());
        });

        await Ok(cut).ClickAsync(new MouseEventArgs());

        await _app.JsInterop.Received(1).RestoreFocus();
    }

    // The dialog holds the period it was opened for.
    [Test]
    public async Task Ok_RepeatPeriodChangedWhileOpen_StoresInThePeriodItWasOpenedFor()
    {
        await StartWith(CompletionTimePrompt.PastDays, habit: x => x.RepeatPeriod = Period.Week);

        IRenderedComponent<CompletionModalComponent> cut = Render();

        await Record(cut, _habit, Period.Week, new DateTime(2025, 3, 3));

        _habit.RepeatPeriod = Period.Month;

        await Ok(cut).ClickAsync(new MouseEventArgs());

        Assert.That(await Stored(), Is.EqualTo(new[] { (new DateTime(2025, 3, 6, 12, 0, 0), (DateTime?)new DateTime(2025, 3, 6, 12, 0, 0), 5.0) }));
    }
}
