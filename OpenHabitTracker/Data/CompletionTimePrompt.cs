namespace OpenHabitTracker.Data;

// When marking a habit done asks for the time it was done.
// Never is the zero member, so an existing row, an older backup and an existing IndexedDB record read as never.
public enum CompletionTimePrompt
{
    Never,
    PastDays,
    Always,
}
