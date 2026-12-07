using Microsoft.JSInterop;
using OpenHabitTracker.Services;

namespace OpenHabitTracker.Blazor;

// An audio element in the WebView, the same on every host.
public sealed class AlarmSound(IJsInterop jsInterop) : IAlarmSound
{
    private readonly IJsInterop _jsInterop = jsInterop;

    public async Task SetRinging(bool ringing)
    {
        try
        {
            await _jsInterop.SetAlarm(ringing);
        }
        catch (JSDisconnectedException)
        {
            // On Blazor Server the stop on closing can come after the circuit is gone, when no page is left to call.
        }
    }
}
