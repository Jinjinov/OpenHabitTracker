using OpenHabitTracker.Services;

namespace OpenHabitTracker.Blazor.Maui;

public sealed partial class MauiScreen : IScreen
{
    public Task KeepAwake(bool keepAwake)
    {
        return MainThread.InvokeOnMainThreadAsync(() => DeviceDisplay.Current.KeepScreenOn = keepAwake);
    }

    public Task SetDimmed(bool dimmed)
    {
        return MainThread.InvokeOnMainThreadAsync(() => SetBrightness(dimmed));
    }

    // Implemented by the platforms with a brightness API, Android and iOS; elsewhere the dim overlay alone dims the screen.
    partial void SetBrightness(bool dimmed);
}
