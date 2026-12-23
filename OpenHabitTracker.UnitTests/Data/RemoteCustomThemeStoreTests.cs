using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using OpenHabitTracker.Blazor.Web.ApiClient;
using OpenHabitTracker.Data;
using OpenHabitTracker.UnitTests.Web;

namespace OpenHabitTracker.UnitTests.Data;

// The store a client with a server login keeps its theme in: the generated API client, the HTTP calls,
// ThemeController and the server's file store behind it.
[TestFixture]
public class RemoteCustomThemeStoreContractTests : CustomThemeStoreContractTests
{
    private string _folder = null!;
    private InProcessServer _server = null!;
    private HttpClient _httpClient = null!;

    protected override async Task<ICustomThemeStore> CreateStore()
    {
        _folder = Path.Combine(Path.GetTempPath(), "oht-theme-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);

        _server = await InProcessServer.Start(services => services.AddSingleton<ICustomThemeStore>(new CustomThemeFileStore(_folder)));

        _httpClient = new HttpClient();

        return new RemoteCustomThemeStore(new ThemeClient(_httpClient, new ApiClientOptions { BaseUrl = _server.BaseUrl }), TimeProvider.System);
    }

    [TearDown]
    public async Task StopServer()
    {
        _httpClient.Dispose();
        await _server.DisposeAsync();
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public void DataLocation_IsRemote()
    {
        Assert.That(Sut.DataLocation, Is.EqualTo(DataLocation.Remote));
    }

    [Test]
    public async Task Save_WritesTheServersOwnFile()
    {
        await Sut.Save(Theme);

        Assert.That(await new CustomThemeFileStore(_folder).Load(), Is.EqualTo(Theme));
    }
}

[TestFixture]
public class RemoteCustomThemeStoreTests
{
    [Test]
    public async Task Load_ServerStopped_IsNull()
    {
        InProcessServer server = await InProcessServer.Start(_ => { });
        string baseUrl = server.BaseUrl;
        await server.DisposeAsync();

        using HttpClient httpClient = new();
        RemoteCustomThemeStore store = new(new ThemeClient(httpClient, new ApiClientOptions { BaseUrl = baseUrl }), TimeProvider.System);

        Assert.That(await store.Load(), Is.Null);
    }

    // A server that accepts the connection and never answers.
    [Test]
    public async Task Load_ServerNeverAnswers_IsNullAfterTenSeconds()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();

        FakeTimeProvider clock = new();
        using HttpClient httpClient = new();
        RemoteCustomThemeStore store = new(new ThemeClient(httpClient, new ApiClientOptions { BaseUrl = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}" }), clock);

        Task<string?> load = store.Load();

        using TcpClient connection = await listener.AcceptTcpClientAsync();

        clock.Advance(TimeSpan.FromSeconds(9.9));

        Assert.That(load.IsCompleted, Is.False, "still waiting before ten seconds");

        clock.Advance(TimeSpan.FromSeconds(0.1));

        Assert.That(await load.WaitAsync(TimeSpan.FromSeconds(30)), Is.Null);
    }
}
