using OpenHabitTracker.Data;
using OpenHabitTracker.Dto;

namespace OpenHabitTracker.Blazor.Web.ApiClient;

// The theme of the server the app is logged in to.
public class RemoteCustomThemeStore(ThemeClient client, TimeProvider timeProvider) : ICustomThemeStore
{
    private static readonly TimeSpan _loadTimeout = TimeSpan.FromSeconds(10);

    private readonly ThemeClient _client = client;
    private readonly TimeProvider _timeProvider = timeProvider;

    public DataLocation DataLocation => DataLocation.Remote;

    // An unreachable server, or one that does not answer in time, has no theme to show, so the app shows the default.
    public async Task<string?> Load()
    {
        using CancellationTokenSource timeout = new(_loadTimeout, _timeProvider);

        try
        {
            CustomThemeDto theme = await _client.GetThemeAsync(timeout.Token);

            return theme.Css;
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && timeout.IsCancellationRequested))
        {
            return null;
        }
    }

    public async Task Save(string css)
    {
        await _client.SaveThemeAsync(new CustomThemeDto { Css = css });
    }

    public async Task Delete()
    {
        await _client.DeleteThemeAsync();
    }
}
