using OpenHabitTracker.Data;

namespace OpenHabitTracker.UnitTests.Data;

// The same behavior from every theme store that runs in .NET. The browser store needs localStorage and is
// covered by the end-to-end tests.
public abstract class CustomThemeStoreContractTests
{
    // Every kind of text a theme can hold: a selector, a comment, non-ASCII content and a line break.
    protected const string Theme = "/* ✓ für 漢字 */\n.oht-row { border-radius: 14px; }\n.oht-cell.oht-done::before { content: \"\\2713\"; }\n";

    protected ICustomThemeStore Sut { get; private set; } = null!;

    protected abstract Task<ICustomThemeStore> CreateStore();

    [SetUp]
    public async Task CreateTheStore()
    {
        Sut = await CreateStore();
    }

    [Test]
    public async Task Load_NoTheme_IsNull()
    {
        Assert.That(await Sut.Load(), Is.Null);
    }

    [Test]
    public async Task Save_ThenLoad_ReturnsTheExactTheme()
    {
        await Sut.Save(Theme);

        Assert.That(await Sut.Load(), Is.EqualTo(Theme));
    }

    [Test]
    public async Task Save_ASecondTheme_ReplacesTheFirst()
    {
        await Sut.Save(Theme);
        await Sut.Save(".oht-row { border-radius: 0; }");

        Assert.That(await Sut.Load(), Is.EqualTo(".oht-row { border-radius: 0; }"));
    }

    [Test]
    public async Task Delete_ThenLoad_IsNull()
    {
        await Sut.Save(Theme);
        await Sut.Delete();

        Assert.That(await Sut.Load(), Is.Null);
    }

    [Test]
    public async Task Delete_NoTheme_DoesNotThrow()
    {
        await Assert.DoesNotThrowAsync(Sut.Delete);
    }
}

[TestFixture]
public class CustomThemeFileStoreContractTests : CustomThemeStoreContractTests
{
    private string _folder = null!;

    private string ThemePath => Path.Combine(_folder, CustomThemeFileStore.FileName);

    protected override Task<ICustomThemeStore> CreateStore()
    {
        _folder = Path.Combine(Path.GetTempPath(), "oht-theme-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);

        return Task.FromResult<ICustomThemeStore>(new CustomThemeFileStore(_folder));
    }

    [TearDown]
    public void DeleteTheFolder()
    {
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public void DataLocation_IsLocal()
    {
        Assert.That(Sut.DataLocation, Is.EqualTo(DataLocation.Local));
    }

    [Test]
    public async Task Save_WritesCustomThemeCssInTheFolder_AsUtf8WithoutAByteOrderMark()
    {
        await Sut.Save(Theme);

        Assert.Multiple(() =>
        {
            Assert.That(Directory.GetFiles(_folder).Select(Path.GetFileName), Is.EqualTo(new[] { "CustomTheme.css" }));
            Assert.That(File.ReadAllBytes(ThemePath), Is.EqualTo(new System.Text.UTF8Encoding(false).GetBytes(Theme)));
        });
    }

    [Test]
    public async Task Load_WithATemporaryFileLeftByAnInterruptedSave_ReturnsTheThemeSavedBefore_AndTheNextSaveStillWorks()
    {
        await Sut.Save(Theme);

        string leftover = Path.Combine(_folder, $"{CustomThemeFileStore.FileName}.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(leftover, ".oht-row { col");

        Assert.That(await Sut.Load(), Is.EqualTo(Theme));

        await Sut.Save(".oht-row { color: red; }");

        Assert.That(await Sut.Load(), Is.EqualTo(".oht-row { color: red; }"));
    }

    [Test]
    public async Task Save_TwoSavesStartedTogether_LeaveExactlyOneOfTheTwoThemesWhole()
    {
        string first = string.Concat(Enumerable.Repeat(".oht-row { color: red; }\n", 20_000));
        string second = string.Concat(Enumerable.Repeat(".oht-cell { color: blue; }\n", 20_000));

        await Task.WhenAll(Task.Run(() => Sut.Save(first)), Task.Run(() => Sut.Save(second)));

        Assert.That(await Sut.Load(), Is.EqualTo(first).Or.EqualTo(second));
    }

    // The file is opened the way Load opens it.
    private FileStream OpenForReading() => new(ThemePath, FileMode.Open, FileAccess.Read, FileShare.Read);

    [Test]
    public async Task Save_WhileAReadIsOpen_WaitsForItToEnd_AndReplacesTheTheme()
    {
        await Sut.Save(Theme);

        Task save;

        using (FileStream reading = OpenForReading())
        {
            save = Sut.Save(".oht-row { color: red; }");

            await Task.Delay(200);
        }

        await save;

        Assert.That(await Sut.Load(), Is.EqualTo(".oht-row { color: red; }"));
    }

    // Other systems replace an open file at once, so only Windows makes a save wait.
    [Test]
    [Platform("Win")]
    public async Task Save_WhileAReadStaysOpenPastTheRetries_FailsAndLeavesTheThemeAndNoTemporaryFile()
    {
        await Sut.Save(Theme);

        using (FileStream reading = OpenForReading())
        {
            Assert.That(async () => await Sut.Save(".oht-row { color: red; }"), Throws.InstanceOf<UnauthorizedAccessException>().Or.InstanceOf<IOException>());
        }

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Sut.Load(), Is.EqualTo(Theme));
            Assert.That(Directory.GetFiles(_folder).Select(Path.GetFileName), Is.EqualTo(new[] { "CustomTheme.css" }));
        });
    }
}
