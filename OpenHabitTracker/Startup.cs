using Markdig;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OpenHabitTracker.App;
using OpenHabitTracker.Localization;
using OpenHabitTracker.Services;
using System.Reflection;

namespace OpenHabitTracker;

public static class Startup
{
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        AddDefaultServices(services);

        services.AddSingleton<MarkdownPipeline>(new MarkdownPipelineBuilder().UseAdvancedExtensions().UseSoftlineBreakAsHardlineBreak().Build());

        return services;
    }

    public static IServiceCollection AddServices<TExtension>(this IServiceCollection services) where TExtension : class, IMarkdownExtension, new()
    {
        AddDefaultServices(services);

        services.AddSingleton<MarkdownPipeline>(new MarkdownPipelineBuilder().UseAdvancedExtensions().UseSoftlineBreakAsHardlineBreak().Use<TExtension>().Build());

        return services;
    }

    private static void AddDefaultServices(IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<DatabaseStartup>();
        services.AddScoped<ICultureTarget, ProcessCulture>(); // different in Web
        services.AddScoped<ClientState>();
        services.AddScoped<RemoteDataSync>();
        services.AddScoped<MarkdownToHtml>();
        services.AddScoped<Examples>();
        services.AddScoped<TemplateService>();
        services.AddScoped<ScreenState>();

        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IPriorityService, PriorityService>();
        services.AddScoped<IHabitService, HabitService>();
        services.AddScoped<IItemService, ItemService>();
        services.AddScoped<INoteService, NoteService>();
        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<ITrashService, TrashService>();
        services.AddScoped<ISearchFilterService, SearchFilterService>();
        services.AddScoped<INotificationScheduler, NotificationScheduler>();
        services.AddScoped<NotificationRebuildRelay>(); // different in Maui

        services.AddLocalization(options => options.ResourcesPath = @"Localization\Resources");
        services.AddSingleton<IStringLocalizerFactory, JsonStringLocalizerFactory>();
        services.AddSingleton<IStringLocalizer>(sp =>
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            AssemblyName assemblyName = assembly.GetName();
            string name = assemblyName.Name!;
            return sp.GetRequiredService<IStringLocalizerFactory>().Create(string.Empty, name);
        });
    }
}
