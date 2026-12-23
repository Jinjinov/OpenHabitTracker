using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor.Web.ApiClient;
using OpenHabitTracker.Data;
using OpenHabitTracker.EntityFrameworkCore;

namespace OpenHabitTracker.UnitTests.ApiClient;

// The remote client is built by a factory delegate, which the container cannot inspect for cycles,
// so resolving the graph is the only thing that proves it terminates.
[TestFixture]
public class DataAccessWiringTests
{
    private ServiceProvider _serviceProvider = null!;

    [SetUp]
    public void SetUp()
    {
        ServiceCollection services = new();

        services.AddServices();
        services.AddDataAccess(Path.Combine(Path.GetTempPath(), "OpenHabitTrackerWiringTests.db"));
        // As every host registers its theme file, since AddDataAccess does not.
        services.AddSingleton<ICustomThemeStore>(new CustomThemeFileStore(Path.GetTempPath()));
        services.AddHttpClients();

        // Not ValidateOnBuild: that walks every registration, including the ones each host adds for
        // itself, which is a different check than the one these tests are for.
        _serviceProvider = services.BuildServiceProvider(validateScopes: true);
    }

    [TearDown]
    public void TearDown()
    {
        _serviceProvider.Dispose();
    }

    [Test]
    public void Resolve_TheWholeDataAccessGraph_Terminates()
    {
        using IServiceScope scope = _serviceProvider.CreateScope();

        Assert.Multiple(() =>
        {
            Assert.That(scope.ServiceProvider.GetRequiredService<DataAccessClient>(), Is.Not.Null);
            Assert.That(scope.ServiceProvider.GetRequiredService<ITokenRefresher>(), Is.Not.Null);
            Assert.That(scope.ServiceProvider.GetRequiredService<ClientState>(), Is.Not.Null);
        });
    }

    [Test]
    public void Resolve_TheDataAccessCollection_CarriesLocalAndRemote()
    {
        using IServiceScope scope = _serviceProvider.CreateScope();

        IEnumerable<IDataAccess> dataAccess = scope.ServiceProvider.GetServices<IDataAccess>();

        Assert.That(dataAccess.Select(x => x.DataLocation), Is.EquivalentTo(new[] { DataLocation.Local, DataLocation.Remote }));
    }

    [Test]
    public void Resolve_TheThemeStores_AreTheLocalFileAndTheRemoteStore()
    {
        using IServiceScope scope = _serviceProvider.CreateScope();

        List<ICustomThemeStore> stores = [.. scope.ServiceProvider.GetServices<ICustomThemeStore>()];

        Assert.That(stores.Select(x => (x.DataLocation, x.GetType())), Is.EquivalentTo(new[]
        {
            (DataLocation.Local, typeof(CustomThemeFileStore)),
            (DataLocation.Remote, typeof(RemoteCustomThemeStore))
        }));
    }

    // A server that turns away every token but a renewed one.
    private sealed class RenewedTokenServer : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri} {request.Headers.Authorization}");

            return Task.FromResult(request.Headers.Authorization?.Parameter == "renewed"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"Css\":\".oht-row {}\"}", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }
    }

    [Test]
    public async Task Load_TheThemeOfTheServer_GoesThroughTheChainThatRenewsTheToken()
    {
        ServiceCollection services = new();

        services.AddServices();
        services.AddDataAccess(Path.Combine(Path.GetTempPath(), "OpenHabitTrackerWiringTests.db"));
        services.AddSingleton<ICustomThemeStore>(new CustomThemeFileStore(Path.GetTempPath()));
        services.AddHttpClients();

        RenewedTokenServer server = new();
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => server));

        ITokenRefresher tokenRefresher = Substitute.For<ITokenRefresher>();
        services.AddScoped(_ => tokenRefresher);

        using ServiceProvider serviceProvider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = serviceProvider.CreateScope();

        ApiClientOptions options = scope.ServiceProvider.GetRequiredService<ApiClientOptions>();
        options.BaseUrl = "http://server.test";
        options.BearerToken = "rejected";
        options.BearerTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1);

        tokenRefresher.TryRefresh().Returns(_ =>
        {
            options.BearerToken = "renewed";
            return Task.FromResult(true);
        });

        ICustomThemeStore remote = scope.ServiceProvider.GetServices<ICustomThemeStore>().Single(x => x.DataLocation == DataLocation.Remote);

        string? css = await remote.Load();

        Assert.Multiple(() =>
        {
            Assert.That(css, Is.EqualTo(".oht-row {}"));
            Assert.That(server.Requests, Is.EqualTo(new[] { "GET http://server.test/api/Theme Bearer rejected", "GET http://server.test/api/Theme Bearer renewed" }));
        });
    }

    [Test]
    public void Resolve_TheKeyedLocalDataAccess_IsTheSameInstanceAsTheUnkeyedOne()
    {
        using IServiceScope scope = _serviceProvider.CreateScope();

        IDataAccess keyed = scope.ServiceProvider.GetRequiredKeyedService<IDataAccess>(DataAccessKeys.Local);
        IDataAccess unkeyed = scope.ServiceProvider.GetServices<IDataAccess>().Single(x => x.DataLocation == DataLocation.Local);

        Assert.That(keyed, Is.SameAs(unkeyed));
    }

    [Test]
    public void Resolve_AuthClientDataAccessClientAndThemeClient_ShareOnePrimaryHandler()
    {
        ServiceCollection services = new();

        services.AddServices();
        services.AddDataAccess(Path.Combine(Path.GetTempPath(), "OpenHabitTrackerWiringTests.db"));
        services.AddHttpClients();

        int primaryHandlers = 0;

        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() =>
        {
            primaryHandlers++;
            return new SocketsHttpHandler();
        }));

        using ServiceProvider serviceProvider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = serviceProvider.CreateScope();

        scope.ServiceProvider.GetRequiredService<AuthClient>();
        scope.ServiceProvider.GetRequiredService<DataAccessClient>();
        scope.ServiceProvider.GetRequiredService<ThemeClient>();

        Assert.That(primaryHandlers, Is.EqualTo(1));
    }
}
