using OpenHabitTracker.Data;

namespace OpenHabitTracker.UnitTests.Components;

// A theme store that counts its loads, and whose loads can be held open until a test releases them.
internal sealed class FakeThemeStore(DataLocation dataLocation, string? css) : ICustomThemeStore
{
    private TaskCompletionSource? _held;

    public string? Css { get; private set; } = css;

    public int Loads { get; private set; }

    public DataLocation DataLocation => dataLocation;

    // Every load from now on waits until Release.
    public void Hold()
    {
        _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Release()
    {
        _held?.SetResult();
    }

    public async Task<string?> Load()
    {
        Loads++;

        if (_held is not null)
            await _held.Task;

        return Css;
    }

    public Task Save(string css)
    {
        Css = css;
        return Task.CompletedTask;
    }

    public Task Delete()
    {
        Css = null;
        return Task.CompletedTask;
    }
}
