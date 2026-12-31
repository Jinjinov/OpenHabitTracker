using Microsoft.AspNetCore.Components;
using OpenHabitTracker.Localization;

namespace OpenHabitTracker.Blazor;

public interface IJsInterop
{
    ValueTask ConsoleLog(string message);
    ValueTask SetMode(string mode);
    ValueTask SetLang(string lang);
    ValueTask<BrowserDateTimeParts> GetDateTimeParts();
    ValueTask SetTheme(string theme);
    ValueTask SetCustomTheme(string css);
    ValueTask<string?> GetLocalStorageItem(string key);
    ValueTask SetLocalStorageItem(string key, string value);
    ValueTask FocusElement(ElementReference element);
    ValueTask FocusElementById(string id);
    ValueTask FocusAndClick(ElementReference element);
    ValueTask BlurActiveElement();
    ValueTask<bool> IsTouchScreen();
    ValueTask TrapFocus(ElementReference element);
    ValueTask SaveFocus();
    ValueTask RestoreFocus();
    ValueTask SetElementProperty(ElementReference element, string property, object value);
    ValueTask<T> GetElementProperty<T>(ElementReference element, string property);
    Task<Dimensions> GetWindowDimensions();
    ValueTask ObserveElementWidth(string id, ElementReference element, object dotnetRef);
    ValueTask UnobserveElementWidth(string id);
    ValueTask SaveAsUTF8(string filename, string content);
    ValueTask SetCalculateAutoHeight(ElementReference element);
    ValueTask HandleTabKey(ElementReference element);
    ValueTask PreventScrollKeys(ElementReference element);
    ValueTask<bool> RequestNotificationPermission();

    ValueTask<string> GetNotificationPermission();

    ValueTask SetVisibleAction(string name, object dotnetRef);
    ValueTask<bool> HasUnsavedText();
    ValueTask<bool> IsEditing();
    ValueTask ShowNotification(string title, string body, string route, object dotnetRef);
    ValueTask SetWakeLock(bool wanted);
    ValueTask SetAlarm(bool ringing);
    ValueTask HoldFocus(ElementReference element);
    ValueTask ReleaseFocus(string fallbackSelector);
}
