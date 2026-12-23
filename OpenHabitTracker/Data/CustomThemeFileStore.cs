using System.Text;

namespace OpenHabitTracker.Data;

// The theme as a file in the folder that holds the database.
public class CustomThemeFileStore(string folder) : ICustomThemeStore
{
    public const string FileName = "CustomTheme.css";

    private readonly string _folder = folder;

    private string FilePath => Path.Combine(_folder, FileName);

    public DataLocation DataLocation => DataLocation.Local;

    private const int MoveAttempts = 20;

    private static readonly TimeSpan _moveRetryDelay = TimeSpan.FromMilliseconds(50);

    public async Task<string?> Load()
    {
        try
        {
            using FileStream stream = new(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using StreamReader reader = new(stream, Encoding.UTF8);

            return await reader.ReadToEndAsync();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    // On the server the API and every circuit can save at once, so each save writes a file of its own and moves it
    // into place, and a reader never sees half a theme. A file a crash leaves behind is never read, and nothing
    // deletes it, because that could delete the file of a save still running.
    // Windows cannot replace a file that is open, so the move waits for a read to finish, for up to a second.
    public async Task Save(string css)
    {
        string temporary = Path.Combine(_folder, $"{FileName}.{Guid.NewGuid():N}.tmp");

        await File.WriteAllTextAsync(temporary, css);

        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temporary, FilePath, overwrite: true);

                    return;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < MoveAttempts)
                {
                    await Task.Delay(_moveRetryDelay);
                }
            }
        }
        catch
        {
            File.Delete(temporary);

            throw;
        }
    }

    public Task Delete()
    {
        File.Delete(FilePath);

        return Task.CompletedTask;
    }
}
