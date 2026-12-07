namespace OpenHabitTracker.Data;

// What covers the screen while a timer with a duration runs.
// Off is the zero member, so an existing row, an older backup and an existing IndexedDB record read as off.
public enum TimerDim
{
    Off,
    Black,
    BlackWithRemainingTime,
}
