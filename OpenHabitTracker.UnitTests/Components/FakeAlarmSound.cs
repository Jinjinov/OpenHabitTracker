using OpenHabitTracker.Services;

namespace OpenHabitTracker.UnitTests.Components;

// Holds whether the app asked for the sound, so a test asserts what would be heard, not the calls that led there.
internal sealed class FakeAlarmSound : IAlarmSound
{
    public bool IsRinging { get; private set; }

    public Task SetRinging(bool ringing)
    {
        IsRinging = ringing;

        return Task.CompletedTask;
    }
}
