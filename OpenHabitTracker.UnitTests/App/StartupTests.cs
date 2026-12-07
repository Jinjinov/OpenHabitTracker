using Microsoft.Extensions.DependencyInjection;

namespace OpenHabitTracker.UnitTests.App;

[TestFixture]
public class StartupTests
{
    // Every host calls AddServices, and the timers read the time through this clock.
    [Test]
    public void AddServices_RegistersTheSystemClockOnceForEveryScope()
    {
        ServiceCollection services = new();
        services.AddServices();

        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();

        Assert.Multiple(() =>
        {
            Assert.That(first.ServiceProvider.GetRequiredService<TimeProvider>(), Is.SameAs(TimeProvider.System));
            Assert.That(second.ServiceProvider.GetRequiredService<TimeProvider>(), Is.SameAs(TimeProvider.System));
        });
    }
}
