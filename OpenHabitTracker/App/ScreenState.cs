using OpenHabitTracker.Services;

namespace OpenHabitTracker.App;

// What the running timers want from the screen, applied to the host and the sound, and read by the overlays.
// Its owners call it on their renderer, so the host and the sound reach the WebView from the thread it expects.
public sealed class ScreenState(IScreen screen, IAlarmSound alarmSound) : IDisposable
{
    private readonly IScreen _screen = screen;

    private readonly IAlarmSound _alarmSound = alarmSound;

    private readonly List<TimerSession> _sessions = [];

    // What the host and the sound were last asked for, so a tick that changes nothing calls nothing.
    private bool _awake;

    private bool _dimmed;

    private bool _ringing;

    // Raised after every update, for the overlays to render.
    public event Action? Changed;

    // Several sessions combine simply: the screen stays awake, dimmed or ringing while any one of them wants it,
    // and the overlay shows the remaining time of the last one added that dims.
    private TimerSession? Dimming => _sessions.LastOrDefault(x => x.WantsDim);

    public bool ShowsDimOverlay => Dimming is not null;

    public bool ShowsRemainingTime => Dimming?.ShowsRemainingTime == true;

    public TimeSpan? Remaining => Dimming?.Remaining;

    public bool IsRinging => _sessions.Any(x => x.IsRinging);

    public Task Add(TimerSession session)
    {
        if (!_sessions.Contains(session))
            _sessions.Add(session);

        return Update();
    }

    public Task Remove(TimerSession session)
    {
        _sessions.Remove(session);

        return Update();
    }

    // A tap or a key on the dim overlay or anywhere else in the app; without a timer it is nothing to the screen.
    public Task Input()
    {
        if (_sessions.Count == 0)
            return Task.CompletedTask;

        foreach (TimerSession session in _sessions)
            session.Input();

        return Update();
    }

    // A tap or a key on the "Time is up" overlay.
    public Task Dismiss()
    {
        foreach (TimerSession session in _sessions)
            session.Dismiss();

        return Update();
    }

    public async Task Update()
    {
        bool awake = _sessions.Any(x => x.WantsAwake);
        bool dimmed = _sessions.Any(x => x.WantsDim);
        bool ringing = _sessions.Any(x => x.IsRinging);

        if (awake || dimmed || ringing)
            await Apply(awake, dimmed, ringing);
        else
            await Release();

        Changed?.Invoke();
    }

    // The one way back to an ordinary screen: no sound, no wake lock and the user's brightness,
    // while the overlays follow from no session wanting them.
    private Task Release()
    {
        return Apply(awake: false, dimmed: false, ringing: false);
    }

    // The fields change before the calls, so an update that starts while a call is on its way compares with what was asked.
    private async Task Apply(bool awake, bool dimmed, bool ringing)
    {
        bool awakeChanged = awake != _awake;
        bool dimmedChanged = dimmed != _dimmed;
        bool ringingChanged = ringing != _ringing;

        _awake = awake;
        _dimmed = dimmed;
        _ringing = ringing;

        if (ringingChanged)
            await _alarmSound.SetRinging(ringing);

        if (awakeChanged)
            await _screen.KeepAwake(awake);

        if (dimmedChanged)
            await _screen.SetDimmed(dimmed);
    }

    public void Dispose()
    {
        _sessions.Clear();

        _ = Release();
    }
}
