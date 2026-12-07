namespace OpenHabitTracker.Data.Models;

public class TimeModel
{
    internal long Id { get; set; }

    internal long HabitId { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? PausedAt { get; set; }

    public double Quantity { get; set; } = 1;
}
