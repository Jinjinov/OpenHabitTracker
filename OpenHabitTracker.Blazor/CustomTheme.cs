using OpenHabitTracker.App;
using OpenHabitTracker.Data;

namespace OpenHabitTracker.Blazor;

// The custom theme of the data location the app shows, and the one way a theme reaches the page.
public class CustomTheme(IEnumerable<ICustomThemeStore> stores, ClientState clientState, IJsInterop jsInterop)
{
    // The value Settings.Theme holds while the custom theme is picked.
    public const string Name = "custom";

    private readonly Dictionary<DataLocation, ICustomThemeStore> _stores = stores.ToDictionary(x => x.DataLocation);
    private readonly ClientState _clientState = clientState;
    private readonly IJsInterop _jsInterop = jsInterop;

    // The data location switch the CSS was loaded after, null before the first load.
    private int? _loadedAfterSwitch;
    private string? _css;

    // The CSS the page holds, so the same theme is not sent through JS interop again.
    private string? _appliedCss;

    // Loaded once after each switch of the data location. A refresh runs the look again after every change the
    // server reports, and it must not download the theme each time. A logout and a login are two switches, so a
    // theme another session changed on the server in between is loaded again.
    public async Task<string?> GetCss()
    {
        if (_loadedAfterSwitch != _clientState.DataLocationSwitches)
        {
            _css = _stores.TryGetValue(_clientState.DataLocation, out ICustomThemeStore? store) ? await store.Load() : null;
            _loadedAfterSwitch = _clientState.DataLocationSwitches;
        }

        return _css;
    }

    public async Task Save(string css)
    {
        await _stores[_clientState.DataLocation].Save(css);

        _css = css;
        _loadedAfterSwitch = _clientState.DataLocationSwitches;
    }

    // The example theme the app carries, from its embedded resource, which reads the same way on every host.
    public static string ExampleCss => _exampleCss.Value;

    private static readonly Lazy<string> _exampleCss = new(() =>
    {
        using Stream stream = typeof(CustomTheme).Assembly.GetManifestResourceStream("ExampleTheme.css")!;
        using StreamReader reader = new(stream);

        return reader.ReadToEnd();
    });

    // The custom theme with no CSS to show, which a backup from another device or a deleted file can cause, shows the default theme
    // and leaves the setting as it is, so the theme comes back once it exists again.
    public async Task Apply(string theme)
    {
        if (theme == Name && await GetCss() is string css)
        {
            if (css != _appliedCss)
            {
                await _jsInterop.SetCustomTheme(css);
                _appliedCss = css;
            }

            return;
        }

        await _jsInterop.SetTheme(theme == Name ? "default" : theme);
        _appliedCss = null;
    }
}
