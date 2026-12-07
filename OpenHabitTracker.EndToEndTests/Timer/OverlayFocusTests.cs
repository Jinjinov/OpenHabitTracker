namespace OpenHabitTracker.EndToEndTests.Timer;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The focus functions of jsInterop.js that the timer overlays use, on elements of their own:
// an overlay, the button that had the focus, a field that tries to take it, and a fallback.
[TestFixture]
public class OverlayFocusTests : BaseTest
{
    private const string Module = "await import('/_content/OpenHabitTracker.Blazor/jsInterop.js')";

    [SetUp]
    public async Task SetUp()
    {
        await GotoAsync();

        await Page.EvaluateAsync("""
            () => {
                const add = (tag, id) => {
                    const element = document.createElement(tag);
                    element.id = id;
                    element.tabIndex = -1;
                    document.body.appendChild(element);
                    return element;
                };
                add('div', 'test-overlay');
                add('button', 'test-button');
                add('input', 'test-field');
                add('div', 'test-fallback');
                document.getElementById('test-button').focus();
            }
            """);
    }

    private async Task<string> Focused() => await Page.EvaluateAsync<string>("() => document.activeElement.id");

    private async Task Run(string body) => await Page.EvaluateAsync($"async () => {{ const module = {Module}; {body} }}");

    [Test]
    public async Task HoldFocus_FocusesTheOverlay()
    {
        await Run("module.holdFocus(document.getElementById('test-overlay'));");

        Assert.That(await Focused(), Is.EqualTo("test-overlay"));
    }

    // Like the quantity dialog opening under the alarm.
    [Test]
    public async Task HoldFocus_AnotherElementTakingTheFocus_GivesItBackToTheOverlay()
    {
        await Run("module.holdFocus(document.getElementById('test-overlay')); document.getElementById('test-field').focus();");

        Assert.That(await Focused(), Is.EqualTo("test-overlay"));
    }

    [Test]
    public async Task ReleaseFocus_AfterAnotherElementTriedToTakeIt_GivesItToThatElement()
    {
        await Run("module.holdFocus(document.getElementById('test-overlay')); document.getElementById('test-field').focus(); module.releaseFocus('#test-fallback');");

        Assert.That(await Focused(), Is.EqualTo("test-field"));
    }

    [Test]
    public async Task ReleaseFocus_GivesItBackToTheElementThatHadIt()
    {
        await Run("module.holdFocus(document.getElementById('test-overlay')); module.releaseFocus('#test-fallback');");

        Assert.That(await Focused(), Is.EqualTo("test-button"));
    }

    // Like the Start button, which the timer's buttons replace.
    [Test]
    public async Task ReleaseFocus_TheElementThatHadItIsGone_GivesItToTheFallback()
    {
        await Run("module.holdFocus(document.getElementById('test-overlay')); document.getElementById('test-button').remove(); module.releaseFocus('#test-fallback');");

        Assert.That(await Focused(), Is.EqualTo("test-fallback"));
    }

    // The dim overlay replaced by the alarm overlay at the end: the focus goes back past both to what had it first.
    [Test]
    public async Task HoldFocus_ASecondOverlay_KeepsWhereTheFocusGoesBack()
    {
        await Run("""
            const second = document.createElement('div');
            second.id = 'test-second';
            second.tabIndex = -1;
            document.body.appendChild(second);
            module.holdFocus(document.getElementById('test-overlay'));
            document.getElementById('test-overlay').remove();
            module.holdFocus(second);
            """);

        string held = await Focused();

        await Run("document.getElementById('test-second').remove(); module.releaseFocus('#test-fallback');");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(held, Is.EqualTo("test-second"));
            Assert.That(await Focused(), Is.EqualTo("test-button"));
        });
    }

    [Test]
    public async Task FocusAfterRelease_GoesWhereverItIsMoved()
    {
        await Run("module.holdFocus(document.getElementById('test-overlay')); module.releaseFocus('#test-fallback'); document.getElementById('test-field').focus();");

        Assert.That(await Focused(), Is.EqualTo("test-field"));
    }
}
