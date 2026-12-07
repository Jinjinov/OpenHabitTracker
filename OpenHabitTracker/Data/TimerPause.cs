namespace OpenHabitTracker.Data;

internal static class TimerPause
{
    // The start moves later by the length of the pause, so the elapsed time leaves the pause out.
    // A clock set back during the pause gives no negative pause, which would add time.
    internal static DateTime ResumedStart(DateTime startedAt, DateTime pausedAt, DateTime resumedAt)
    {
        TimeSpan pause = resumedAt - pausedAt;

        return pause > TimeSpan.Zero ? startedAt + pause : startedAt;
    }
}
