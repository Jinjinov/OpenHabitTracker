using OpenHabitTracker.App;
using OpenHabitTracker.Data;
using OpenHabitTracker.Data.Entities;
using OpenHabitTracker.Data.Models;
using OpenHabitTracker.Services;
using OpenHabitTracker.UnitTests.Components;

namespace OpenHabitTracker.UnitTests.Services;

// Pause, Resume and the completion of a paused timer, for habits and tasks, over a real store.
[TestFixture]
public class TimerPauseTests
{
    private AppTestContext _app = null!;

    // The store writes of the action under test, counted after the setup.
    private readonly List<string> _updates = [];

    private bool _counting;

    private ClientState _clientState = null!;

    // Whole seconds and a few hours back, so a completion at the test clock's now, which starts at the real now, comes after every moment.
    private static readonly DateTime _startedAt = DateTime.Today.AddHours(DateTime.Now.Hour).AddHours(-3);

    private static readonly DateTime _pausedAt = _startedAt.AddMinutes(25);

    [SetUp]
    public async Task SetUp()
    {
        _app = new AppTestContext();

        _app.InterceptStore((method, _, _) =>
        {
            if (_counting && method.Name is nameof(IDataAccess.UpdateTime) or nameof(IDataAccess.UpdateTask))
                _updates.Add(method.Name);

            return null;
        });

        _clientState = await _app.Start();
    }

    [TearDown]
    public void TearDown()
    {
        _app.Dispose();
        _updates.Clear();
        _counting = false;
    }

    private DateTime Now => _app.Clock.GetLocalNow().DateTime;

    private IHabitService HabitService => _app.Get<IHabitService>();

    private ITaskService TaskService => _app.Get<ITaskService>();

    private async Task<HabitModel> HabitWith(params TimeEntity[] times)
    {
        HabitEntity habit = new() { UserId = _clientState.User.Id, Title = "Run", RepeatCount = 1, RepeatInterval = 1, CreatedAt = _startedAt, UpdatedAt = _startedAt };
        await _app.Store.AddHabit(habit);

        foreach (TimeEntity time in times)
        {
            time.UserId = _clientState.User.Id;
            time.HabitId = habit.Id;
            await _app.Store.AddTime(time);
        }

        await HabitService.Initialize();

        _counting = true;

        return _clientState.Habits![habit.Id];
    }

    private async Task<TaskModel> TaskWith(DateTime? startedAt, DateTime? pausedAt, DateTime? completedAt = null)
    {
        TaskEntity task = new() { UserId = _clientState.User.Id, Title = "Pack", StartedAt = startedAt, PausedAt = pausedAt, CompletedAt = completedAt, CreatedAt = _startedAt, UpdatedAt = _startedAt };
        await _app.Store.AddTask(task);

        await TaskService.Initialize();

        _counting = true;

        return _clientState.Tasks![task.Id];
    }

    private async Task<TimeEntity> StoredTime() => (await _app.Store.GetTimes()).Single();

    private async Task<TaskEntity> StoredTask() => (await _app.Store.GetTasks()).Single();

    // --- habits ---

    [Test]
    public async Task HabitPause_RunningEntry_StoresThePauseInOneUpdate()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, Quantity = 1 });

        await HabitService.Pause(habit, _pausedAt);

        TimeEntity stored = await StoredTime();

        Assert.Multiple(() =>
        {
            Assert.That((stored.StartedAt, stored.PausedAt, stored.CompletedAt), Is.EqualTo((_startedAt, (DateTime?)_pausedAt, (DateTime?)null)));
            Assert.That(habit.TimesDone!.Single().PausedAt, Is.EqualTo(_pausedAt));
            Assert.That(_updates, Is.EqualTo(new[] { nameof(IDataAccess.UpdateTime) }));
        });
    }

    [Test]
    public async Task HabitPause_AlreadyPaused_KeepsTheFirstPause()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, PausedAt = _pausedAt, Quantity = 1 });

        await HabitService.Pause(habit, _pausedAt.AddMinutes(10));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await StoredTime()).PausedAt, Is.EqualTo(_pausedAt));
            Assert.That(habit.TimesDone!.Single().PausedAt, Is.EqualTo(_pausedAt));
            Assert.That(_updates, Is.Empty);
        });
    }

    [Test]
    public async Task HabitPause_NoRunningEntry_StoresNothing()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, CompletedAt = _startedAt.AddMinutes(40), Quantity = 1 });

        await HabitService.Pause(habit, _pausedAt);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await StoredTime()).PausedAt, Is.Null);
            Assert.That(habit.TimesDone!.Single().PausedAt, Is.Null);
            Assert.That(_updates, Is.Empty);
        });
    }

    [Test]
    public async Task HabitResume_PausedEntry_MovesTheStartByThePauseAndClearsItInOneUpdate()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, PausedAt = _pausedAt, Quantity = 1 });

        await HabitService.Resume(habit, _pausedAt.AddMinutes(7));

        TimeEntity stored = await StoredTime();
        TimeModel time = habit.TimesDone!.Single();

        Assert.Multiple(() =>
        {
            Assert.That((stored.StartedAt, stored.PausedAt, stored.CompletedAt), Is.EqualTo((_startedAt.AddMinutes(7), (DateTime?)null, (DateTime?)null)));
            Assert.That((time.StartedAt, time.PausedAt), Is.EqualTo((_startedAt.AddMinutes(7), (DateTime?)null)));
            Assert.That(_updates, Is.EqualTo(new[] { nameof(IDataAccess.UpdateTime) }));
        });
    }

    [Test]
    public async Task HabitResume_NotPaused_ChangesNothing()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, Quantity = 1 });

        await HabitService.Resume(habit, _pausedAt.AddMinutes(7));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(((await StoredTime()).StartedAt, habit.TimesDone!.Single().StartedAt), Is.EqualTo((_startedAt, _startedAt)));
            Assert.That(_updates, Is.Empty);
        });
    }

    [Test]
    public async Task HabitResume_ClockSetBackDuringThePause_KeepsTheStart()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, PausedAt = _pausedAt, Quantity = 1 });

        await HabitService.Resume(habit, _pausedAt.AddMinutes(-5));

        TimeEntity stored = await StoredTime();

        Assert.That((stored.StartedAt, stored.PausedAt), Is.EqualTo((_startedAt, (DateTime?)null)));
    }

    [Test]
    public async Task HabitMarkAsDone_PausedEntry_TimeSpentEndsWhereThePauseBegan()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, PausedAt = _pausedAt, Quantity = 1 });

        await HabitService.MarkAsDone(habit);

        TimeEntity stored = await StoredTime();

        Assert.Multiple(() =>
        {
            Assert.That(stored.CompletedAt - stored.StartedAt, Is.EqualTo(TimeSpan.FromMinutes(25)));
            Assert.That(stored.PausedAt, Is.Null);
            Assert.That(habit.TimesDone!.Single().CompletedAt - habit.TimesDone!.Single().StartedAt, Is.EqualTo(TimeSpan.FromMinutes(25)));
            Assert.That(habit.TotalTimeSpent, Is.EqualTo(TimeSpan.FromMinutes(25)));
            Assert.That(_updates, Is.EqualTo(new[] { nameof(IDataAccess.UpdateTime) }));
        });
    }

    [Test]
    public async Task HabitMarkAsDone_RunningEntryNotPaused_TimeSpentEndsNow()
    {
        HabitModel habit = await HabitWith(new TimeEntity { StartedAt = _startedAt, Quantity = 1 });

        await HabitService.MarkAsDone(habit);

        TimeEntity stored = await StoredTime();

        Assert.Multiple(() =>
        {
            Assert.That(stored.StartedAt, Is.EqualTo(_startedAt));
            Assert.That(stored.CompletedAt, Is.EqualTo(Now));
            Assert.That(stored.PausedAt, Is.Null);
        });
    }

    // --- tasks ---

    [Test]
    public async Task TaskPause_StartedTask_StoresThePauseInOneUpdate()
    {
        TaskModel task = await TaskWith(_startedAt, null);

        await TaskService.Pause(task, _pausedAt);

        TaskEntity stored = await StoredTask();

        Assert.Multiple(() =>
        {
            Assert.That((stored.StartedAt, stored.PausedAt, stored.CompletedAt), Is.EqualTo(((DateTime?)_startedAt, (DateTime?)_pausedAt, (DateTime?)null)));
            Assert.That(task.PausedAt, Is.EqualTo(_pausedAt));
            Assert.That(_updates, Is.EqualTo(new[] { nameof(IDataAccess.UpdateTask) }));
        });
    }

    [Test]
    public async Task TaskPause_AlreadyPaused_KeepsTheFirstPause()
    {
        TaskModel task = await TaskWith(_startedAt, _pausedAt);

        await TaskService.Pause(task, _pausedAt.AddMinutes(10));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(((await StoredTask()).PausedAt, task.PausedAt), Is.EqualTo(((DateTime?)_pausedAt, (DateTime?)_pausedAt)));
            Assert.That(_updates, Is.Empty);
        });
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    public async Task TaskPause_NotStartedOrCompleted_StoresNothing(bool started, bool completed)
    {
        TaskModel task = await TaskWith(started ? _startedAt : null, null, completed ? _startedAt.AddMinutes(40) : null);

        await TaskService.Pause(task, _pausedAt);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(((await StoredTask()).PausedAt, task.PausedAt), Is.EqualTo(((DateTime?)null, (DateTime?)null)));
            Assert.That(_updates, Is.Empty);
        });
    }

    [Test]
    public async Task TaskResume_PausedTask_MovesTheStartByThePauseAndClearsItInOneUpdate()
    {
        TaskModel task = await TaskWith(_startedAt, _pausedAt);

        await TaskService.Resume(task, _pausedAt.AddMinutes(7));

        TaskEntity stored = await StoredTask();

        Assert.Multiple(() =>
        {
            Assert.That((stored.StartedAt, stored.PausedAt, stored.CompletedAt), Is.EqualTo(((DateTime?)_startedAt.AddMinutes(7), (DateTime?)null, (DateTime?)null)));
            Assert.That((task.StartedAt, task.PausedAt), Is.EqualTo(((DateTime?)_startedAt.AddMinutes(7), (DateTime?)null)));
            Assert.That(_updates, Is.EqualTo(new[] { nameof(IDataAccess.UpdateTask) }));
        });
    }

    [Test]
    public async Task TaskResume_NotPaused_ChangesNothing()
    {
        TaskModel task = await TaskWith(_startedAt, null);

        await TaskService.Resume(task, _pausedAt.AddMinutes(7));

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(((await StoredTask()).StartedAt, task.StartedAt), Is.EqualTo(((DateTime?)_startedAt, (DateTime?)_startedAt)));
            Assert.That(_updates, Is.Empty);
        });
    }

    [Test]
    public async Task TaskResume_ClockSetBackDuringThePause_KeepsTheStart()
    {
        TaskModel task = await TaskWith(_startedAt, _pausedAt);

        await TaskService.Resume(task, _pausedAt.AddMinutes(-5));

        TaskEntity stored = await StoredTask();

        Assert.That((stored.StartedAt, stored.PausedAt), Is.EqualTo(((DateTime?)_startedAt, (DateTime?)null)));
    }

    [Test]
    public async Task TaskMarkAsDone_PausedTask_TimeSpentEndsWhereThePauseBegan()
    {
        TaskModel task = await TaskWith(_startedAt, _pausedAt);

        await TaskService.MarkAsDone(task);

        TaskEntity stored = await StoredTask();

        Assert.Multiple(() =>
        {
            Assert.That(stored.CompletedAt - stored.StartedAt, Is.EqualTo(TimeSpan.FromMinutes(25)));
            Assert.That(stored.PausedAt, Is.Null);
            Assert.That((task.TimeSpent, task.PausedAt), Is.EqualTo(((TimeSpan?)TimeSpan.FromMinutes(25), (DateTime?)null)));
            Assert.That(_updates, Is.EqualTo(new[] { nameof(IDataAccess.UpdateTask) }));
        });
    }

    [Test]
    public async Task TaskMarkAsDone_StartedTaskNotPaused_TimeSpentEndsNow()
    {
        TaskModel task = await TaskWith(_startedAt, null);

        await TaskService.MarkAsDone(task);

        TaskEntity stored = await StoredTask();

        Assert.Multiple(() =>
        {
            Assert.That(stored.StartedAt, Is.EqualTo(_startedAt));
            Assert.That(stored.CompletedAt, Is.EqualTo(Now));
            Assert.That(stored.PausedAt, Is.Null);
        });
    }

    // Marking a done task not done again clears the times, and nothing is left paused.
    [Test]
    public async Task TaskMarkAsDone_PausedThenDoneThenNotDone_LeavesNoPause()
    {
        TaskModel task = await TaskWith(_startedAt, _pausedAt);

        await TaskService.MarkAsDone(task);
        await TaskService.MarkAsDone(task);

        TaskEntity stored = await StoredTask();

        Assert.That((stored.StartedAt, stored.CompletedAt, stored.PausedAt), Is.EqualTo(((DateTime?)null, (DateTime?)null, (DateTime?)null)));
    }

    [Test]
    public async Task TaskStart_PausedTask_StartsAgainNotPaused()
    {
        TaskModel task = await TaskWith(_startedAt, _pausedAt);

        await TaskService.Start(task);

        TaskEntity stored = await StoredTask();

        Assert.Multiple(() =>
        {
            Assert.That(stored.StartedAt, Is.EqualTo(Now));
            Assert.That((stored.PausedAt, task.PausedAt), Is.EqualTo(((DateTime?)null, (DateTime?)null)));
        });
    }
}
