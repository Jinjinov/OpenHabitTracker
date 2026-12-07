using Microsoft.JSInterop;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.Blazor;

// The Screen Wake Lock API, in a browser and in the WebViews that have it: WebView2 grants it on the https virtual host.
// A web page has no brightness API, so the dim overlay alone dims the screen.
public sealed class BrowserScreen(IJsInterop jsInterop) : IScreen
{
    private readonly IJsInterop _jsInterop = jsInterop;

    public async Task KeepAwake(bool keepAwake)
    {
        try
        {
            await _jsInterop.SetWakeLock(keepAwake);
        }
        catch (JSDisconnectedException)
        {
            // On Blazor Server the release on closing can come after the circuit is gone, when no page is left to call.
        }
    }

    public Task SetDimmed(bool dimmed)
    {
        return Task.CompletedTask;
    }
}
