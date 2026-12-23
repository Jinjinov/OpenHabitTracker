using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Files;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using System.Text;
using DataPage = OpenHabitTracker.Blazor.Pages.Data;
using SettingsPage = OpenHabitTracker.Blazor.Pages.Settings;

namespace OpenHabitTracker.UnitTests.Components;

[TestFixture]
[SetUICulture("en")]
public class CustomThemeImportTests
{
    private const string EmptyMessage = "The theme file is empty.";
    private const string TooLargeMessage = "The theme file is larger than 1 MB.";

    private AppTestContext _app = null!;
    private FakeThemeStore _store = null!;
    private Func<string, Stream, Task>? _onFileOpened;
    private List<bool> _stateChanges = null!;

    [SetUp]
    public void SetUp()
    {
        _app = new AppTestContext();
        _stateChanges = [];

        IOpenFile openFile = Substitute.For<IOpenFile>();
        openFile.OpenFileDialog(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<string, Stream, Task>>())
            .Returns(callInfo =>
            {
                _onFileOpened = callInfo.ArgAt<Func<string, Stream, Task>>(2);
                return (RenderFragment)(builder => builder.AddMarkupContent(0, "<button id=\"import\">Import</button>"));
            });

        _app.Ctx.Services.AddSingleton(openFile);
        _app.Ctx.Services.AddSingleton(Substitute.For<ISaveFile>());
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
    }

    private async Task<IRenderedComponent<DataPage>> RenderData(string? css = null, string theme = "default", bool showHelp = false)
    {
        _store = new FakeThemeStore(DataLocation.Local, css);
        _app.Ctx.Services.AddSingleton<ICustomThemeStore>(_store);

        await _app.Start(settings =>
        {
            settings.Theme = theme;
            settings.ShowHelp = showHelp;
        });
        await _app.ClientState.UpdateSettings();

        return _app.Ctx.Render<DataPage>(parameters => parameters
            .Add(p => p.StateChanged, new Ref<bool>())
            .Add(p => p.StateChangedChanged, (bool value) => _stateChanges.Add(value)));
    }

    private async Task Open(IRenderedComponent<DataPage> cut, string filename, byte[] content)
    {
        await cut.InvokeAsync(() => _onFileOpened!(filename, new MemoryStream(content)));
    }

    private async Task<string> StoredTheme() => (await _app.Store.GetSettings()).Single().Theme;

    private static IEnumerable<string> Alerts(IRenderedComponent<DataPage> cut) => cut.FindAll("small[role='alert']").Select(x => x.TextContent);

    private static AngleSharp.Dom.IElement ExampleButton(IRenderedComponent<DataPage> cut) => cut.Find("[data-data-step-2]");

    private static string ExampleTheme => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ExampleTheme.css"));

    [TestCase("theme.css")]
    [TestCase("THEME.CSS")]
    [TestCase(@"C:\Users\me\Themes\theme.css")]
    [TestCase("/home/me/themes/theme.Css")]
    public async Task Import_CssFile_StoresTheExactTextPicksAndAppliesIt(string filename)
    {
        const string css = ".oht-habit-row { border-radius: 14px; } /* čšž 漢字 */";

        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, filename, Encoding.UTF8.GetBytes(css));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_store.Css, Is.EqualTo(css));
            Assert.That(await StoredTheme(), Is.EqualTo(CustomTheme.Name));
            Assert.That(_app.ClientState.Settings.Theme, Is.EqualTo(CustomTheme.Name));
            Assert.That(Alerts(cut), Is.Empty);
            Assert.That(cut.FindAll("[data-import-summary]"), Is.Empty);
            await _app.JsInterop.Received(1).SetCustomTheme(css);
        });
    }

    [Test]
    public async Task Import_CssFile_ReplacesTheThemeBefore()
    {
        IRenderedComponent<DataPage> cut = await RenderData(".old {}", CustomTheme.Name);

        await Open(cut, "new.css", ".new {}"u8.ToArray());

        Assert.That(_store.Css, Is.EqualTo(".new {}"));
        await _app.JsInterop.Received(1).SetCustomTheme(".new {}");
    }

    [Test]
    public async Task Import_CssFileWithAByteOrderMark_StoresTheTextWithoutIt()
    {
        const string css = "@import url(\"_content/OpenHabitTracker.Blazor/bootstrap/darkly/bootstrap.min.css\");\n.oht-row { color: red; }";

        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "theme.css", [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(css)]);

        Assert.Multiple(() =>
        {
            Assert.That(_store.Css, Is.EqualTo(css));
            Assert.That(_store.Css, Does.StartWith("@import"));
        });
    }

    private static IEnumerable<TestCaseData> Rejected()
    {
        yield return new TestCaseData(Array.Empty<byte>(), EmptyMessage).SetName("Import_EmptyFile_KeepsTheThemeAndSaysWhy");
        yield return new TestCaseData(Encoding.UTF8.Preamble.ToArray(), EmptyMessage).SetName("Import_FileOfOnlyAByteOrderMark_KeepsTheThemeAndSaysWhy");
        yield return new TestCaseData(Encoding.ASCII.GetBytes(new string('a', CustomThemeLimits.MaxBytes + 1)), TooLargeMessage).SetName("Import_FileOneByteOverTheLimit_KeepsTheThemeAndSaysWhy");
        yield return new TestCaseData(Encoding.ASCII.GetBytes(new string('a', 3 * CustomThemeLimits.MaxBytes)), TooLargeMessage).SetName("Import_FileFarOverTheLimit_KeepsTheThemeAndSaysWhy");

        // 800,002 bytes in UTF-16 and 1,200,000 in UTF-8, which is what the stores and the server count.
        yield return new TestCaseData(Utf16WithByteOrderMark(new string('漢', 400_000)), TooLargeMessage).SetName("Import_Utf16FileOverTheLimitInUtf8_KeepsTheThemeAndSaysWhy");

        // 1,200,002 bytes, of which only the first 1,048,577 are read, and those decode to a text under the limit.
        yield return new TestCaseData(Utf16WithByteOrderMark(new string('a', 600_000)), TooLargeMessage).SetName("Import_Utf16FileOverTheLimitInItsOwnBytes_KeepsTheThemeAndSaysWhy");
    }

    private static byte[] Utf16WithByteOrderMark(string text) => [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(text)];

    [Test]
    public async Task Import_Utf16FileWithAByteOrderMark_StoresTheDecodedText()
    {
        const string css = ".oht-title::before { content: \"漢字\"; }";

        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "theme.css", Utf16WithByteOrderMark(css));

        Assert.That(_store.Css, Is.EqualTo(css));
    }

    [TestCaseSource(nameof(Rejected))]
    public async Task Import_RejectedFile(byte[] content, string message)
    {
        IRenderedComponent<DataPage> cut = await RenderData(".old {}", "darkly");

        await Open(cut, "theme.css", content);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_store.Css, Is.EqualTo(".old {}"));
            Assert.That(await StoredTheme(), Is.EqualTo("darkly"));
            Assert.That(Alerts(cut), Is.EqualTo(new[] { message }));
            await _app.JsInterop.DidNotReceive().SetCustomTheme(Arg.Any<string>());
        });
    }

    [Test]
    public async Task Import_FileOfExactlyTheLimit_IsStored()
    {
        string css = new('a', CustomThemeLimits.MaxBytes);

        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "theme.css", Encoding.ASCII.GetBytes(css));

        Assert.Multiple(() =>
        {
            Assert.That(_store.Css, Is.EqualTo(css));
            Assert.That(Alerts(cut), Is.Empty);
        });
    }

    [Test]
    public async Task Import_JsonFile_StillGoesToTheDataImport()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "theme.json", """{ "Categories": [ { "Title": "Mine", "Notes": [ { "Title": "a" } ] } ] }"""u8.ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("[data-import-summary]"), Has.Count.EqualTo(1));
            Assert.That(_store.Css, Is.Null);
        });
    }

    [Test]
    public async Task Import_DataFileAfterARejectedTheme_ClearsTheThemeMessage()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "theme.css", []);
        IEnumerable<string> afterTheme = Alerts(cut).ToList();

        await Open(cut, "notes.md", "# Garden\n\n## Seeds\n\nTomatoes\n"u8.ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(afterTheme, Is.EqualTo(new[] { EmptyMessage }));
            Assert.That(Alerts(cut), Is.Empty);
            Assert.That(cut.FindAll("[data-import-summary]"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Import_ThemeWhileADataImportWaits_DropsTheDataImport()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "notes.md", "# Garden\n\n## Seeds\n\nTomatoes\n"u8.ToArray());
        int summariesBefore = cut.FindAll("[data-import-summary]").Count;

        await Open(cut, "theme.css", ".a {}"u8.ToArray());

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(summariesBefore, Is.EqualTo(1));
            Assert.That(cut.FindAll("[data-import-summary]"), Is.Empty);
            Assert.That(await _app.Store.GetNotes(), Is.Empty);
        });
    }

    [Test]
    public async Task LoadExampleTheme_StoresTheExampleThemePicksAndAppliesIt()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        ExampleButton(cut).Click();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_store.Css, Is.EqualTo(ExampleTheme));
            Assert.That(await StoredTheme(), Is.EqualTo(CustomTheme.Name));
            Assert.That(_app.ClientState.Settings.Theme, Is.EqualTo(CustomTheme.Name));
            await _app.JsInterop.Received(1).SetCustomTheme(ExampleTheme);
        });
    }

    [Test]
    public async Task LoadExampleTheme_ReplacesAnImportedTheme()
    {
        IRenderedComponent<DataPage> cut = await RenderData(".imported {}", CustomTheme.Name);

        ExampleButton(cut).Click();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_store.Css, Is.EqualTo(ExampleTheme));
            await _app.JsInterop.Received(1).SetCustomTheme(ExampleTheme);
        });
    }

    // The same CSS is on the page already, so nothing goes through JS interop again.
    [Test]
    public async Task LoadExampleTheme_PressedTwice_SendsTheCssOnce()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        ExampleButton(cut).Click();
        ExampleButton(cut).Click();

        await _app.JsInterop.Received(1).SetCustomTheme(Arg.Any<string>());
    }

    [Test]
    public async Task LoadExampleTheme_AfterARejectedImport_ClearsTheMessage()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "theme.css", []);
        IEnumerable<string> afterImport = Alerts(cut).ToList();

        ExampleButton(cut).Click();

        Assert.Multiple(() =>
        {
            Assert.That(afterImport, Is.EqualTo(new[] { EmptyMessage }));
            Assert.That(Alerts(cut), Is.Empty);
        });
    }

    [Test]
    public async Task LoadExampleTheme_WhileADataImportWaits_DropsTheDataImport()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        await Open(cut, "notes.md", "# Garden\n\n## Seeds\n\nTomatoes\n"u8.ToArray());
        int summariesBefore = cut.FindAll("[data-import-summary]").Count;

        ExampleButton(cut).Click();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(summariesBefore, Is.EqualTo(1));
            Assert.That(cut.FindAll("[data-import-summary]"), Is.Empty);
            Assert.That(await _app.Store.GetNotes(), Is.Empty);
        });
    }

    [TestCase(null)]
    [TestCase(".imported {}")]
    public async Task LoadExampleTheme_IsShownRightBelowLoadExamples(string? css)
    {
        _app.Translate("Load example custom theme");

        IRenderedComponent<DataPage> cut = await RenderData(css);

        Assert.Multiple(() =>
        {
            Assert.That(ExampleButton(cut).TextContent.Trim(), Is.EqualTo("translated Load example custom theme"));
            Assert.That(ExampleButton(cut).PreviousElementSibling!.HasAttribute("data-data-step-1"), Is.True);
        });
    }

    // A theme is not personal data.
    [Test]
    public async Task DeleteAllData_WithCustomPicked_KeepsTheThemeAndThePickerStillListsIt()
    {
        const string css = ".oht-row { color: red; }";

        IRenderedComponent<DataPage> cut = await RenderData(css, CustomTheme.Name);
        await _app.ClientState.AddUserData([new CategoryModel { Title = "Work", Notes = [new NoteModel { Title = "a" }] }]);

        cut.Find("[data-data-step-8]").Click();

        IRenderedComponent<SettingsPage> settings = _app.Ctx.Render<SettingsPage>(parameters => parameters.Add(p => p.StateChanged, new Ref<bool>()));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_store.Css, Is.EqualTo(css));
            Assert.That(await StoredTheme(), Is.EqualTo("default"));
            Assert.That(await _app.Store.GetNotes(), Is.Empty);
            Assert.That(settings.FindAll($"select[aria-label='Theme'] option[value='{CustomTheme.Name}']"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task FormatList_NamesTheThemeInItsOwnLocalizedStep()
    {
        _app.Translate("Theme");

        IRenderedComponent<DataPage> cut = await RenderData();

        Assert.That(cut.Find("[data-data-step-22]").TextContent, Is.EqualTo("translated Theme (.css)"));
    }

    private static OpenHabitTracker.Blazor.Components.TourStep[] TourOf(IRenderedComponent<DataPage> cut) =>
        (OpenHabitTracker.Blazor.Components.TourStep[])typeof(DataPage).GetField("tourSteps", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(cut.Instance)!;

    // The tour array is positional, so a step without its entry, or a number skipped or used twice, puts every later sentence on the wrong element.
    [Test]
    public async Task Steps_WithEveryElementShown_RunFromOneToTheLastWithOneTourEntryEach()
    {
        IRenderedComponent<DataPage> cut = await RenderData();

        cut.Find("[data-data-step-3]").Click();
        cut.FindAll("button[aria-expanded]").First(x => x.GetAttribute("aria-label") == "Mind").Click();

        const string prefix = "data-data-step-";

        List<int> steps = cut.FindAll("*")
            .SelectMany(element => element.Attributes)
            .Where(attribute => attribute.Name.StartsWith(prefix))
            .Select(attribute => int.Parse(attribute.Name[prefix.Length..]))
            .Distinct()
            .Order()
            .ToList();

        OpenHabitTracker.Blazor.Components.TourStep[] tour = TourOf(cut);

        Assert.Multiple(() =>
        {
            Assert.That(steps, Is.EqualTo(Enumerable.Range(1, 22)));
            Assert.That(tour, Has.Length.EqualTo(22));
            Assert.That(tour[0].Text, Is.EqualTo("Load example Categories, Notes, Tasks, and Habits."));
            Assert.That(tour[1].Text, Is.EqualTo("Load the example custom theme. It replaces the custom theme imported before."));
            Assert.That(tour[2].Text, Is.EqualTo("Choose ready-made habits and tasks to add."));
            Assert.That(cut.Find("[data-data-step-3]").GetAttribute("aria-expanded"), Is.Not.Null);
            Assert.That(tour[7].Text, Is.EqualTo("Delete all Categories, Notes, Tasks, Habits, and Settings."));
            Assert.That(cut.Find("[data-data-step-8]").TextContent.Trim(), Is.EqualTo("Delete all data"));
            Assert.That(tour[8].Text, Is.EqualTo("Export Categories, Notes, Tasks, Habits, and Settings to a JSON file."));
            Assert.That(cut.Find("[data-data-step-9]").TextContent.Trim(), Is.EqualTo("Export JSON"));
            Assert.That(tour[20].Text, Is.EqualTo("Import habits and their history from a Habitify backup."));
            Assert.That(cut.Find("[data-data-step-21]").TextContent, Is.EqualTo("Habitify (.db)"));
            Assert.That(tour[21].Text, Is.EqualTo("Import a custom theme from a CSS file. It replaces the custom theme imported before."));
            Assert.That(cut.Find("[data-data-step-22]").TextContent, Is.EqualTo("Theme (.css)"));
        });
    }
}
