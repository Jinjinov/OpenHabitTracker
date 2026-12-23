using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.Settings;

// The example theme on the classes it is built on, so a class change that breaks it fails here before Themes.md shows a broken example.
[TestFixture]
public class ExampleThemeTests : BaseTest
{
    // Playwright fills the properties of a type it creates without arguments.
    private sealed class Box
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Right { get; set; }
        public double Bottom { get; set; }
        public double Width { get; set; }
    }

    private Task<Box> BoxAsync(string selector) => Page.Locator(selector).First.EvaluateAsync<Box>("""
        element => {
            const r = element.getBoundingClientRect();
            return { left: r.left, top: r.top, right: r.right, bottom: r.bottom, width: r.width };
        }
        """);

    private Task<string> StyleAsync(string selector, string property) =>
        Page.Locator(selector).First.EvaluateAsync<string>("(element, property) => getComputedStyle(element)[property]", property);

    private async Task StartWithTheExampleAsync(int width)
    {
        await Page.SetViewportSizeAsync(width, 1080);
        await GotoAsync();
        await LoadExamplesViaUiAsync();

        await OpenSidebarAsync("bi-database");
        await Page.Locator("[data-data-step-2]").ClickAsync();
        await Expect(Page.Locator("style#custom-theme")).ToHaveCountAsync(1);
        await CloseSidebarAsync();

        await NavigateToAsync("[data-main-step-5]");
    }

    private async Task OpenFirstHabitAsync()
    {
        await Page.Locator("[data-habits-step-2]").First.ClickAsync();
        await Expect(Page.Locator(".oht-habit-detail")).ToBeVisibleAsync();
    }

    [TestCase(384)]
    [TestCase(1920)]
    public async Task Rows_AreCards_DoneDaysAreCircles_AndTodayHasItsRing(int width)
    {
        await StartWithTheExampleAsync(width);

        // A done day of its own, whatever history the examples hold.
        ILocator today = Page.Locator(".oht-row-calendar .oht-cell.oht-today").First;
        await today.ClickAsync();
        await Expect(Page.Locator(".oht-row-calendar .oht-cell.oht-done")).Not.ToHaveCountAsync(0);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await StyleAsync(".oht-habit-row", "borderRadius"), Is.EqualTo("14px"));
            Assert.That(await StyleAsync(".oht-row-calendar .oht-cell.oht-done", "borderRadius"), Is.EqualTo("50%"));
            Assert.That(await StyleAsync(".oht-row-calendar .oht-cell.oht-today", "boxShadow"), Does.Contain("rgb").And.Not.EqualTo("none"));
            Assert.That(await StyleAsync(".oht-row-calendar .oht-cell:not(.oht-today, .oht-selected)", "boxShadow"), Is.EqualTo("none"));
        });
    }

    [TestCase(384)]
    [TestCase(1920)]
    public async Task Close_SitsInsideTheDetailsTopCorner(int width)
    {
        await StartWithTheExampleAsync(width);
        await OpenFirstHabitAsync();

        Box detail = await BoxAsync(".oht-habit-detail");
        Box close = await BoxAsync(".oht-close-button");

        Assert.Multiple(() =>
        {
            Assert.That(close.Top, Is.GreaterThanOrEqualTo(detail.Top).And.LessThan(detail.Top + 40), "Close is not at the top of the detail");
            Assert.That(close.Right, Is.LessThanOrEqualTo(detail.Right).And.GreaterThan(detail.Right - 40), "Close is not at the right edge of the detail");
            Assert.That(close.Width, Is.EqualTo(38).Within(0.5), "Close is not the square cross");
        });
    }

    // Start and Repeat are both half-width fields, so Repeat stands beside Start only where the detail has two columns.
    // The fields of a line align to its bottom, so a line of two fields of different heights has two tops.
    [TestCase(384, false, false)]
    [TestCase(1280, true, false)]
    [TestCase(1920, false, true)]
    public async Task Detail_HasTwoColumnsOnlyWhereItIsWideEnough(int width, bool sidebarOpen, bool twoColumns)
    {
        await StartWithTheExampleAsync(width);
        await OpenFirstHabitAsync();

        if (sidebarOpen)
            await OpenSidebarAsync("bi-gear");

        Box frame = await BoxAsync(".oht-detail-frame");
        Box start = await BoxAsync(".oht-habit-detail > .oht-field-start");
        Box repeat = await BoxAsync(".oht-habit-detail > .oht-field-repeat");

        Assert.Multiple(() =>
        {
            Assert.That(repeat.Left > start.Left, Is.EqualTo(twoColumns), $"Start and Repeat start at {start.Left} and {repeat.Left}, in a detail {frame.Width} px wide");
            Assert.That(frame.Width > 800, Is.EqualTo(twoColumns), $"The detail is {frame.Width} px wide");
        });
    }

    // The dialog sits inside the detail and its frame, so a rule there that makes either the box of fixed elements,
    // a transform or a filter among them, would shrink the dialog into the detail.
    [Test]
    public async Task CompletionDialog_OpenedInTheDetail_StillCoversTheWindow()
    {
        await StartWithTheExampleAsync(1920);

        await OpenSidebarAsync("bi-gear");
        await Page.Locator("select[aria-label='Ask for the completion time']").SelectOptionAsync("Always");
        await CloseSidebarAsync();

        await OpenFirstHabitAsync();
        await Page.Locator(".oht-detail-calendar .oht-cell.oht-today").ClickAsync();
        await Page.Locator(".oht-habit-detail button[aria-label='Increase']").ClickAsync();

        await Expect(Page.Locator(".oht-habit-detail .oht-completion-dialog")).ToBeVisibleAsync();

        Box dialog = await BoxAsync(".oht-completion-dialog");
        double window = await Page.EvaluateAsync<double>("() => document.documentElement.clientWidth");

        Assert.That((dialog.Left, dialog.Top, dialog.Width), Is.EqualTo((0d, 0d, window)));
    }
}
