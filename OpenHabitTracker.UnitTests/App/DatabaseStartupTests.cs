using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenHabitTracker.App;
using OpenHabitTracker.Data;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class DatabaseStartupTests
{
    [Test]
    public void Initialize_StoreOpens_NoFailure()
    {
        IDataAccess dataAccess = Substitute.For<IDataAccess>();
        DatabaseStartup sut = new(NullLogger<DatabaseStartup>.Instance);

        sut.Initialize(dataAccess);

        Assert.That(sut.Failure, Is.Null);
        dataAccess.Received(1).Initialize();
    }

    [Test]
    public void Initialize_StoreCannotBeOpened_KeepsAndLogsTheErrorInsteadOfThrowing()
    {
        InvalidOperationException exception = new("broken store");
        IDataAccess dataAccess = Substitute.For<IDataAccess>();
        dataAccess.Initialize().Returns(Task.FromException(exception));
        ILogger<DatabaseStartup> logger = Substitute.For<ILogger<DatabaseStartup>>();
        DatabaseStartup sut = new(logger);

        sut.Initialize(dataAccess);

        Assert.That(sut.Failure, Is.SameAs(exception));
        logger.Received(1).Log(LogLevel.Critical, Arg.Any<EventId>(), Arg.Any<object>(), exception, Arg.Any<Func<object, Exception?, string>>());
    }
}
