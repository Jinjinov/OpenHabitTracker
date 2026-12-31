using Bunit;
using GTour.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Backup;
using OpenHabitTracker.Blazor;
using OpenHabitTracker.Blazor.Pages;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;
using LocalDataAccess = OpenHabitTracker.EntityFrameworkCore.DataAccess;
using LocalDbContext = OpenHabitTracker.EntityFrameworkCore.ApplicationDbContext;

namespace OpenHabitTracker.UnitTests.Components;

// Renders components over the real services and a real SQLite store, so a test sees what the
// filtering and the saving behind a page actually do. Only the browser's side is substituted.
internal sealed class AppTestContext : IDisposable
{
    private readonly SqliteConnection _connection;

    public BunitContext Ctx { get; } = new();

    public IJsInterop JsInterop { get; } = Substitute.For<IJsInterop>();

    public IGTourService GTourService { get; } = Substitute.For<IGTourService>();

    public IAuthFragment AuthFragment { get; } = Substitute.For<IAuthFragment>();

    public OpenHabitTracker.Localization.ICultureTarget CultureTarget { get; } = Substitute.For<OpenHabitTracker.Localization.ICultureTarget>();

    // Registered after the null host, so it is the one resolved; a test sets its answers before Start.
    public INotifications Notifications { get; } = Substitute.For<INotifications>();

    // Registered after the system clock, so it is the one resolved. It starts at the real now in the
    // machine's time zone, so its local time agrees with the DateTime.Now that the services still read.
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    // The clock's local time, which is what the app stores as now.
    public DateTime Now => Clock.GetLocalNow().DateTime;

    // The clock takes the ticks of what it is given as UTC, so a local time has to be converted first.
    public void SetNow(DateTime local) => Clock.SetUtcNow(new DateTimeOffset(local).ToUniversalTime());

    // The width the browser reports for the habit column as soon as the page observes it, and nothing while it is 0.
    // Under 400 the calendar sits under each row.
    public int ColumnWidth { get; set; } = 300;

    public FakeScreen Screen { get; } = new();

    public FakeAlarmSound AlarmSound { get; } = new();

    private sealed class SharedConnectionFactory(DbContextOptions<LocalDbContext> options) : IDbContextFactory<LocalDbContext>
    {
        public LocalDbContext CreateDbContext() => new(options);
    }

    // With an earlier context it is the next start of the same app, over the store that one left behind.
    public AppTestContext(AppTestContext? earlier = null)
    {
        _connection = earlier?._connection ?? new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        DbContextOptions<LocalDbContext> options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite(_connection).Options;

        Ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        JsInterop.ObserveElementWidth(Arg.Any<string>(), Arg.Any<ElementReference>(), Arg.Any<object>()).Returns(callInfo =>
            ColumnWidth == 0 ? ValueTask.CompletedTask : new ValueTask(((DotNetObjectReference<Habits>)callInfo[2]).Value.OnWidthChanged(ColumnWidth)));

        Ctx.Services.AddLogging();
        Ctx.Services.AddServices();
        Ctx.Services.AddBackup();
        Ctx.Services.AddSingleton<IDbContextFactory<LocalDbContext>>(new SharedConnectionFactory(options));
        Ctx.Services.AddScoped<LocalDataAccess>();
        Ctx.Services.AddScoped<IDataAccess>(provider => provider.GetRequiredService<LocalDataAccess>());
        Ctx.Services.AddSingleton(Notifications);
        Clock.SetLocalTimeZone(TimeZoneInfo.Local);
        Ctx.Services.AddSingleton<TimeProvider>(Clock);
        Ctx.Services.AddSingleton<IScreen>(Screen);
        Ctx.Services.AddSingleton<IAlarmSound>(AlarmSound);
        Ctx.Services.AddSingleton(Substitute.For<IAppReview>());
        Ctx.Services.AddSingleton(JsInterop);
        Ctx.Services.AddScoped<CustomTheme>();
        Ctx.Services.AddSingleton(GTourService);
        Ctx.Services.AddSingleton(Substitute.For<GTour.Abstractions.JsInterop.IJsInteropPopper>());
        Ctx.Services.AddSingleton(Substitute.For<GTour.Abstractions.JsInterop.IJsInteropCommon>());
        Ctx.Services.AddSingleton(Substitute.For<ILinkAttributeService>());
        Ctx.Services.AddSingleton(AuthFragment);

        // A language change would otherwise set the culture of the whole test process.
        Ctx.Services.AddSingleton(CultureTarget);

        // The key is the text, so a test can find what it renders without a language file.
        Loc[Arg.Any<string>()].Returns(callInfo => new LocalizedString(callInfo.RequiredArg<string>(), callInfo.RequiredArg<string>()));
        Loc[Arg.Any<string>(), Arg.Any<object[]>()].Returns(callInfo => new LocalizedString(callInfo.ArgAt<string>(0), string.Format(callInfo.ArgAt<string>(0), callInfo.ArgAt<object[]>(1))));
        Ctx.Services.AddSingleton(Loc);
    }

    public IStringLocalizer Loc { get; } = Substitute.For<IStringLocalizer>();

    // Gives each key a text of its own, so a test sees whether a component reads the key or carries the English text itself.
    public void Translate(params string[] keys)
    {
        foreach (string key in keys)
            Loc[key].Returns(new LocalizedString(key, $"translated {key}"));
    }

    // Called before Start: the calls the intercept takes over never reach the store.
    public void InterceptStore(Func<System.Reflection.MethodInfo, object?[]?, IDataAccess, object?> intercept)
    {
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.RemoveAll<IDataAccess>(Ctx.Services);
        Ctx.Services.AddScoped(provider => InterceptingDataAccess.Create(provider.GetRequiredService<LocalDataAccess>(), intercept));
    }

    public T Get<T>() where T : notnull => Ctx.Services.GetRequiredService<T>();

    public IDataAccess Store => Get<IDataAccess>();

    public ClientState ClientState => Get<ClientState>();

    // A first run: the store is migrated and the default settings are created, with the help text
    // and the guided tour off, since the tour needs a browser.
    public async Task<ClientState> Start(Action<SettingsModel>? configure = null)
    {
        await Store.Initialize();

        ClientState clientState = ClientState;

        await clientState.LoadSettings();
        await clientState.LoadUsers();

        clientState.Settings.ShowHelp = false;
        configure?.Invoke(clientState.Settings);

        return clientState;
    }

    // RemoteDataSync, which ErrorComponent injects, can only be disposed asynchronously.
    public void Dispose()
    {
        Ctx.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _connection.Dispose();
    }
}
