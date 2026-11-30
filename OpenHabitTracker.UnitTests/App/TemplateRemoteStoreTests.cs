using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Blazor.Web.ApiClient;
using OpenHabitTracker.Blazor.Web.Data;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Services;
using OpenHabitTracker.UnitTests.Components;
using OpenHabitTracker.UnitTests.Web;
using RemoteDataAccess = OpenHabitTracker.Blazor.Web.ApiClient.DataAccess;
using ServerDbContext = OpenHabitTracker.Blazor.Web.Data.ApplicationDbContext;

namespace OpenHabitTracker.UnitTests.App;

// Templates added through the API client, the HTTP calls and the server store, signed in as one of two accounts.
[TestFixture]
[SetUICulture("en")]
public class TemplateRemoteStoreTests
{
    private const long UserA = 1;
    private const long UserB = 2;

    private SqliteConnection _connection = null!;
    private DbContextOptions<ServerDbContext> _options = null!;
    private InProcessServer _server = null!;
    private HttpClient _httpClient = null!;
    private ServiceProvider _client = null!;
    private long _categoryOfB;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<ServerDbContext>().UseSqlite(_connection).Options;

        IDbContextFactory<ServerDbContext> dbContextFactory = Substitute.For<IDbContextFactory<ServerDbContext>>();
        dbContextFactory.CreateDbContext().Returns(_ => new ServerDbContext(_options));

        ICurrentUser currentUser = Substitute.For<ICurrentUser>();
        currentUser.GetUserId().Returns(Task.FromResult(UserA));

        UserManager<ApplicationUser> userManager = Substitute.For<UserManager<ApplicationUser>>(
            Substitute.For<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);

        ApplicationDataAccess serverDataAccess = new(dbContextFactory, userManager, currentUser);

        await serverDataAccess.Initialize();

        using (ServerDbContext context = new(_options))
        {
            context.Users.AddRange(new ApplicationUser { Id = UserA, UserName = "a" }, new ApplicationUser { Id = UserB, UserName = "b" });
            await context.SaveChangesAsync();
        }

        using (ServerDbContext context = new(_options) { CurrentUserId = UserB })
        {
            CategoryEntity health = new() { UserId = UserB, Title = "Health" };
            context.Add(health);
            await context.SaveChangesAsync();
            _categoryOfB = health.Id;
        }

        _server = await InProcessServer.Start(services => services.AddSingleton<IDataAccess>(serverDataAccess));

        _httpClient = new HttpClient();

        RemoteDataAccess remote = new(new DataAccessClient(_httpClient, new ApiClientOptions { BaseUrl = _server.BaseUrl }));

        // ClientState starts on the device's own store, so the remote one stands in for it.
        IDataAccess asLocal = InterceptingDataAccess.Create(remote, (method, _, _) => method.Name == "get_DataLocation" ? DataLocation.Local : null);

        ServiceCollection services = new();
        services.AddLogging();
        services.AddServices();
        services.AddSingleton(asLocal);
        services.AddSingleton<INotifications, Notifications>();
        services.AddSingleton(Substitute.For<IAppReview>());

        _client = services.BuildServiceProvider();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _client.DisposeAsync();
        _httpClient.Dispose();
        await _server.DisposeAsync();
        _connection.Dispose();
    }

    [Test]
    public async Task Add_CategoryOfAnotherAccountWithTheTitle_IsNotReusedAndSeesNothing()
    {
        using (IServiceScope session = _client.CreateScope())
        {
            ClientState clientState = session.ServiceProvider.GetRequiredService<ClientState>();
            await clientState.LoadSettings();
            await clientState.LoadUsers();

            HabitTemplate vitamins = TemplateCatalog.Categories.SelectMany(x => x.Habits).Single(x => x.Title == "Take vitamins");

            await session.ServiceProvider.GetRequiredService<TemplateService>().Add([vitamins], [], createCategories: true);
        }

        using ServerDbContext asA = new(_options) { CurrentUserId = UserA };
        using ServerDbContext asB = new(_options) { CurrentUserId = UserB };

        CategoryEntity categoryOfA = await asA.Categories.SingleAsync();
        HabitEntity habitOfA = await asA.Habits.SingleAsync();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(categoryOfA.Title, Is.EqualTo("Health"));
            Assert.That(categoryOfA.Id, Is.Not.EqualTo(_categoryOfB));
            Assert.That(habitOfA.Title, Is.EqualTo("Take vitamins"));
            Assert.That(habitOfA.CategoryId, Is.EqualTo(categoryOfA.Id));
            Assert.That((await asB.Categories.ToListAsync()).Select(x => x.Id), Is.EqualTo(new[] { _categoryOfB }));
            Assert.That(await asB.Habits.ToListAsync(), Is.Empty);
        });
    }
}
