namespace OpenHabitTracker.EndToEndTests.Timer;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The wake lock functions of jsInterop.js, against a recording stand-in for navigator.wakeLock:
// a headless browser has no screen to keep awake, and a test cannot hide its own page.
[TestFixture]
public class WakeLockTests : BaseTest
{
    // Counts the locks requested, released and held, and hides or shows the page, which releases a held lock as a browser does.
    internal const string RecordingWakeLock = """
        (() => {
            const state = { requests: 0, releases: 0, held: 0, refuse: false, locks: [] };
            window.__wakeLock = state;

            let visibility = 'visible';
            Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => visibility });

            window.__setVisibility = value => {
                visibility = value;
                if (value === 'hidden')
                    state.locks.filter(lock => !lock.released).forEach(lock => lock.release());
                document.dispatchEvent(new Event('visibilitychange'));
            };

            Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: {
                request: async type => {
                    state.requests++;
                    if (state.refuse)
                        throw new DOMException('refused', 'NotAllowedError');
                    const lock = new EventTarget();
                    lock.type = type;
                    lock.released = false;
                    lock.release = async () => {
                        if (lock.released)
                            return;
                        lock.released = true;
                        state.releases++;
                        state.held--;
                        lock.dispatchEvent(new Event('release'));
                    };
                    state.held++;
                    state.locks.push(lock);
                    return lock;
                }
            } });
        })();
        """;

    private const string Module = "await import('/_content/OpenHabitTracker.Blazor/jsInterop.js')";

    private sealed record WakeLockState(int Requests, int Releases, int Held);

    private async Task<WakeLockState> Run(string body)
    {
        int[] counts = await Page.EvaluateAsync<int[]>($$"""
            async () => {
                const module = {{Module}};
                {{body}}
                await new Promise(resolve => setTimeout(resolve, 0));
                const state = window.__wakeLock;
                return [state.requests, state.releases, state.held];
            }
            """);

        return new WakeLockState(counts[0], counts[1], counts[2]);
    }

    private async Task StartWith(string initScript)
    {
        await Page.AddInitScriptAsync(initScript);
        await GotoAsync();
    }

    [Test]
    public async Task SetWakeLock_On_HoldsOneLockHoweverOftenItIsAsked()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("await Promise.all([module.setWakeLock(true), module.setWakeLock(true)]); await module.setWakeLock(true);");

        Assert.That(state, Is.EqualTo(new WakeLockState(1, 0, 1)));
    }

    [Test]
    public async Task SetWakeLock_Off_ReleasesTheLock()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("await module.setWakeLock(true); await module.setWakeLock(false); await module.setWakeLock(false);");

        Assert.That(state, Is.EqualTo(new WakeLockState(1, 1, 0)));
    }

    [Test]
    public async Task PageShownAgain_WhileWanted_RequestsTheLockAgain()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("await module.setWakeLock(true); window.__setVisibility('hidden'); window.__setVisibility('visible');");

        Assert.That(state, Is.EqualTo(new WakeLockState(2, 1, 1)));
    }

    [Test]
    public async Task PageShownAgain_AfterTheLockWasLetGo_RequestsNothing()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("await module.setWakeLock(true); await module.setWakeLock(false); window.__setVisibility('hidden'); window.__setVisibility('visible');");

        Assert.That(state, Is.EqualTo(new WakeLockState(1, 1, 0)));
    }

    [Test]
    public async Task SetWakeLock_WhileThePageIsHidden_RequestsWhenItIsShown()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("window.__setVisibility('hidden'); await module.setWakeLock(true); window.__wakeLock.hiddenRequests = window.__wakeLock.requests; window.__setVisibility('visible');");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Page.EvaluateAsync<int>("() => window.__wakeLock.hiddenRequests"), Is.Zero);
            Assert.That(state, Is.EqualTo(new WakeLockState(1, 0, 1)));
        });
    }

    // The timer stopped while the request was on its way: the lock it gets is released at once.
    [Test]
    public async Task SetWakeLock_OffWhileTheRequestIsPending_HoldsNothing()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("const pending = module.setWakeLock(true); await module.setWakeLock(false); await pending;");

        Assert.That(state, Is.EqualTo(new WakeLockState(1, 1, 0)));
    }

    // A refusal, as in a battery saver mode, raises no error, and the next showing of the page asks again.
    [Test]
    public async Task SetWakeLock_Refused_RaisesNoErrorAndAsksAgainLater()
    {
        await StartWith(RecordingWakeLock);

        WakeLockState state = await Run("window.__wakeLock.refuse = true; await module.setWakeLock(true); window.__wakeLock.refuse = false; window.__setVisibility('hidden'); window.__setVisibility('visible');");

        Assert.That(state, Is.EqualTo(new WakeLockState(2, 0, 1)));
    }

    // A browser without the Screen Wake Lock API keeps the timer working, and the screen sleeps as usual.
    [Test]
    public async Task SetWakeLock_WithoutTheApi_RaisesNoError()
    {
        await StartWith("delete Navigator.prototype.wakeLock;");

        bool done = await Page.EvaluateAsync<bool>($$"""
            async () => {
                const module = {{Module}};
                await module.setWakeLock(true);
                await module.setWakeLock(false);
                return !('wakeLock' in navigator);
            }
            """);

        Assert.That(done, Is.True);
    }
}
