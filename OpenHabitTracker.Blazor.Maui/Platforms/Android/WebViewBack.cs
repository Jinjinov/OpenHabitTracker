using AndroidX.Activity;
using WebView = Android.Webkit.WebView;

namespace OpenHabitTracker.Blazor.Maui;

// Back walks the page's history, and leaves the app once there is none.
// The WebView answers CanGoBack with false for history entries a page added before the user ever touched it,
// like the start page's redirect, and with true from the first tap on, without any navigation in between.
// So the answer is asked at every press: a callback whose enabled state is set at the last navigation
// would still say no after that tap, and Back would leave the app with history left to walk.
// MAUI's own BlazorWebView callback is such a callback: https://github.com/dotnet/maui/issues/41972
// Once that is fixed, this class and its registration in MainPage go.
public class WebViewBack : OnBackPressedCallback
{
    private readonly WeakReference<WebView> _webView;

    private readonly OnBackPressedDispatcher _dispatcher;

    private WebViewBack(WebView webView, OnBackPressedDispatcher dispatcher)
        : base(true)
    {
        _webView = new(webView);
        _dispatcher = dispatcher;
    }

    // Tied to the activity's lifecycle, so the dispatcher drops the callback when the activity is destroyed.
    public static void Register(WebView webView)
    {
        if (Platform.CurrentActivity is ComponentActivity activity)
            activity.OnBackPressedDispatcher.AddCallback(activity, new WebViewBack(webView, activity.OnBackPressedDispatcher));
    }

    public override void HandleOnBackPressed()
    {
        if (_webView.TryGetTarget(out WebView? webView) && webView.IsAttachedToWindow && webView.HasWindowFocus && webView.CanGoBack())
        {
            webView.GoBack();
            return;
        }

        // Steps aside for this press, so the callbacks under it and finally the activity handle it.
        Enabled = false;
        _dispatcher.OnBackPressed();
        Enabled = true;
    }
}
