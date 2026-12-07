using Android.Views;

namespace OpenHabitTracker.Blazor.Maui;

public sealed partial class MauiScreen
{
    // Low, but not 0, which is the BRIGHTNESS_OVERRIDE_OFF constant rather than a brightness.
    private const float DimmedBrightness = 0.01f;

    // The brightness of the app's own window: it needs no permission, and it stops applying when the app leaves the screen.
    partial void SetBrightness(bool dimmed)
    {
        if (Platform.CurrentActivity?.Window is not Android.Views.Window window || window.Attributes is not WindowManagerLayoutParams attributes)
            return;

        attributes.ScreenBrightness = dimmed ? DimmedBrightness : WindowManagerLayoutParams.BrightnessOverrideNone;

        window.Attributes = attributes;
    }
}
