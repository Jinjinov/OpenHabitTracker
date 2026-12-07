using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Query;

namespace OpenHabitTracker.Services;

public class HabitService(ClientState clientState, ISearchFilterService searchFilterService, IAppReview appReview, INotificationScheduler notificationScheduler, TimeProvider timeProvider) : IHabitService
{
    private readonly ClientState _clientState = clientState;
    private readonly ISearchFilterService _searchFilterService = searchFilterService;
    private readonly IAppReview _appReview = appReview;
    private readonly INotificationScheduler _notificationScheduler = notificationScheduler;
    private readonly TimeProvider _timeProvider = timeProvider;

    public IReadOnlyCollection<HabitModel>? Habits => _clientState.Habits?.Values;

    public HabitModel? SelectedHabit { get; set; }

    public HabitModel? NewHabit { get; set; }

    public IEnumerable<HabitModel> GetHabits()
    {
        QueryParameters queryParameters = _searchFilterService.GetQueryParameters(_clientState.Settings);

        return Habits!.FilterHabits(queryParameters, _clientState.Categories);
    }

    public async Task Initialize()
    {
        await _clientState.LoadCategories();

        await _clientState.LoadHabits();
    }

    public async Task SetSelectedHabit(long? id)
    {
        if (_clientState.Habits is null)
            return;

        SelectedHabit = id.HasValue && _clientState.Habits.TryGetValue(id.Value, out HabitModel? habit) ? habit : null;

        if (SelectedHabit is not null)
            NewHabit = null;

        await LoadTimesDone(SelectedHabit);
    }

    public async Task LoadTimesDone(HabitModel? habit)
    {
        if (habit is not null && (habit.TimesDone is null || habit.TimesDoneByDay is null))
        {
            IReadOnlyList<TimeEntity> timesDone = await _clientState.DataAccess.GetTimes(habit.Id);
            habit.TimesDone = timesDone.Select(t => t.ToModel()).ToList();

            habit.RefreshTimesDoneByDay();

            _clientState.Times ??= new();
            foreach (TimeModel time in habit.TimesDone)
                _clientState.Times[time.Id] = time;
        }
    }

    public async Task LoadAllTimesDone()
    {
        if (_clientState.Habits is null)
            return;

        IReadOnlyList<TimeEntity> allTimes = await _clientState.DataAccess.GetTimes();

        Dictionary<long, List<TimeModel>> timesByHabitId = new();

        foreach (TimeEntity time in allTimes)
        {
            if (!timesByHabitId.TryGetValue(time.HabitId, out List<TimeModel>? timeList))
            {
                timeList = new();
                timesByHabitId[time.HabitId] = timeList;
            }

            timeList.Add(time.ToModel());
        }

        _clientState.Times ??= new();

        foreach (HabitModel habit in _clientState.Habits.Values)
        {
            if (habit.TimesDone is null)
            {
                habit.TimesDone = timesByHabitId.TryGetValue(habit.Id, out List<TimeModel>? times) ? times : [];
                habit.RefreshTimesDoneByDay();

                foreach (TimeModel time in habit.TimesDone)
                    _clientState.Times[time.Id] = time;
            }
        }
    }

    public async Task AddHabit()
    {
        if (_clientState.Habits is null || NewHabit is null)
            return;

        DateTime now = _timeProvider.GetLocalNow().DateTime;

        NewHabit.CreatedAt = now;
        NewHabit.UpdatedAt = now;

        // The new habit form binds its repeat inputs straight to NewHabit, and a repeat below 1 makes the ratio infinite or negative.
        NewHabit.RepeatCount = Math.Max(1, NewHabit.RepeatCount);
        NewHabit.RepeatInterval = Math.Max(1, NewHabit.RepeatInterval);
        NewHabit.KeepRepeatCountInStep(hadSchedule: false);

        HabitEntity habit = NewHabit.ToEntity();

        await _clientState.DataAccess.AddHabit(habit);

        NewHabit.Id = habit.Id;

        _clientState.Habits.Add(NewHabit.Id, NewHabit);

        if (NewHabit.CategoryId != 0 && _clientState.Categories?.TryGetValue(NewHabit.CategoryId, out CategoryModel? habitCategory) == true)
            habitCategory.Habits.Add(NewHabit);

        NewHabit = null;

        await _appReview.RecordEngagement(EngagementKind.ContentCreated);

        _ = _notificationScheduler.Rebuild();
    }

    public async Task UpdateHabit()
    {
        // Escape saves the focused field and closes the habit without waiting, and the close clears SelectedHabit.
        if (Habits is null || SelectedHabit is not HabitModel selectedHabit)
            return;

        if (await _clientState.DataAccess.GetHabit(selectedHabit.Id) is HabitEntity habit)
        {
            selectedHabit.CopyToEntity(habit);

            await _clientState.DataAccess.UpdateHabit(habit);
            selectedHabit.UpdatedAt = habit.UpdatedAt;
        }

        _ = _notificationScheduler.Rebuild();
    }

    public async Task Start(HabitModel habit)
    {
        if (Habits is null)
            return;

        DateTime now = _timeProvider.GetLocalNow().DateTime;

        habit.TimesDone ??= [];

        if (habit.TimesDone.Any(x => x.CompletedAt is null))
            return;

        TimeModel timeModel = new()
        {
            HabitId = habit.Id,
            StartedAt = now
        };

        habit.TimesDone.Add(timeModel);

        habit.AddTimesDoneByDay(timeModel);

        TimeEntity timeEntity = timeModel.ToEntity();

        await _clientState.DataAccess.AddTime(timeEntity);

        timeModel.Id = timeEntity.Id;

        _clientState.Times ??= new();
        _clientState.Times[timeModel.Id] = timeModel;
    }

    public async Task SetStartTime(HabitModel habit, DateTime startedAt)
    {
        if (Habits is null)
            return;

        if (habit.TimesDone is null)
            return;

        if (habit.TimesDone.LastOrDefault(x => x.CompletedAt is null) is not TimeModel time)
            return;

        time.StartedAt = startedAt;

        // a start moved across midnight belongs to another day
        habit.RefreshTimesDoneByDay();

        if (await _clientState.DataAccess.GetTime(time.Id) is TimeEntity timeEntity)
        {
            timeEntity.StartedAt = startedAt;
            await _clientState.DataAccess.UpdateTime(timeEntity);
        }
    }

    // A second pause keeps the first pause's moment.
    public async Task Pause(HabitModel habit, DateTime pausedAt)
    {
        if (Habits is null)
            return;

        if (habit.TimesDone?.LastOrDefault(x => x.CompletedAt is null) is not TimeModel time || time.PausedAt is not null)
            return;

        time.PausedAt = pausedAt;

        if (await _clientState.DataAccess.GetTime(time.Id) is TimeEntity timeEntity)
        {
            timeEntity.PausedAt = pausedAt;
            await _clientState.DataAccess.UpdateTime(timeEntity);
        }
    }

    public async Task Resume(HabitModel habit, DateTime resumedAt)
    {
        if (Habits is null)
            return;

        if (habit.TimesDone?.LastOrDefault(x => x.CompletedAt is null) is not TimeModel time || time.PausedAt is not DateTime pausedAt)
            return;

        time.StartedAt = TimerPause.ResumedStart(time.StartedAt, pausedAt, resumedAt);
        time.PausedAt = null;

        // a start moved across midnight belongs to another day
        habit.RefreshTimesDoneByDay();

        if (await _clientState.DataAccess.GetTime(time.Id) is TimeEntity timeEntity)
        {
            timeEntity.StartedAt = time.StartedAt;
            timeEntity.PausedAt = null;
            await _clientState.DataAccess.UpdateTime(timeEntity);
        }
    }

    public async Task MarkAsDone(HabitModel habit, double? quantity = null)
    {
        if (Habits is null)
            return;

        DateTime now = _timeProvider.GetLocalNow().DateTime;

        habit.TimesDone ??= [];

        if (habit.TimesDone.LastOrDefault(x => x.CompletedAt is null) is TimeModel time)
        {
            // Completing a paused timer resumes it first, so the time spent ends where the pause began.
            if (time.PausedAt is DateTime pausedAt)
            {
                time.StartedAt = TimerPause.ResumedStart(time.StartedAt, pausedAt, now);
                time.PausedAt = null;
            }

            time.CompletedAt = now;
            time.Quantity = quantity ?? habit.TargetQuantity;

            // the completed entry now counts in the time spent
            habit.RefreshTimesDoneByDay();

            if (await _clientState.DataAccess.GetTime(time.Id) is TimeEntity timeEntity)
            {
                timeEntity.StartedAt = time.StartedAt;
                timeEntity.PausedAt = null;
                timeEntity.CompletedAt = now;
                timeEntity.Quantity = time.Quantity;
                await _clientState.DataAccess.UpdateTime(timeEntity);
            }

            if (habit.LastTimeDoneAt is null || habit.LastTimeDoneAt < now)
                await SetLastTimeDone(habit, now);

            await _appReview.RecordEngagement(EngagementKind.Completed);

            _ = _notificationScheduler.Rebuild();

            if (_clientState.Settings.UncheckAllItemsOnHabitDone)
            {
                await UncheckAllItems(habit);
            }
        }
        else
        {
            await AddTimeDone(habit, now, quantity); // records the engagement and unchecks the items itself
        }
    }

    private async Task UncheckAllItems(HabitModel habit)
    {
        if (habit.Items is null)
            return;

        foreach (ItemModel item in habit.Items)
        {
            item.DoneAt = null;

            if (await _clientState.DataAccess.GetItem(item.Id) is ItemEntity itemEntity)
            {
                itemEntity.DoneAt = null;

                await _clientState.DataAccess.UpdateItem(itemEntity);
            }
        }
    }

    private async Task SetLastTimeDone(HabitModel habit, DateTime? dateTime)
    {
        //if (habit.LastTimeDoneAt > dateTime)
        //    return;

        habit.LastTimeDoneAt = dateTime;

        if (await _clientState.DataAccess.GetHabit(habit.Id) is HabitEntity habitEntity)
        {
            habitEntity.LastTimeDoneAt = dateTime;
            await _clientState.DataAccess.UpdateHabit(habitEntity);
            habit.UpdatedAt = habitEntity.UpdatedAt;
        }
    }

    public async Task AddTimeDone(HabitModel habit, DateTime dateTime, double? quantity = null)
    {
        habit.TimesDone ??= [];

        DateTime startedAt = habit.Duration is TimeOnly duration ? dateTime - duration.ToTimeSpan() : dateTime;

        if (startedAt < dateTime.Date)
            startedAt = dateTime.Date;

        TimeModel timeModel = new()
        {
            HabitId = habit.Id,
            StartedAt = startedAt,
            CompletedAt = dateTime,
            Quantity = quantity ?? habit.TargetQuantity
        };

        habit.TimesDone.Add(timeModel);

        habit.AddTimesDoneByDay(timeModel);

        TimeEntity timeEntity = timeModel.ToEntity();

        await _clientState.DataAccess.AddTime(timeEntity);

        timeModel.Id = timeEntity.Id;

        _clientState.Times ??= new();
        _clientState.Times[timeModel.Id] = timeModel;

        if (habit.LastTimeDoneAt is null || habit.LastTimeDoneAt < dateTime)
            await SetLastTimeDone(habit, dateTime);

        if (_clientState.Settings.UncheckAllItemsOnHabitDone)
        {
            await UncheckAllItems(habit);
        }

        await _appReview.RecordEngagement(EngagementKind.Completed);

        _ = _notificationScheduler.Rebuild();
    }

    public async Task RemoveTimeDone(HabitModel habit, TimeModel timeModel)
    {
        if (habit.TimesDone is null || habit.TimesDoneByDay is null)
            return;

        habit.TimesDone.Remove(timeModel);

        habit.RemoveTimesDoneByDay(timeModel);

        await _clientState.DataAccess.RemoveTime(timeModel.Id);

        _clientState.Times?.Remove(timeModel.Id);

        TimeModel? last = habit.TimesDone.OrderBy(x => x.StartedAt).LastOrDefault(x => x.CompletedAt != null);

        await SetLastTimeDone(habit, last?.CompletedAt);

        _ = _notificationScheduler.Rebuild();
    }

    public async Task UpdateTimeDone(HabitModel habit, TimeModel time)
    {
        if (habit.TimesDone is null || habit.TimesDoneByDay is null)
            return;

        habit.RefreshTimesDoneByDay();

        if (await _clientState.DataAccess.GetTime(time.Id) is TimeEntity timeEntity)
        {
            timeEntity.StartedAt = time.StartedAt;
            timeEntity.CompletedAt = time.CompletedAt;
            await _clientState.DataAccess.UpdateTime(timeEntity);
        }

        TimeModel? last = habit.TimesDone.OrderBy(x => x.StartedAt).LastOrDefault(x => x.CompletedAt != null);

        await SetLastTimeDone(habit, last?.CompletedAt);

        _ = _notificationScheduler.Rebuild();
    }

    public async Task UpdateQuantity(HabitModel habit, TimeModel time)
    {
        if (habit.TimesDone is null)
            return;

        if (await _clientState.DataAccess.GetTime(time.Id) is TimeEntity timeEntity)
        {
            timeEntity.Quantity = time.Quantity;
            await _clientState.DataAccess.UpdateTime(timeEntity);

            // A quantity can make a habit done for its day, which takes the day's reminder away, or no longer done.
            _ = _notificationScheduler.Rebuild();
        }
    }

    public async Task DeleteHabit(HabitModel habit)
    {
        if (_clientState.Habits is null)
            return;

        habit.IsDeleted = true;

        // add to TrashedHabits if it is not null (if TrashedHabits is null, it will add this on Initialize)
        _clientState.TrashedHabits?.Add(habit);

        if (await _clientState.DataAccess.GetHabit(habit.Id) is HabitEntity habitEntity)
        {
            habitEntity.IsDeleted = true;
            await _clientState.DataAccess.UpdateHabit(habitEntity);
            habit.UpdatedAt = habitEntity.UpdatedAt;
        }

        _ = _notificationScheduler.Rebuild();
    }
}
