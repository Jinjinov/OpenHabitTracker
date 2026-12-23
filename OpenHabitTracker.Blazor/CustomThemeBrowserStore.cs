using OpenHabitTracker.Data;

namespace OpenHabitTracker.Blazor;

// The browser has no file system, so the theme is a localStorage item, outside IndexedDB and outside the export.
public class CustomThemeBrowserStore(IJsInterop jsInterop) : ICustomThemeStore
{
    private const string Key = "CustomTheme";

    private readonly IJsInterop _jsInterop = jsInterop;

    public DataLocation DataLocation => DataLocation.Local;

    public async Task<string?> Load() => await _jsInterop.GetLocalStorageItem(Key);

    public async Task Save(string css) => await _jsInterop.SetLocalStorageItem(Key, css);

    public async Task Delete() => await _jsInterop.SetLocalStorageItem(Key, null);
}
