namespace OpenHabitTracker.Services;

// What only the host can do to the screen while a timer runs.
public interface IScreen
{
    // Keeps the display on while a timer with the alarm or the dimming runs, and lets it sleep again.
    Task KeepAwake(bool keepAwake);

    // Lowers the brightness while the dim overlay shows, and gives back what the user had when it goes.
    // A host without a brightness API leaves the dimming to the overlay.
    Task SetDimmed(bool dimmed);
}
