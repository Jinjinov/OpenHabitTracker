// This is a JavaScript module that is loaded on demand.
// It can export any number of functions, and may import other JavaScript modules if required.

export function consoleLog(message) {
    console.log(message);
}

export function setMode(mode) {
    document.documentElement.setAttribute('data-bs-theme', mode);
};

export function setLang(lang) {
    document.documentElement.setAttribute('lang', lang);
}

// The single-digit day, month and hour show whether the locale pads them.
export function getDateTimeParts() {
    const sample = new Date(2026, 0, 5, 9, 5);
    const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'short' });
    const timeFormat = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });
    return {
        date: dateFormat.formatToParts(sample),
        time: timeFormat.formatToParts(sample),
        hourCycle: timeFormat.resolvedOptions().hourCycle ?? ''
    };
}

// Setting the same href again makes the browser load the stylesheet again, so it is set only when it changes.
function setThemeLink(theme) {
    const link = document.getElementById("theme-link");
    const href = `_content/OpenHabitTracker.Blazor/bootstrap/${theme}/bootstrap.min.css`;

    if (link.getAttribute("href") !== href)
        link.setAttribute("href", href);
}

export function setTheme(theme) {
    setThemeLink(theme);
    document.getElementById("custom-theme")?.remove();
}

// The custom theme builds on the default theme, after app.css, so its rules beat those of app.css with the same
// specificity. textContent keeps a "</style>" in the CSS from ever becoming markup.
export function setCustomTheme(css) {
    setThemeLink("default");

    let style = document.getElementById("custom-theme");

    if (!style) {
        style = document.createElement("style");
        style.id = "custom-theme";
        document.head.appendChild(style);
    }

    style.textContent = css;
}

export function getLocalStorageItem(key) {
    return localStorage.getItem(key);
}

export function setLocalStorageItem(key, value) {
    localStorage.setItem(key, value);
}

export function focusElement(element) {
    element.focus();
}

// A finger is the primary pointer.
export function isTouchScreen() {
    return window.matchMedia("(pointer: coarse)").matches;
}

export function setElementProperty(element, property, value) {
    element[property] = value;
}

export function getElementProperty(element, property) {
    return element[property];
}

export function getWindowDimensions() {
    return {
        width: window.innerWidth,
        height: window.innerHeight
    };
}

const widthObservers = new Map();

// Reports the width without the padding, at once and after every change of it.
export function observeElementWidth(id, element, dotnetRef) {
    let lastWidth = 0;

    const observer = new ResizeObserver(entries => {
        // Rounded down, so that what is counted into the width always fits.
        const width = Math.floor(entries[entries.length - 1].contentRect.width);

        // A new height is reported too, and a removed element has the width 0.
        if (width === 0 || width === lastWidth)
            return;

        lastWidth = width;
        dotnetRef.invokeMethodAsync("OnWidthChanged", width).catch(() => { });
    });

    observer.observe(element);
    widthObservers.set(id, observer);
}

// By id, because the element can already be gone.
export function unobserveElementWidth(id) {
    widthObservers.get(id)?.disconnect();
    widthObservers.delete(id);
}

export function saveAsFile(filename, bytesBase64) {
    var link = document.createElement('a');
    link.download = filename;
    link.href = "data:application/octet-stream;base64," + bytesBase64;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
}

function calculateAutoHeight(e) {
    if (e && e.target) {
        const scrollContainer = e.target.closest('.child-column');
        const scrollTop = scrollContainer ? scrollContainer.scrollTop : 0;
        e.target.style.height = 'auto';
        e.target.style.height = this.scrollHeight + 'px';
        e.target.style.overflowY = 'hidden';
        if (scrollContainer) scrollContainer.scrollTop = scrollTop;
    }
}

export function recalculateAutoHeight(textarea) {
    if (textarea) {
        // fire input to trigger autosize in case the text is long
        const inputEvent = new Event('input', { bubbles: false, cancelable: true });
        textarea.dispatchEvent(inputEvent);
    }
}

export function setCalculateAutoHeight(textarea) {
    if (textarea) {
        textarea.oninput = calculateAutoHeight;

        // fire input immediatelly to trigger autosize in case the text is long
        const inputEvent = new Event('input', { bubbles: false, cancelable: true });
        textarea.dispatchEvent(inputEvent);

        textarea.rows = 2;
    }
}

const _scrollKeys = new Set(['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Home', 'End', 'PageUp', 'PageDown']);

export function preventScrollKeys(element) {
    if (element && !element.scrollKeyHandlerAdded) {
        element.addEventListener('keydown', function (event) {
            if (_scrollKeys.has(event.key)) {
                event.preventDefault();
            }
        });
        element.scrollKeyHandlerAdded = true;
    }
}

export function focusElementById(id) {
    document.getElementById(id)?.focus();
}

export function focusAndClick(element) {
    element.focus(); // triggers blur/change on the previously focused input, queuing Blazor events
    setTimeout(() => element.click(), 0); // deferred so Blazor processes the queued events before the click fires
}

export function blurActiveElement() {
    document.activeElement?.blur(); // triggers change on the focused input, queuing a Blazor event
    return new Promise(resolve => setTimeout(resolve, 0)); // resolves after Blazor processes the queued event
}

// A stack, because a dialog can open over another one, and each gives the focus back to where it was.
const _savedFocusElements = [];

export function saveFocus() {
    _savedFocusElements.push(document.activeElement);
}

export function restoreFocus() {
    _savedFocusElements.pop()?.focus();
}

export function trapFocus(container) {
    if (!container || container.focusTrapHandlerAdded) return;
    container.focusTrapHandlerAdded = true;
    container.addEventListener('keydown', function (event) {
        if (event.key !== 'Tab') return;
        const focusable = Array.from(container.querySelectorAll(
            'button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
        ));
        if (focusable.length === 0) return;
        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (event.shiftKey) {
            // The container itself holds the focus when a dialog gives it no field.
            if (document.activeElement === first || document.activeElement === container) {
                event.preventDefault();
                last.focus();
            }
        } else {
            if (document.activeElement === last) {
                event.preventDefault();
                first.focus();
            }
        }
    });
}

export function handleTabKey(textarea) {
    if (textarea && !textarea.tabKeyHandlerAdded) {
        textarea.addEventListener('keydown', function (event) {
            if (event.key === 'Tab') {
                event.preventDefault();

                const start = textarea.selectionStart;
                const end = textarea.selectionEnd;
                const value = textarea.value;
                const selectedText = value.substring(start, end);

                if (event.shiftKey) {
                    // Shift+Tab: unindent affected lines
                    const lineStart = value.lastIndexOf('\n', start - 1) + 1;
                    const lineEnd = end;
                    const lines = value.substring(lineStart, lineEnd).split('\n');
                    let removedInFirst = 0;
                    const newLines = lines.map((line, i) => {
                        if (line.startsWith('\t')) {
                            if (i === 0) removedInFirst = 1;
                            return line.substring(1);
                        }
                        return line;
                    });
                    const newChunk = newLines.join('\n');
                    const removed = (lines.join('\n').length) - newChunk.length;
                    textarea.value = value.substring(0, lineStart) + newChunk + value.substring(lineEnd);
                    textarea.setSelectionRange(Math.max(lineStart, start - removedInFirst), end - removed);
                } else if (selectedText.includes('\n')) {
                    // Tab with multi-line selection: indent each line
                    const lineStart = value.lastIndexOf('\n', start - 1) + 1;
                    const lineEnd = end;
                    const lines = value.substring(lineStart, lineEnd).split('\n');
                    const newChunk = lines.map(line => '\t' + line).join('\n');
                    const added = lines.length;
                    textarea.value = value.substring(0, lineStart) + newChunk + value.substring(lineEnd);
                    textarea.setSelectionRange(start + 1, end + added);
                } else {
                    // Tab with no selection or single-line selection: insert tab at cursor
                    textarea.value = value.substring(0, start) + '\t' + value.substring(end);
                    textarea.setSelectionRange(start + 1, start + 1);
                }

                const inputEvent = new Event('input', { bubbles: true, cancelable: true });
                textarea.dispatchEvent(inputEvent);

                textarea.tabKeyPressed = true;
            }
        });

        // Add blur event listener to trigger change event when the textarea loses focus
        textarea.addEventListener('blur', function () {
            if (textarea.tabKeyPressed) {
                textarea.tabKeyPressed = false;
                const changeEvent = new Event('change', { bubbles: true, cancelable: true });
                textarea.dispatchEvent(changeEvent);
            }
        });

        textarea.tabKeyHandlerAdded = true;
    }
}

export async function requestNotificationPermission() {
    if (!("Notification" in window))
        return false;

    if (Notification.permission === "granted")
        return true;

    // A denied permission cannot be re-requested; only the browser's own UI can change it back.
    if (Notification.permission === "denied")
        return false;

    return await Notification.requestPermission() === "granted";
}

// Coming back from the OS settings page does not reload the app, so whoever shows OS state has to
// re-read it when the app becomes visible again. One reference per name rather than a growing subscription: a
// component that initializes twice replaces its reference instead of adding a second listener.
const visibleRefs = new Map();

export function setVisibleAction(name, dotnetRef) {
    visibleRefs.set(name, dotnetRef);
}

document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible")
        visibleRefs.forEach(dotnetRef => dotnetRef.invokeMethodAsync("OnBecameVisible").catch(() => { }));
});

// The field of an open detail with text that is not saved yet: a detail saves on the change event, which follows the typing.
let unsavedField = null;

document.addEventListener("input", event => {
    if (event.target.closest?.("#habit-component, #task-component, #note-component"))
        unsavedField = event.target;
});

document.addEventListener("change", event => {
    if (event.target === unsavedField)
        unsavedField = null;
});

// A field left without a change event holds its saved text again.
export function hasUnsavedText() {
    return unsavedField !== null && unsavedField === document.activeElement;
}

// Whether something is being typed or a dialog is open.
export function isEditing() {
    return document.querySelector('[aria-modal="true"]') !== null || hasUnsavedText();
}

// The browser releases a screen wake lock whenever the page is hidden, so the lock is requested again
// when the page is visible while a timer still wants it. One request at a time, so a wanted lock is held once.
let wakeLockWanted = false;
let wakeLockSentinel = null;
let wakeLockRequest = null;

export async function setWakeLock(wanted) {
    wakeLockWanted = wanted;

    if (wanted) {
        await requestWakeLock();
    } else {
        const sentinel = wakeLockSentinel;
        wakeLockSentinel = null;
        await sentinel?.release();
    }
}

async function requestWakeLock() {
    if (!wakeLockWanted || wakeLockSentinel || !("wakeLock" in navigator) || document.visibilityState !== "visible")
        return;

    wakeLockRequest ??= navigator.wakeLock.request("screen").then(async sentinel => {
        sentinel.addEventListener("release", () => {
            if (wakeLockSentinel === sentinel)
                wakeLockSentinel = null;
        });

        // The timer stopped while the request was on its way.
        if (wakeLockWanted)
            wakeLockSentinel = sentinel;
        else
            await sentinel.release();
    }).catch(() => {
        // Refused by the platform, for example in a battery saver mode, and the screen sleeps as usual.
    }).finally(() => {
        wakeLockRequest = null;
    });

    await wakeLockRequest;
}

document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible")
        requestWakeLock();
});

// Browsers and WebViews refuse to start audio that no tap or key started, and the end of a timer is neither,
// so the first tap or key anywhere plays the element once, muted, which lets the alarm play it later.
const alarm = new Audio();
alarm.loop = true;

let alarmRinging = false;
let alarmLoading = null;
const unlockEvents = ["click", "keydown", "touchend"];

// Loaded whole into memory, so the element makes no requests of its own, which the browser cancels and retries while it buffers.
// Loaded at the first tap or key rather than with the page, so a page that is only looked at loads nothing.
// A failed load is tried again at the next tap or key.
function loadAlarm() {
    alarmLoading ??= fetch(new URL("alarm.wav", import.meta.url))
        .then(response => response.ok ? response.blob() : Promise.reject(new Error(response.statusText)))
        .then(blob => {
            alarm.src = URL.createObjectURL(blob);
        })
        .catch(() => {
            alarmLoading = null;
        });

    return alarmLoading;
}

function unlockAlarm() {
    if (alarmRinging)
        return;

    // A browser that counts the tap for a while lets the play after the load through; one that does not unlocks at the next tap or key.
    if (!alarm.src) {
        loadAlarm().then(() => {
            if (alarm.src)
                unlockAlarm();
        });

        return;
    }

    // The element stays muted after this play: a pause stops it producing sound, but what it already handed to the audio output
    // still plays, with the mute applied as it plays, so only setAlarm unmutes it, right before the alarm plays.
    alarm.muted = true;

    alarm.play().then(() => {
        unlockEvents.forEach(type => document.removeEventListener(type, unlockAlarm, true));

        if (!alarmRinging) {
            alarm.pause();
            alarm.currentTime = 0;
        }
    }).catch(() => {
        // Not a gesture this browser counts, so the next tap or key tries again.
    });
}

unlockEvents.forEach(type => document.addEventListener(type, unlockAlarm, true));

export function setAlarm(ringing) {
    alarmRinging = ringing;

    if (ringing) {
        loadAlarm().then(() => {
            if (!alarmRinging)
                return;

            alarm.muted = false;
            alarm.currentTime = 0;
            alarm.play().catch(() => {
                // No tap or key since the app opened, so the alarm shows without its sound.
            });
        });
    } else {
        alarm.pause();
        alarm.currentTime = 0;
    }
}

// A timer overlay holds the focus while it shows, so its keys never reach the page under it.
// Whatever takes the focus meanwhile, like the quantity dialog opening under the alarm, gets it when the overlay goes;
// otherwise the element that had it before, or the fallback when that one is gone.
let focusOverlay = null;
let focusAfterOverlay = null;

export function holdFocus(element) {
    if (!focusOverlay)
        focusAfterOverlay = document.activeElement;

    focusOverlay = element;
    element.focus();
}

export function releaseFocus(fallbackSelector) {
    focusOverlay = null;

    const target = focusAfterOverlay?.isConnected && focusAfterOverlay !== document.body ? focusAfterOverlay : document.querySelector(fallbackSelector);
    focusAfterOverlay = null;

    target?.focus();
}

document.addEventListener("focusin", event => {
    if (!focusOverlay || focusOverlay.contains(event.target))
        return;

    if (!focusOverlay.isConnected) {
        focusOverlay = null;
        return;
    }

    focusAfterOverlay = event.target;
    focusOverlay.focus();
}, true);

// "default", "granted" or "denied", or "" where the browser has no Notification API at all.
export function getNotificationPermission() {
    if (!("Notification" in window))
        return "";

    return Notification.permission;
}

export function showNotification(title, body, route, dotnetRef) {
    if (!("Notification" in window) || Notification.permission !== "granted")
        return;

    const notification = new Notification(title, { body: body });

    notification.onclick = () => {
        window.focus();
        notification.close();
        dotnetRef.invokeMethodAsync("OnNotificationActivated", route).catch(() => { });
    };
}
