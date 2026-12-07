namespace OpenHabitTracker.Services;

// The alarm sound of a timer that reached its end, looped until it stops ringing.
public interface IAlarmSound
{
    Task SetRinging(bool ringing);
}
