using Microsoft.AspNetCore.Components.WebView;

namespace OpenHabitTracker.Blazor.Maui;

public partial class MainPage
{
    private StatusBarTap? _statusBarTap;

    partial void OnBlazorWebViewInitialized(BlazorWebViewInitializedEventArgs e)
    {
        _statusBarTap = new(e.WebView);
    }
}
