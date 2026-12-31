using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using OpenHabitTracker.Localization;
using System.Text;

namespace OpenHabitTracker.Blazor;

// This class provides an example of how JavaScript functionality can be wrapped in a .NET class for easy consumption.
// The associated JavaScript module is loaded on demand when first needed.
// This class can be registered as scoped DI service and then injected into Blazor components for use.

public class Dimensions
{
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class JsInterop(IJSRuntime jsRuntime) : IJsInterop, IAsyncDisposable
{
    private readonly Lazy<Task<IJSObjectReference>> _moduleTask = new(() => jsRuntime.InvokeAsync<IJSObjectReference>("import", "./_content/OpenHabitTracker.Blazor/jsInterop.js").AsTask());

    public async ValueTask ConsoleLog(string message)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("consoleLog", message);
    }

    public async ValueTask SetMode(string mode)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setMode", mode);
    }

    public async ValueTask SetLang(string lang)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setLang", lang);
    }

    public async ValueTask<BrowserDateTimeParts> GetDateTimeParts()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<BrowserDateTimeParts>("getDateTimeParts");
    }

    public async ValueTask SetTheme(string theme)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setTheme", theme);
    }

    public async ValueTask SetCustomTheme(string css)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setCustomTheme", css);
    }

    public async ValueTask<string?> GetLocalStorageItem(string key)
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<string?>("getLocalStorageItem", key);
    }

    public async ValueTask SetLocalStorageItem(string key, string value)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setLocalStorageItem", key, value);
    }

    public async ValueTask FocusElement(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("focusElement", element);
    }

    public async ValueTask FocusElementById(string id)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("focusElementById", id);
    }

    public async ValueTask<bool> IsTouchScreen()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<bool>("isTouchScreen");
    }

    public async ValueTask FocusAndClick(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("focusAndClick", element);
    }

    public async ValueTask BlurActiveElement()
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("blurActiveElement");
    }

    public async ValueTask TrapFocus(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("trapFocus", element);
    }

    public async ValueTask SaveFocus()
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("saveFocus");
    }

    public async ValueTask RestoreFocus()
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("restoreFocus");
    }

    public async ValueTask SetElementProperty(ElementReference element, string property, object value)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setElementProperty", element, property, value);
    }

    public async ValueTask<T> GetElementProperty<T>(ElementReference element, string property)
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<T>("getElementProperty", element, property);
    }

    public async Task<Dimensions> GetWindowDimensions()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<Dimensions>("getWindowDimensions");
    }

    public async ValueTask ObserveElementWidth(string id, ElementReference element, object dotnetRef)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("observeElementWidth", id, element, dotnetRef);
    }

    public async ValueTask UnobserveElementWidth(string id)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("unobserveElementWidth", id);
    }

    public async ValueTask SaveAsUTF8(string filename, string content)
    {
        byte[] data = Encoding.UTF8.GetBytes(content);

        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("saveAsFile", filename, Convert.ToBase64String(data));
    }

    public async ValueTask SetCalculateAutoHeight(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setCalculateAutoHeight", element);
    }

    public async ValueTask HandleTabKey(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("handleTabKey", element);
    }

    public async ValueTask PreventScrollKeys(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("preventScrollKeys", element);
    }

    public async ValueTask<bool> RequestNotificationPermission()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<bool>("requestNotificationPermission");
    }

    public async ValueTask SetVisibleAction(string name, object dotnetRef)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setVisibleAction", name, dotnetRef);
    }

    public async ValueTask<bool> HasUnsavedText()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<bool>("hasUnsavedText");
    }

    public async ValueTask<bool> IsEditing()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<bool>("isEditing");
    }

    public async ValueTask<string> GetNotificationPermission()
    {
        IJSObjectReference module = await _moduleTask.Value;
        return await module.InvokeAsync<string>("getNotificationPermission");
    }

    public async ValueTask ShowNotification(string title, string body, string route, object dotnetRef)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("showNotification", title, body, route, dotnetRef);
    }

    public async ValueTask SetWakeLock(bool wanted)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setWakeLock", wanted);
    }

    public async ValueTask SetAlarm(bool ringing)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("setAlarm", ringing);
    }

    public async ValueTask HoldFocus(ElementReference element)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("holdFocus", element);
    }

    public async ValueTask ReleaseFocus(string fallbackSelector)
    {
        IJSObjectReference module = await _moduleTask.Value;
        await module.InvokeVoidAsync("releaseFocus", fallbackSelector);
    }

    public async ValueTask DisposeAsync()
    {
        if (_moduleTask.IsValueCreated)
        {
            try
            {
                IJSObjectReference module = await _moduleTask.Value;
                await module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // On Blazor Server the scope is disposed after the circuit is gone, and the module with it.
            }
        }
    }
}
