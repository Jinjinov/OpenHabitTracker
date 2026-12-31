using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Layout;
using OpenHabitTracker.Blazor.Pages;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.UnitTests.Components;

// The habits page inside Main while the day changes. The clock is moved by hand, and never waits for the real one.
[TestFixture]
public class NewDayTests
{
    private static readonly DateTime _lastEvening = new(2027, 3, 31, 23, 58, 0);

    private AppTestContext _app = null!;

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();

        _app.Ctx.Services.AddSingleton(Substitute.For<INavBarFragment>());
        _app.JsInterop.GetWindowDimensions().Returns(new Dimensions { Width = 400, Height = 900 });
        _app.JsInterop.GetElementDimensions(Arg.Any<ElementReference>()).Returns(Task.FromResult(new Dimensions { Width = 300, Height = 800 }));
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private async Task<IRenderedComponent<Main>> RenderHabitsAt(DateTime now)
    {
        // Moves the clock without its timers, also into the past.
        SetClock(now);

        ClientState clientState = await _app.Start();
        await clientState.AddUserData([new CategoryModel { Title = "Health", Habits = [new() { Title = "Run", CreatedAt = now.AddDays(-30), TimesDone = [] }] }]);

        IRenderedComponent<Main> cut = _app.Ctx.Render<Main>(parameters => parameters.Add(p => p.ChildContent, (RenderFragment)(builder =>
        {
            builder.OpenComponent<Habits>(0);
            builder.CloseComponent();
        })));

        cut.WaitForElement("[data-habits-step-6] [role='gridcell']");

        return cut;
    }

    private void SetClock(DateTime local) => _app.Clock.AdjustTime(new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, _app.Clock.LocalTimeZone)));

    private static IElement LastCell(IRenderedComponent<Main> cut) => cut.FindAll("[data-habits-step-6] [role='gridcell']").Last();

    private static string LastDay(IRenderedComponent<Main> cut) => LastCell(cut).QuerySelector(".oht-cell-date")!.TextContent;

    private static Task BecomeVisible(IRenderedComponent<Main> cut) => cut.InvokeAsync(() => cut.Instance.OnBecameVisible());

    // The watch sets its next timer on another thread, so the clock moves a minute at a time until it is seen.
    private void PassMinutesUntil(Func<bool> condition)
    {
        bool reached = SpinWait.SpinUntil(() =>
        {
            if (condition())
                return true;

            _app.Clock.Advance(TimeSpan.FromMinutes(1));

            return false;
        }, TimeSpan.FromSeconds(10));

        Assert.That(reached, Is.True, "The page did not follow the clock");
    }

    private static void AssertEndsOnToday(IRenderedComponent<Main> cut, string day)
    {
        Assert.Multiple(() =>
        {
            Assert.That(LastDay(cut), Is.EqualTo(day));
            Assert.That(cut.FindAll("[data-habits-step-6] .oht-today").Single().QuerySelector(".oht-cell-date")!.TextContent, Is.EqualTo(day));
        });
    }

    [Test]
    public async Task Midnight_TheStripEndsOnTheNewDay_AndSoItDoesAfterTheNextOne()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);

        AssertEndsOnToday(cut, "31");

        PassMinutesUntil(() => LastDay(cut) != "31");

        AssertEndsOnToday(cut, "1");

        SetClock(new DateTime(2027, 4, 1, 23, 58, 0));

        PassMinutesUntil(() => LastDay(cut) != "1");

        AssertEndsOnToday(cut, "2");
    }

    // In Havana the clock goes from 23:59:59 on March 7 to 01:00 on March 8, so that day has no midnight.
    [Test]
    public async Task MidnightSkippedByDaylightSaving_TheStripEndsOnTheNewDay()
    {
        _app.Clock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/Havana"));

        IRenderedComponent<Main> cut = await RenderHabitsAt(new DateTime(2026, 3, 7, 23, 58, 0));

        AssertEndsOnToday(cut, "7");

        PassMinutesUntil(() => LastDay(cut) != "7");

        AssertEndsOnToday(cut, "8");
    }

    [Test]
    public async Task BecameVisible_OnANewDay_TheStripEndsOnIt()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);

        SetClock(new DateTime(2027, 4, 3, 7, 0, 0));
        Assert.That(LastDay(cut), Is.EqualTo("31"), "Only the return to the app may redraw it here");

        await BecomeVisible(cut);

        AssertEndsOnToday(cut, "3");
    }

    [Test]
    public async Task BecameVisible_OnTheSameDay_DrawsNothing()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(new DateTime(2027, 3, 31, 8, 0, 0));
        int renders = cut.RenderCount;

        SetClock(new DateTime(2027, 3, 31, 23, 0, 0));
        await BecomeVisible(cut);

        Assert.That(cut.RenderCount, Is.EqualTo(renders));
        await _app.JsInterop.DidNotReceive().IsEditing();
    }

    // A second return on the same new day finds the page already drawn for it.
    [Test]
    public async Task BecameVisible_TwiceOnANewDay_DrawsOnce()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);

        SetClock(new DateTime(2027, 4, 1, 7, 0, 0));
        await BecomeVisible(cut);
        int renders = cut.RenderCount;

        await BecomeVisible(cut);

        Assert.That(cut.RenderCount, Is.EqualTo(renders));
    }

    // The timer and the return to the app both ask the page before either has drawn it.
    [Test]
    public async Task BecameVisible_WhileTheFirstCheckWaitsForThePage_DrawsOnce()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);
        _app.CultureTarget.ClearReceivedCalls();

        TaskCompletionSource<bool> answer = new();
        _app.JsInterop.IsEditing().Returns(_ => new ValueTask<bool>(answer.Task));

        SetClock(new DateTime(2027, 4, 1, 7, 0, 0));
        Task first = BecomeVisible(cut);
        Task second = BecomeVisible(cut);
        answer.SetResult(false);
        await Task.WhenAll(first, second);

        AssertEndsOnToday(cut, "1");

        // Every redraw for a new day sets the language once.
        _app.CultureTarget.ReceivedWithAnyArgs(1).Apply(default!, default!);
    }

    [Test]
    public async Task ClockSetBack_TheStripEndsOnTheEarlierDay()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);

        SetClock(new DateTime(2027, 3, 29, 12, 0, 0));
        await BecomeVisible(cut);

        AssertEndsOnToday(cut, "29");
    }

    [Test]
    public async Task Midnight_WhileSomethingIsTyped_WaitsUntilItIsDone()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);
        bool editing = true;
        int asked = 0;
        _app.JsInterop.IsEditing().Returns(_ =>
        {
            Interlocked.Increment(ref asked);
            return ValueTask.FromResult(editing);
        });

        PassMinutesUntil(() => Volatile.Read(ref asked) > 1);

        Assert.That(LastDay(cut), Is.EqualTo("31"));

        editing = false;

        PassMinutesUntil(() => LastDay(cut) != "31");

        AssertEndsOnToday(cut, "1");
    }

    // The connection of a self-hosted page can drop and come back.
    [Test]
    public async Task Midnight_ThePageCannotBeAsked_TheNextCheckTriesAgain()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);
        int asked = 0;
        _app.JsInterop.IsEditing().Returns(_ => Interlocked.Increment(ref asked) switch
        {
            1 => ValueTask.FromException<bool>(new JSDisconnectedException("gone")),
            2 => ValueTask.FromException<bool>(new TaskCanceledException()),
            _ => ValueTask.FromResult(false)
        });

        PassMinutesUntil(() => LastDay(cut) != "31");

        AssertEndsOnToday(cut, "1");
        Assert.That(asked, Is.EqualTo(3));
    }

    // The streak was counted on the day before. 99 stands for it, because the habit reads the real clock when it counts.
    [Test]
    public async Task NewDay_CountsTheStreaksAgain()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);
        HabitModel habit = _app.ClientState.Habits!.Values.Single();
        habit.CurrentStreak = new Streak { Count = 99, From = _lastEvening, To = _lastEvening };

        // on the same day it stays
        await BecomeVisible(cut);
        Assert.That(habit.CurrentStreak?.Count, Is.EqualTo(99));

        SetClock(new DateTime(2027, 4, 1, 7, 0, 0));
        await BecomeVisible(cut);

        Assert.That(habit.CurrentStreak, Is.Null);
    }

    // Without it the dates of the page would be written in the device's language.
    [Test]
    public async Task NewDay_SetsTheLanguageOfTheAppBeforeItDraws()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);
        _app.CultureTarget.ClearReceivedCalls();

        SetClock(new DateTime(2027, 4, 1, 7, 0, 0));
        await BecomeVisible(cut);

        _app.CultureTarget.ReceivedWithAnyArgs(1).Apply(default!, default!);
    }

    [Test]
    public async Task PageGone_TheDayIsNotWatchedAnyMore()
    {
        IRenderedComponent<Main> cut = await RenderHabitsAt(_lastEvening);
        Main main = cut.Instance;
        int asked = 0;
        _app.JsInterop.IsEditing().Returns(_ =>
        {
            Interlocked.Increment(ref asked);
            return ValueTask.FromResult(false);
        });
        _app.CultureTarget.ClearReceivedCalls();

        await _app.Ctx.DisposeComponentsAsync();

        // As many minutes as the other tests need several times over.
        SpinWait.SpinUntil(() =>
        {
            _app.Clock.Advance(TimeSpan.FromMinutes(1));
            return Volatile.Read(ref asked) > 0;
        }, TimeSpan.FromMilliseconds(300));

        Assert.That(asked, Is.Zero);

        // A return to the app can still be on its way when the page goes.
        await main.OnBecameVisible();

        _app.CultureTarget.DidNotReceiveWithAnyArgs().Apply(default!, default!);
    }

    [Test]
    public async Task Start_SubscribesUnderItsOwnName()
    {
        await RenderHabitsAt(_lastEvening);

        await _app.JsInterop.Received(1).SetVisibleAction("Main", Arg.Any<object>());
    }
}
