namespace OpenHabitTracker.Data;

// The one custom theme, kept apart from the database so it stays out of the settings and every backup.
public interface ICustomThemeStore
{
    DataLocation DataLocation { get; }

    // Null when there is no theme.
    Task<string?> Load();

    Task Save(string css);

    Task Delete();
}
