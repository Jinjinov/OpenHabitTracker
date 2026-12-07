using Foundation;
using System.Runtime.InteropServices;
using UIKit;

namespace OpenHabitTracker.Blazor.Maui;

public sealed partial class MauiScreen
{
    private static readonly NFloat _dimmedBrightness = new(0.01);

    // The user's brightness while the app dims the screen, and null while it does not.
    private NFloat? _userBrightness;

    private bool _dimmed;

    private NSObject? _resignObserver;

    private NSObject? _activeObserver;

    private static UIScreen? Screen => Platform.GetCurrentUIViewController()?.View?.Window?.WindowScene?.Screen;

    // The screen's brightness is the system brightness, so the user's value comes back whenever the overlay goes
    // and whenever the app leaves the screen, and the dimming returns with the app.
    partial void SetBrightness(bool dimmed)
    {
        _dimmed = dimmed;

        _resignObserver ??= UIApplication.Notifications.ObserveWillResignActive((_, _) => Restore());
        _activeObserver ??= UIApplication.Notifications.ObserveDidBecomeActive((_, _) =>
        {
            if (_dimmed)
                Dim();
        });

        if (dimmed)
            Dim();
        else
            Restore();
    }

    private void Dim()
    {
        if (Screen is not UIScreen screen)
            return;

        _userBrightness ??= screen.Brightness;

        screen.Brightness = _dimmedBrightness;
    }

    private void Restore()
    {
        if (_userBrightness is not NFloat brightness || Screen is not UIScreen screen)
            return;

        screen.Brightness = brightness;

        _userBrightness = null;
    }
}
