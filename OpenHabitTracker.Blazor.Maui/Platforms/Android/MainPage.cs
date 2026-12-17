using Microsoft.AspNetCore.Components.WebView;

namespace OpenHabitTracker.Blazor.Maui;

public partial class MainPage
{
    private SafeAreaInsets? _safeAreaInsets;

    partial void OnBlazorWebViewInitialized(BlazorWebViewInitializedEventArgs e)
    {
        _safeAreaInsets = new(e.WebView);

        // The alarm sound starts at the end of a timer, which is no tap.
        e.WebView.Settings.MediaPlaybackRequiresUserGesture = false;

        WebViewBack.Register(e.WebView);
    }
}
