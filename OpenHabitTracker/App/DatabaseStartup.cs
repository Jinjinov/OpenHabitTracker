using Microsoft.Extensions.Logging;
using OpenHabitTracker.Data;

namespace OpenHabitTracker.App;

// Opens the device's database before the window exists, where an exception would close the app without a word.
// The failure is kept for the page, which shows it with its details.
public class DatabaseStartup(ILogger<DatabaseStartup> logger)
{
    private readonly ILogger<DatabaseStartup> _logger = logger;

    public Exception? Failure { get; private set; }

    public void Initialize(IDataAccess dataAccess)
    {
        try
        {
            dataAccess.Initialize().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            Failure = exception;

            _logger.LogCritical(exception, "The local database could not be opened");
        }
    }
}
