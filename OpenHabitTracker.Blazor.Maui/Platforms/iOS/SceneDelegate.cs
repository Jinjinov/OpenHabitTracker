using Foundation;

namespace OpenHabitTracker.Blazor.Maui;

// Info.plist names this class. An app built with the iOS 27 SDK that has no scene delegate crashes at launch on iOS 27 and macOS 27.
[Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
}
