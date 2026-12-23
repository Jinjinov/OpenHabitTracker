using Markdig;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Web.ApiClient;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.UnitTests.Web;

namespace OpenHabitTracker.UnitTests.Components;

// Which theme reaches the page, and how often the custom theme is loaded and sent.
[TestFixture]
public class CustomThemeTests
{
    private static IDataAccess CreateDataAccess(DataLocation dataLocation)
    {
        IDataAccess dataAccess = Substitute.For<IDataAccess>();

        dataAccess.DataLocation.Returns(dataLocation);
        dataAccess.GetUsers().Returns(Task.FromResult<IReadOnlyList<UserEntity>>([new UserEntity { Id = 1 }]));
        dataAccess.GetSettings().Returns(Task.FromResult<IReadOnlyList<SettingsEntity>>([new SettingsEntity { Id = 1 }]));
        dataAccess.GetTimes().Returns(Task.FromResult<IReadOnlyList<TimeEntity>>([]));
        dataAccess.GetHabits().Returns(Task.FromResult<IReadOnlyList<HabitEntity>>([]));
        dataAccess.GetNotes().Returns(Task.FromResult<IReadOnlyList<NoteEntity>>([]));
        dataAccess.GetTasks().Returns(Task.FromResult<IReadOnlyList<TaskEntity>>([]));
        dataAccess.GetCategories().Returns(Task.FromResult<IReadOnlyList<CategoryEntity>>([]));

        return dataAccess;
    }

    private static ClientState NewClientState() =>
        new([CreateDataAccess(DataLocation.Local), CreateDataAccess(DataLocation.Remote)], new MarkdownToHtml(new MarkdownPipelineBuilder().Build()));

    private FakeThemeStore _local = null!;
    private FakeThemeStore _remote = null!;
    private ClientState _clientState = null!;
    private IJsInterop _jsInterop = null!;
    private CustomTheme _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _local = new FakeThemeStore(DataLocation.Local, ".local {}");
        _remote = new FakeThemeStore(DataLocation.Remote, ".remote {}");
        _clientState = NewClientState();
        _jsInterop = Substitute.For<IJsInterop>();
        _sut = new CustomTheme([_local, _remote], _clientState, _jsInterop);
    }

    // --- What it holds ---

    [Test]
    public async Task GetCss_FirstAsk_LoadsTheThemeOfTheDataLocation()
    {
        string? css = await _sut.GetCss();

        Assert.Multiple(() =>
        {
            Assert.That(css, Is.EqualTo(".local {}"));
            Assert.That((_local.Loads, _remote.Loads), Is.EqualTo((1, 0)));
        });
    }

    [Test]
    public async Task GetCss_SecondAskOnTheSameDataLocation_DoesNotLoadAgain()
    {
        await _sut.GetCss();
        await _local.Save(".changed elsewhere {}");

        string? css = await _sut.GetCss();

        Assert.Multiple(() =>
        {
            Assert.That(css, Is.EqualTo(".local {}"));
            Assert.That(_local.Loads, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetCss_AfterTheDataLocationChanged_LoadsTheThemeOfTheOtherStore_AndAgainAfterTheWayBack()
    {
        await _sut.GetCss();

        await _clientState.SetDataLocationAndRefresh(DataLocation.Remote);
        string? remote = await _sut.GetCss();

        await _clientState.SetDataLocationAndRefresh(DataLocation.Local);
        string? local = await _sut.GetCss();

        Assert.Multiple(() =>
        {
            Assert.That((remote, local), Is.EqualTo((".remote {}", ".local {}")));
            Assert.That((_local.Loads, _remote.Loads), Is.EqualTo((2, 1)));
        });
    }

    [Test]
    public async Task Save_ChangesWhatItHoldsAndTheStore_WithoutLoading()
    {
        await _sut.Save(".saved {}");

        string? css = await _sut.GetCss();

        Assert.Multiple(() =>
        {
            Assert.That((css, _local.Css), Is.EqualTo((".saved {}", ".saved {}")));
            Assert.That(_local.Loads, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Delete_EmptiesWhatItHoldsAndTheStore_WithoutLoading()
    {
        await _sut.GetCss();
        await _sut.Delete();

        string? css = await _sut.GetCss();

        Assert.Multiple(() =>
        {
            Assert.That((css, _local.Css), Is.EqualTo(((string?)null, (string?)null)));
            Assert.That(_local.Loads, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task SaveAndDelete_OnTheServer_ChangeTheRemoteStoreOnly()
    {
        await _clientState.SetDataLocationAndRefresh(DataLocation.Remote);

        await _sut.Save(".server {}");

        Assert.That((_local.Css, _remote.Css), Is.EqualTo((".local {}", ".server {}")));

        await _sut.Delete();

        Assert.That((_local.Css, _remote.Css), Is.EqualTo((".local {}", (string?)null)));
    }

    // --- What reaches the page ---

    [Test]
    public async Task Apply_Custom_SendsItsExactCssOnce_AndNoBuiltInTheme()
    {
        await _sut.Apply(CustomTheme.Name);
        await _sut.Apply(CustomTheme.Name);

        await Assert.MultipleAsync(async () =>
        {
            await _jsInterop.Received(1).SetCustomTheme(".local {}");
            await _jsInterop.Received(1).SetCustomTheme(Arg.Any<string>());
            await _jsInterop.DidNotReceive().SetTheme(Arg.Any<string>());
        });
    }

    [Test]
    public async Task Apply_Custom_AfterTheThemeChanged_SendsTheNewCss()
    {
        await _sut.Apply(CustomTheme.Name);
        await _sut.Save(".new {}");
        await _sut.Apply(CustomTheme.Name);

        Received.InOrder(() =>
        {
            _jsInterop.SetCustomTheme(".local {}");
            _jsInterop.SetCustomTheme(".new {}");
        });
    }

    [Test]
    public async Task Apply_BuiltInTheme_SetsIt_AndTheCustomCssIsSentAgainAfterIt()
    {
        await _sut.Apply(CustomTheme.Name);
        await _sut.Apply("darkly");
        await _sut.Apply(CustomTheme.Name);

        Received.InOrder(() =>
        {
            _jsInterop.SetCustomTheme(".local {}");
            _jsInterop.SetTheme("darkly");
            _jsInterop.SetCustomTheme(".local {}");
        });
    }

    [Test]
    public async Task Apply_CustomWithoutATheme_SetsTheDefaultTheme()
    {
        await _local.Delete();

        await _sut.Apply(CustomTheme.Name);

        await Assert.MultipleAsync(async () =>
        {
            await _jsInterop.Received(1).SetTheme("default");
            await _jsInterop.DidNotReceive().SetCustomTheme(Arg.Any<string>());
        });
    }

    [Test]
    public async Task Apply_CustomOnTheServer_SendsTheThemeOfTheServer()
    {
        await _clientState.SetDataLocationAndRefresh(DataLocation.Remote);

        await _sut.Apply(CustomTheme.Name);

        await _jsInterop.Received(1).SetCustomTheme(".remote {}");
    }

    // --- The server's theme, when it is gone or out of reach ---

    private static async Task<(CustomTheme Theme, ClientState ClientState, IJsInterop JsInterop)> SessionOf(string baseUrl, HttpClient httpClient)
    {
        ClientState clientState = NewClientState();
        IJsInterop jsInterop = Substitute.For<IJsInterop>();

        RemoteCustomThemeStore remote = new(new ThemeClient(httpClient, new ApiClientOptions { BaseUrl = baseUrl }), TimeProvider.System);
        CustomTheme theme = new([new FakeThemeStore(DataLocation.Local, null), remote], clientState, jsInterop);

        await clientState.SetDataLocationAndRefresh(DataLocation.Remote);

        return (theme, clientState, jsInterop);
    }

    [Test]
    public async Task Apply_TheServersThemeRemovedByAnotherSession_SetsTheDefaultThemeAfterTheNextLogin()
    {
        string folder = Path.Combine(Path.GetTempPath(), "oht-theme-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        await new CustomThemeFileStore(folder).Save(".shared {}");

        await using InProcessServer server = await InProcessServer.Start(services => services.AddSingleton<ICustomThemeStore>(new CustomThemeFileStore(folder)));
        using HttpClient httpClient = new();

        (CustomTheme other, _, _) = await SessionOf(server.BaseUrl, httpClient);
        (CustomTheme mine, ClientState myState, IJsInterop myPage) = await SessionOf(server.BaseUrl, httpClient);

        await mine.Apply(CustomTheme.Name);

        await other.Delete();

        // The next login: out to the device's own data and back to the server.
        await myState.SetDataLocationAndRefresh(DataLocation.Local);
        await myState.SetDataLocationAndRefresh(DataLocation.Remote);
        await mine.Apply(CustomTheme.Name);

        Received.InOrder(() =>
        {
            myPage.SetCustomTheme(".shared {}");
            myPage.SetTheme("default");
        });

        Directory.Delete(folder, recursive: true);
    }

    [Test]
    public async Task Apply_CustomWithTheServerOutOfReach_SetsTheDefaultTheme()
    {
        InProcessServer server = await InProcessServer.Start(_ => { });
        string baseUrl = server.BaseUrl;
        await server.DisposeAsync();
        using HttpClient httpClient = new();

        (CustomTheme theme, _, IJsInterop page) = await SessionOf(baseUrl, httpClient);

        await theme.Apply(CustomTheme.Name);

        await page.Received(1).SetTheme("default");
    }
}
