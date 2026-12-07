using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Query;

namespace OpenHabitTracker.Services;

public class TaskService(ClientState clientState, ISearchFilterService searchFilterService, IAppReview appReview, INotificationScheduler notificationScheduler, TimeProvider timeProvider) : ITaskService
{
    private readonly ClientState _clientState = clientState;
    private readonly ISearchFilterService _searchFilterService = searchFilterService;
    private readonly IAppReview _appReview = appReview;
    private readonly INotificationScheduler _notificationScheduler = notificationScheduler;
    private readonly TimeProvider _timeProvider = timeProvider;

    public IReadOnlyCollection<TaskModel>? Tasks => _clientState.Tasks?.Values;

    public TaskModel? SelectedTask { get; set; }

    public TaskModel? NewTask { get; set; }

    public IEnumerable<TaskModel> GetTasks()
    {
        QueryParameters queryParameters = _searchFilterService.GetQueryParameters(_clientState.Settings);

        return Tasks!.FilterTasks(queryParameters, _clientState.Categories);
    }

    public async Task Initialize()
    {
        await _clientState.LoadCategories();

        await _clientState.LoadTasks();
    }

    public void SetSelectedTask(long? id)
    {
        if (_clientState.Tasks is null)
            return;

        SelectedTask = id.HasValue && _clientState.Tasks.TryGetValue(id.Value, out TaskModel? task) ? task : null;

        if (SelectedTask is not null)
            NewTask = null;
    }

    public async Task AddTask()
    {
        if (_clientState.Tasks is null || NewTask is null)
            return;

        DateTime now = _timeProvider.GetLocalNow().DateTime;

        NewTask.CreatedAt = now;
        NewTask.UpdatedAt = now;

        TaskEntity task = NewTask.ToEntity();

        await _clientState.DataAccess.AddTask(task);

        NewTask.Id = task.Id;

        _clientState.Tasks.Add(NewTask.Id, NewTask);

        if (NewTask.CategoryId != 0 && _clientState.Categories?.TryGetValue(NewTask.CategoryId, out CategoryModel? taskCategory) == true)
            taskCategory.Tasks.Add(NewTask);

        NewTask = null;

        await _appReview.RecordEngagement(EngagementKind.ContentCreated);

        _ = _notificationScheduler.Rebuild();
    }

    public async Task UpdateTask()
    {
        // Escape saves the focused field and closes the task without waiting, and the close clears SelectedTask.
        if (Tasks is null || SelectedTask is not TaskModel selectedTask)
            return;

        if (await _clientState.DataAccess.GetTask(selectedTask.Id) is TaskEntity task)
        {
            selectedTask.CopyToEntity(task);

            await _clientState.DataAccess.UpdateTask(task);
            selectedTask.UpdatedAt = task.UpdatedAt;
        }

        _ = _notificationScheduler.Rebuild();
    }

    public async Task Start(TaskModel task)
    {
        if (Tasks is null)
            return;

        DateTime now = _timeProvider.GetLocalNow().DateTime;

        bool wasCompleted = task.CompletedAt is not null;

        task.StartedAt = now;
        task.CompletedAt = null;
        task.PausedAt = null;

        if (await _clientState.DataAccess.GetTask(task.Id) is TaskEntity taskEntity)
        {
            taskEntity.StartedAt = now;
            taskEntity.CompletedAt = null;
            taskEntity.PausedAt = null;

            await _clientState.DataAccess.UpdateTask(taskEntity);
            task.UpdatedAt = taskEntity.UpdatedAt;
        }

        // the schedule reads only the completion, so only a completed task started again changes it
        if (wasCompleted)
            _ = _notificationScheduler.Rebuild();
    }

    public async Task SetStartTime(TaskModel task, DateTime startedAt)
    {
        if (Tasks is null)
            return;

        if (task.StartedAt == null || task.CompletedAt != null)
            return;

        task.StartedAt = startedAt;

        if (await _clientState.DataAccess.GetTask(task.Id) is TaskEntity taskEntity)
        {
            taskEntity.StartedAt = startedAt;
            await _clientState.DataAccess.UpdateTask(taskEntity);
            task.UpdatedAt = taskEntity.UpdatedAt;
        }
    }

    // A second pause keeps the first pause's moment.
    public async Task Pause(TaskModel task, DateTime pausedAt)
    {
        if (Tasks is null)
            return;

        if (task.StartedAt is null || task.CompletedAt is not null || task.PausedAt is not null)
            return;

        task.PausedAt = pausedAt;

        if (await _clientState.DataAccess.GetTask(task.Id) is TaskEntity taskEntity)
        {
            taskEntity.PausedAt = pausedAt;
            await _clientState.DataAccess.UpdateTask(taskEntity);
            task.UpdatedAt = taskEntity.UpdatedAt;
        }
    }

    public async Task Resume(TaskModel task, DateTime resumedAt)
    {
        if (Tasks is null)
            return;

        if (task.StartedAt is not DateTime startedAt || task.CompletedAt is not null || task.PausedAt is not DateTime pausedAt)
            return;

        task.StartedAt = TimerPause.ResumedStart(startedAt, pausedAt, resumedAt);
        task.PausedAt = null;

        if (await _clientState.DataAccess.GetTask(task.Id) is TaskEntity taskEntity)
        {
            taskEntity.StartedAt = task.StartedAt;
            taskEntity.PausedAt = null;
            await _clientState.DataAccess.UpdateTask(taskEntity);
            task.UpdatedAt = taskEntity.UpdatedAt;
        }
    }

    public async Task MarkAsDone(TaskModel task)
    {
        if (Tasks is null)
            return;

        bool isCompleted = task.CompletedAt != null;

        DateTime now = _timeProvider.GetLocalNow().DateTime;
        DateTime? dateTime = isCompleted ? null : now;

        if (isCompleted)
        {
            task.StartedAt = null;
        }
        else if (task.StartedAt is not DateTime startedAt)
        {
            DateTime start = task.Duration is TimeOnly duration ? now - duration.ToTimeSpan() : now;
            task.StartedAt = start < now.Date ? now.Date : start;
        }
        // Completing a paused timer resumes it first, so the time spent ends where the pause began.
        else if (task.PausedAt is DateTime pausedAt)
        {
            task.StartedAt = TimerPause.ResumedStart(startedAt, pausedAt, now);
        }

        task.PausedAt = null;
        task.CompletedAt = dateTime;

        if (await _clientState.DataAccess.GetTask(task.Id) is TaskEntity taskEntity)
        {
            taskEntity.StartedAt = task.StartedAt;
            taskEntity.PausedAt = null;
            taskEntity.CompletedAt = task.CompletedAt;

            await _clientState.DataAccess.UpdateTask(taskEntity);
            task.UpdatedAt = taskEntity.UpdatedAt;
        }

        // MarkAsDone toggles - only the transition to done is an engagement event
        if (!isCompleted)
            await _appReview.RecordEngagement(EngagementKind.Completed);

        _ = _notificationScheduler.Rebuild();

        // Un-completing leaves the items as they are, because some were ticked by hand before the task was done.
        if (task.Items is null || isCompleted)
            return;

        foreach (ItemModel item in task.Items)
        {
            item.DoneAt = dateTime;

            if (await _clientState.DataAccess.GetItem(item.Id) is ItemEntity itemEntity)
            {
                itemEntity.DoneAt = dateTime;

                await _clientState.DataAccess.UpdateItem(itemEntity);
            }
        }
    }

    public async Task DeleteTask(TaskModel task)
    {
        if (_clientState.Tasks is null)
            return;

        task.IsDeleted = true;

        // add to TrashedTasks if it is not null (if TrashedTasks is null, it will add this on Initialize)
        _clientState.TrashedTasks?.Add(task);

        if (await _clientState.DataAccess.GetTask(task.Id) is TaskEntity taskEntity)
        {
            taskEntity.IsDeleted = true;
            await _clientState.DataAccess.UpdateTask(taskEntity);
            task.UpdatedAt = taskEntity.UpdatedAt;
        }

        _ = _notificationScheduler.Rebuild();
    }
}
