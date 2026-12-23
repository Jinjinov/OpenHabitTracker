using Microsoft.Playwright;

namespace OpenHabitTracker.EndToEndTests.Settings;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

[TestFixture]
public class SettingsLayoutTests : BaseTest
{
    // A label beside its checkbox and a caption above its select read as one line each, and a select clips what does not fit, so every choice is measured too.
    private const string Problems = """
        () => {
            const problems = [];
            // The height in lines, because a caption before its select gives more client rects than it has lines.
            const lines = element => Math.round(element.getBoundingClientRect().height / parseFloat(getComputedStyle(element).lineHeight));
            for (const element of document.querySelectorAll('#sidebar-container .list-group-item label, #sidebar-container .list-group-item small'))
                if (element.offsetParent && lines(element) > 1)
                    problems.push('wraps: ' + element.textContent.trim());
            const context = document.createElement('canvas').getContext('2d');
            for (const select of document.querySelectorAll('#sidebar-container select')) {
                if (!select.offsetParent)
                    continue;
                const style = getComputedStyle(select);
                context.font = style.font;
                const room = select.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
                for (const option of select.options)
                    if (context.measureText(option.textContent).width > room)
                        problems.push('clipped: ' + option.textContent);
            }
            return problems;
        }
        """;

    [TestCase(384)]
    [TestCase(1920)]
    public async Task EveryLanguage_EveryRowIsOneLineAndEveryChoiceFits(int width)
    {
        await Page.SetViewportSizeAsync(width, 1080);
        await GotoAsync();

        // A theme that changes nothing, so the Custom option of the theme picker is measured too.
        await ImportCustomThemeAsync("body { }");

        await OpenSidebarAsync("bi-gear");

        ILocator select = Page.Locator("[data-settings-step-20] select");
        ILocator sidebar = Page.Locator("#sidebar-container");

        string[] languages = await select.Locator("option").EvaluateAllAsync<string[]>("options => options.map(x => x.value)");
        int customListed = await Page.Locator("select[aria-label='Theme'] option[value='custom']").CountAsync();
        string current = await select.InputValueAsync();
        string text = await sidebar.InnerTextAsync();

        List<string> problems = [];

        foreach (string language in languages)
        {
            // Croatian and Serbian share some labels, so the whole sidebar shows the switch is rendered.
            if (language != current)
            {
                await select.SelectOptionAsync(language);
                await Expect(sidebar).Not.ToHaveTextAsync(text);
            }

            current = language;
            text = await sidebar.InnerTextAsync();

            problems.AddRange((await Page.EvaluateAsync<string[]>(Problems)).Select(x => $"{language}: {x}"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(languages, Has.Length.EqualTo(20));
            Assert.That(customListed, Is.EqualTo(1));
            Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
        });
    }
}
