using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// Holds the state the app asked the host for, so a test asserts what the screen would do, not the calls that led there.
internal sealed class FakeScreen : IScreen
{
    public bool IsAwake { get; private set; }

    public bool IsDimmed { get; private set; }

    public Task KeepAwake(bool keepAwake)
    {
        IsAwake = keepAwake;

        return Task.CompletedTask;
    }

    public Task SetDimmed(bool dimmed)
    {
        IsDimmed = dimmed;

        return Task.CompletedTask;
    }
}
