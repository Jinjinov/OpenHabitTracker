using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.App;

public enum TimerState
{
    Running,
    Paused,
    Ended,
}

// The timer of one habit or task: its elapsed time, its pause, its end, its alarm, and what it wants from the screen.
// It saves nothing; its owner saves on its events.
// Its timer calls back on any thread, so every member takes the lock, and the events are raised outside it.
public sealed class TimerSession : IDisposable
{
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    // While the timer runs, the dim overlay comes back after this long without input.
    public static readonly TimeSpan DimAfter = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();

    private readonly TimeProvider _timeProvider;

    private readonly Func<TimeSpan?> _duration;

    private readonly Func<SettingsModel> _settings;

    private readonly Func<bool> _isRunningInData;

    private ITimer? _timer;

    private TimerState _state;

    private DateTime _startedAt;

    private DateTime? _pausedAt;

    private TimeSpan _endedElapsed;

    // An end that passed while no detail was open ends without the alarm, because a late alarm would mislead.
    private bool _endPassedBeforeTheFirstTick;

    private bool _ringing;

    private DateTime _ringingSince;

    private bool _dimmed;

    private DateTime _lastInputAt;

    public ContentType ContentType { get; }

    public long Id { get; }

    // The moment of the pause, for the owner to save.
    public event Action<DateTime>? Paused;

    // The moment of the resume; the start moves later by the length of the pause.
    public event Action<DateTime>? Resumed;

    // The new start of a reset.
    public event Action<DateTime>? Restarted;

    // Raised once, by Stop or by reaching the duration, never when the item was completed elsewhere.
    public event Action? Completed;

    // Raised on every tick and every change, for the owner to render.
    public event Action? Changed;

    private TimerSession(ContentType contentType, long id, DateTime startedAt, DateTime? pausedAt, bool startedNow, Func<TimeSpan?> duration, Func<SettingsModel> settings, Func<bool> isRunningInData, TimeProvider timeProvider)
    {
        ContentType = contentType;
        Id = id;

        _timeProvider = timeProvider;
        _duration = duration;
        _settings = settings;
        _isRunningInData = isRunningInData;

        _startedAt = startedAt;
        _pausedAt = pausedAt;
        _state = pausedAt is null ? TimerState.Running : TimerState.Paused;

        DateTime now = Now;

        _endPassedBeforeTheFirstTick = !startedNow && _state == TimerState.Running && duration() is TimeSpan limit && now - startedAt >= limit;

        _dimmed = startedNow;
        _lastInputAt = now;

        _timer = timeProvider.CreateTimer(_ => OnTick(), null, TickInterval, TickInterval);
    }

    // A timer the user has just started, with the start the owner has saved.
    public static TimerSession Started(ContentType contentType, long id, DateTime startedAt, Func<TimeSpan?> duration, Func<SettingsModel> settings, Func<bool> isRunningInData, TimeProvider timeProvider)
    {
        return new(contentType, id, startedAt, null, true, duration, settings, isRunningInData, timeProvider);
    }

    // A running or paused timer from the saved data, when its detail opens.
    public static TimerSession Restored(ContentType contentType, long id, DateTime startedAt, DateTime? pausedAt, Func<TimeSpan?> duration, Func<SettingsModel> settings, Func<bool> isRunningInData, TimeProvider timeProvider)
    {
        return new(contentType, id, startedAt, pausedAt, false, duration, settings, isRunningInData, timeProvider);
    }

    private DateTime Now => _timeProvider.GetLocalNow().DateTime;

    public TimerState State
    {
        get { lock (_gate) return _state; }
    }

    public DateTime StartedAt
    {
        get { lock (_gate) return _startedAt; }
    }

    public DateTime? PausedAt
    {
        get { lock (_gate) return _pausedAt; }
    }

    public TimeSpan Elapsed
    {
        get { lock (_gate) return GetElapsed(Now); }
    }

    // Null for a timer without a duration, which has no end.
    public TimeSpan? Remaining
    {
        get
        {
            lock (_gate)
            {
                if (_duration() is not TimeSpan duration)
                    return null;

                TimeSpan remaining = duration - GetElapsed(Now);

                return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
            }
        }
    }

    public bool IsRinging
    {
        get { lock (_gate) return _ringing; }
    }

    // The alarm and the dimming apply only to a running timer with a duration, and the ringing keeps the screen awake.
    public bool WantsAwake
    {
        get
        {
            lock (_gate)
            {
                SettingsModel settings = _settings();

                return _ringing || (_state == TimerState.Running && _duration() is not null && (settings.TimerAlarm || settings.TimerDim != TimerDim.Off));
            }
        }
    }

    public bool WantsDim
    {
        get
        {
            lock (_gate)
                return _dimmed && _state == TimerState.Running && _duration() is not null && _settings().TimerDim != TimerDim.Off;
        }
    }

    public bool ShowsRemainingTime
    {
        get { lock (_gate) return _settings().TimerDim == TimerDim.BlackWithRemainingTime; }
    }

    private TimeSpan GetElapsed(DateTime now)
    {
        TimeSpan elapsed = _state switch
        {
            TimerState.Paused => _pausedAt!.Value - _startedAt,
            TimerState.Ended => _endedElapsed,
            _ => now - _startedAt
        };

        return elapsed > TimeSpan.Zero ? elapsed : TimeSpan.Zero;
    }

    public void Pause()
    {
        DateTime now;

        lock (_gate)
        {
            if (_state != TimerState.Running)
                return;

            now = Now;

            _pausedAt = now;
            _state = TimerState.Paused;
        }

        Paused?.Invoke(now);
        Changed?.Invoke();
    }

    public void Resume()
    {
        DateTime now;

        lock (_gate)
        {
            if (_state != TimerState.Paused)
                return;

            now = Now;

            _startedAt = TimerPause.ResumedStart(_startedAt, _pausedAt!.Value, now);
            _pausedAt = null;
            _state = TimerState.Running;

            Dim(now);
        }

        Resumed?.Invoke(now);
        Changed?.Invoke();
    }

    // Counts from zero again, running, so it counts as a start.
    public void Reset()
    {
        DateTime now;

        lock (_gate)
        {
            if (_state == TimerState.Ended)
                return;

            now = Now;

            _startedAt = now;
            _pausedAt = null;
            _state = TimerState.Running;

            Dim(now);
        }

        Restarted?.Invoke(now);
        Changed?.Invoke();
    }

    // Stop, or Mark as done, before the end: no alarm. A paused timer keeps the elapsed time of its pause.
    public void Stop()
    {
        lock (_gate)
        {
            if (_state == TimerState.Ended)
                return;

            End(Now, ring: false);
        }

        Completed?.Invoke();
        Changed?.Invoke();
    }

    public void Dismiss()
    {
        lock (_gate)
        {
            if (!_ringing)
                return;

            _ringing = false;

            StopTimer();
        }

        Changed?.Invoke();
    }

    // A tap or a key anywhere in the app removes the dim overlay, and the overlay comes back after DimAfter without another one.
    // Every key reaches this, so only one that removes the overlay is a change.
    public void Input()
    {
        bool undimmed;

        lock (_gate)
        {
            if (_state != TimerState.Running)
                return;

            undimmed = _dimmed;

            _dimmed = false;
            _lastInputAt = Now;
        }

        if (undimmed)
            Changed?.Invoke();
    }

    private void Dim(DateTime now)
    {
        _dimmed = true;
        _lastInputAt = now;
    }

    private void End(DateTime now, bool ring)
    {
        _endedElapsed = GetElapsed(now);
        _pausedAt = null;
        _state = TimerState.Ended;
        _dimmed = false;
        _ringing = ring;
        _ringingSince = now;

        if (!ring)
            StopTimer();
    }

    private void OnTick()
    {
        bool completed = false;

        lock (_gate)
        {
            if (_timer is null)
                return;

            DateTime now = Now;

            bool endPassedBeforeTheFirstTick = _endPassedBeforeTheFirstTick;
            _endPassedBeforeTheFirstTick = false;

            if (_state != TimerState.Ended && !_isRunningInData())
            {
                // Completed from the list or the calendar: the same as Stop, and the completion is already saved.
                End(now, ring: false);
            }
            else if (_state == TimerState.Running && _duration() is TimeSpan duration && now - _startedAt >= duration)
            {
                End(now, ring: !endPassedBeforeTheFirstTick && _settings().TimerAlarm);
                completed = true;
            }
            else if (_state == TimerState.Running && !_dimmed && now - _lastInputAt >= DimAfter)
            {
                _dimmed = true;
            }
            else if (_ringing && _settings().TimerRingSeconds > 0 && now - _ringingSince >= TimeSpan.FromSeconds(_settings().TimerRingSeconds))
            {
                _ringing = false;

                StopTimer();
            }
        }

        if (completed)
            Completed?.Invoke();

        Changed?.Invoke();
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            StopTimer();

            if (_state != TimerState.Ended)
                _endedElapsed = GetElapsed(Now);

            _state = TimerState.Ended;
            _pausedAt = null;
            _ringing = false;
            _dimmed = false;
        }
    }
}
