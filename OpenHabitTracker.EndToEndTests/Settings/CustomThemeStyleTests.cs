namespace OpenHabitTracker.EndToEndTests.Settings;

// Where the custom theme lands in the page. The theme is put in localStorage, where the browser keeps it, and a backup
// whose settings pick it applies it, as a backup from another device would.
[TestFixture]
public class CustomThemeStyleTests : BaseTest
{
    private const string Theme = "body { background-color: rgb(1, 2, 3) !important; }";

    private const string ThemeBackground = "rgb(1, 2, 3)";

    private string _backupPath = null!;

    [SetUp]
    public async Task SetUp()
    {
        _backupPath = Path.Combine(Path.GetTempPath(), $"oht-custom-theme-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(_backupPath, """{ "Settings": { "Theme": "custom" }, "Categories": [] }""");

        await GotoAsync();
    }

    [TearDown]
    public void DeleteTheBackup()
    {
        File.Delete(_backupPath);
    }

    private async Task PickTheCustomThemeAsync(string css)
    {
        await Page.EvaluateAsync("css => localStorage.setItem('CustomTheme', css)", css);

        await OpenSidebarAsync("bi-database");
        await Page.Locator("input[type='file'].d-none").SetInputFilesAsync(_backupPath);
        await Page.Locator("[data-import-summary] button.btn-primary").ClickAsync();
        await Expect(Page.Locator("style#custom-theme")).ToHaveCountAsync(1);
        await CloseSidebarAsync();
    }

    private Task<string> BodyBackgroundAsync() => Page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");

    [Test]
    public async Task CustomTheme_IsAStyleAfterTheAppCssLink_OnTheDefaultTheme()
    {
        await PickTheCustomThemeAsync(Theme);

        int[] positions = await Page.EvaluateAsync<int[]>("""
            () => {
                const children = [...document.head.children];
                return [
                    children.findIndex(x => x.matches('link[href$="app.css"]')),
                    children.findIndex(x => x.id === 'custom-theme')
                ];
            }
            """);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(positions[1], Is.GreaterThan(positions[0]).And.GreaterThan(-1));
            Assert.That(positions[0], Is.GreaterThan(-1));
            Assert.That(await Page.Locator("#theme-link").GetAttributeAsync("href"), Is.EqualTo("_content/OpenHabitTracker.Blazor/bootstrap/default/bootstrap.min.css"));
            Assert.That(await Page.Locator("style#custom-theme").TextContentAsync(), Is.EqualTo(Theme));
            Assert.That(await BodyBackgroundAsync(), Is.EqualTo(ThemeBackground));
        });
    }

    [Test]
    public async Task CustomTheme_AppliedTwice_LeavesExactlyOneStyleWithTheLastTheme()
    {
        await PickTheCustomThemeAsync(Theme);

        await Page.EvaluateAsync("""
            async () => {
                const module = await import('./_content/OpenHabitTracker.Blazor/jsInterop.js');
                module.setCustomTheme('body { background-color: rgb(4, 5, 6) !important; }');
                module.setCustomTheme('body { background-color: rgb(7, 8, 9) !important; }');
            }
            """);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Page.Locator("style#custom-theme").CountAsync(), Is.EqualTo(1));
            Assert.That(await BodyBackgroundAsync(), Is.EqualTo("rgb(7, 8, 9)"));
        });
    }

    [Test]
    public async Task BuiltInTheme_PickedInTheSettings_RemovesTheCustomTheme()
    {
        await PickTheCustomThemeAsync(Theme);

        await OpenSidebarAsync("bi-gear");
        await Page.Locator("select[aria-label='Theme']").SelectOptionAsync("darkly");

        await Expect(Page.Locator("style#custom-theme")).ToHaveCountAsync(0);
        await Expect(Page.Locator("#theme-link")).ToHaveAttributeAsync("href", "_content/OpenHabitTracker.Blazor/bootstrap/darkly/bootstrap.min.css");

        Assert.That(await BodyBackgroundAsync(), Is.Not.EqualTo(ThemeBackground));
    }

    // The setting is written to IndexedDB after the page already shows the theme.
    private async Task ReloadAsync(string theme)
    {
        await WaitForIndexedDbAsync("SettingsEntity", $"settings => settings.some(s => (s.theme ?? s.Theme) === '{theme}')");
        await Page.ReloadAsync();
        await Page.WaitForLoadStateAsync(Microsoft.Playwright.LoadState.NetworkIdle);
        await Expect(Page.Locator("nav[aria-label]")).ToBeVisibleAsync();
    }

    // The only test that sees the localStorage store keep the theme.
    [Test]
    public async Task CustomTheme_ImportedFromACssFile_IsStillAppliedAfterAReload()
    {
        await ImportCustomThemeAsync(Theme);

        await ReloadAsync("custom");

        await Expect(Page.Locator("style#custom-theme")).ToHaveCountAsync(1);

        await OpenSidebarAsync("bi-gear");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Page.Locator("style#custom-theme").TextContentAsync(), Is.EqualTo(Theme));
            Assert.That(await BodyBackgroundAsync(), Is.EqualTo(ThemeBackground));
            Assert.That(await Page.Locator("select[aria-label='Theme']").InputValueAsync(), Is.EqualTo("custom"));
        });
    }

    // The copy the app carries is the file beside Themes.md, and it is kept like an imported one.
    [Test]
    public async Task ExampleTheme_Loaded_IsTheFileBesideThemesMdAndStillAppliedAfterAReload()
    {
        string example = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ExampleTheme.css"));

        await OpenSidebarAsync("bi-database");
        await Page.Locator("[data-data-step-2]").ClickAsync();
        await Expect(Page.Locator("style#custom-theme")).ToHaveCountAsync(1);
        await CloseSidebarAsync();

        await ReloadAsync("custom");

        await Expect(Page.Locator("style#custom-theme")).ToHaveCountAsync(1);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Page.Locator("style#custom-theme").TextContentAsync(), Is.EqualTo(example));
            Assert.That(await Page.EvaluateAsync<string?>("() => localStorage.getItem('CustomTheme')"), Is.EqualTo(example));
        });
    }

    [Test]
    public async Task CustomTheme_HoldingAClosingStyleTag_StaysText()
    {
        const string css = "body { color: red; } </style><b id=\"injected\">injected</b><style>";

        await PickTheCustomThemeAsync(css);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Page.Locator("#injected").CountAsync(), Is.EqualTo(0));
            Assert.That(await Page.Locator("style#custom-theme").TextContentAsync(), Is.EqualTo(css));
        });
    }
}
