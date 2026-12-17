using Microsoft.AspNetCore.Components.WebView;

namespace OpenHabitTracker.Blazor.Maui;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();

        blazorWebView.BlazorWebViewInitialized += (_, e) => OnBlazorWebViewInitialized(e);
    }

    // Implemented by the platforms that need the WebView itself:
    // Android hands the navigation bar inset to the page, lets it play audio without a tap and walks its history on Back,
    // iOS scrolls the page to the top on a status bar tap.
    partial void OnBlazorWebViewInitialized(BlazorWebViewInitializedEventArgs e);
}
