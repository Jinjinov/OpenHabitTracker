using OpenHabitTracker.Data.Models;

namespace OpenHabitTracker.Services;

public interface IHabitService
{
    IReadOnlyCollection<HabitModel>? Habits { get; }
    HabitModel? SelectedHabit { get; set; }
    HabitModel? NewHabit { get; set; }
    IEnumerable<HabitModel> GetHabits();
    Task Initialize();
    Task SetSelectedHabit(long? id);
    Task LoadTimesDone(HabitModel? habit);
    Task LoadAllTimesDone();
    Task AddHabit();
    Task UpdateHabit();
    Task Start(HabitModel habit);
    Task SetStartTime(HabitModel habit, DateTime startedAt);
    Task Pause(HabitModel habit, DateTime pausedAt);
    Task Resume(HabitModel habit, DateTime resumedAt);
    Task MarkAsDone(HabitModel habit, double? quantity = null);
    Task AddTimeDone(HabitModel habit, DateTime dateTime, double? quantity = null);
    Task RemoveTimeDone(HabitModel habit, TimeModel timeModel);
    Task UpdateTimeDone(HabitModel habit, TimeModel time);
    Task UpdateQuantity(HabitModel habit, TimeModel time);
    Task DeleteHabit(HabitModel habit);
}
