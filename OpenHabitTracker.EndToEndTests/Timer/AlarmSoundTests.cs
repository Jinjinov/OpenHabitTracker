namespace OpenHabitTracker.EndToEndTests.Timer;

// Prerequisite: start OpenHabitTracker.Blazor.Web at http://localhost before running tests.
// See: OpenHabitTracker.EndToEndTests/TODO.md for Playwright quirks and locator guidelines.

// The alarm sound functions of jsInterop.js and the sound file they play.
[TestFixture]
public class AlarmSoundTests : BaseTest
{
    private const string SoundUrl = "/_content/OpenHabitTracker.Blazor/alarm.wav";

    // Keeps the element the module plays and records every play and pause with its muted state.
    internal const string RecordingMedia = """
        (() => {
            window.__media = [];
            const play = HTMLMediaElement.prototype.play;
            const pause = HTMLMediaElement.prototype.pause;
            HTMLMediaElement.prototype.play = function () {
                window.__alarmElement = this;
                window.__media.push(this.muted ? 'play muted' : 'play');
                return play.call(this);
            };
            HTMLMediaElement.prototype.pause = function () {
                window.__media.push('pause');
                return pause.call(this);
            };
        })();
        """;

    private const string Module = "await import('/_content/OpenHabitTracker.Blazor/jsInterop.js')";

    private sealed record ElementState(bool Paused, bool Muted, bool Loop, string Source, double Time);

    private async Task<ElementState> Element()
    {
        string json = await Page.EvaluateAsync<string>("() => { const a = window.__alarmElement; return JSON.stringify({ paused: a.paused, muted: a.muted, loop: a.loop, source: a.currentSrc, time: a.currentTime }); }");

        return System.Text.Json.JsonSerializer.Deserialize<ElementState>(json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    private async Task<string[]> Recorded() => await Page.EvaluateAsync<string[]>("() => window.__media");

    private async Task SetAlarm(bool ringing) => await Page.EvaluateAsync($"async () => {{ const module = {Module}; module.setAlarm({(ringing ? "true" : "false")}); }}");

    // The page's first tap, which unlocks the sound.
    private async Task FirstClick()
    {
        await Page.Mouse.ClickAsync(1910, 1070);
        await Page.WaitForFunctionAsync("() => window.__media.includes('pause')");
    }

    private readonly List<string> _soundRequests = [];

    [SetUp]
    public async Task SetUp()
    {
        _soundRequests.Clear();
        Page.Request += (_, request) =>
        {
            if (request.Url.EndsWith(SoundUrl))
                _soundRequests.Add(request.Method);
        };

        await Page.AddInitScriptAsync(RecordingMedia);
        await GotoAsync();
        await Page.EvaluateAsync($"async () => {Module}");
    }

    // The sound loads at the first tap or key, so a page that is only looked at requests nothing that a reload could cancel.
    [Test]
    public void PageLoad_RequestsNoSound()
    {
        Assert.That(_soundRequests, Is.Empty);
    }

    // The element plays the file from memory, so the page asks for it once, whole, and BaseTest fails a cancelled request.
    [Test]
    public async Task SoundFile_IsRequestedOnceAndPlayedFromMemory()
    {
        await FirstClick();

        int bytes = await Page.EvaluateAsync<int>("async () => (await (await fetch(window.__alarmElement.currentSrc)).blob()).size");

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_soundRequests, Is.EqualTo(new[] { "GET" }));
            Assert.That((await Element()).Source, Does.StartWith("blob:"));
            Assert.That(bytes, Is.EqualTo(60044));
        });
    }

    [Test]
    public async Task SoundFile_IsTheOneAndAQuarterSecondMonoLoop()
    {
        double[] sound = await Page.EvaluateAsync<double[]>($$"""
            async () => {
                const response = await fetch('{{SoundUrl}}');
                const buffer = await new AudioContext().decodeAudioData(await response.arrayBuffer());
                return [response.status, buffer.duration, buffer.numberOfChannels];
            }
            """);

        Assert.That(sound, Is.EqualTo(new[] { 200, 1.25, 1 }));
    }

    [Test]
    public async Task FirstClick_PlaysTheElementMutedOnceAndStopsIt()
    {
        await FirstClick();

        ElementState element = await Element();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Recorded(), Is.EqualTo(new[] { "play muted", "pause" }));
            Assert.That((element.Paused, element.Loop, element.Time), Is.EqualTo((true, true, 0.0)));
        });
    }

    // A pause stops the element producing sound, but what it already handed to the audio output still plays,
    // and the mute applies when that is played, not when it was produced: unmuted after the pause, the unlock can sound the start of the first beep.
    [Test]
    public async Task FirstClick_LeavesTheElementMutedUntilTheAlarmRings()
    {
        await FirstClick();

        Assert.That((await Element()).Muted, Is.True);
    }

    [Test]
    public async Task FurtherClicks_AfterTheUnlock_PlayNothing()
    {
        await FirstClick();
        await Page.Mouse.ClickAsync(1910, 1070);
        await Page.Keyboard.PressAsync("a");

        Assert.That(await Recorded(), Is.EqualTo(new[] { "play muted", "pause" }));
    }

    [Test]
    public async Task SetAlarm_On_PlaysTheLoopAudibly()
    {
        await FirstClick();

        await SetAlarm(true);
        await Page.WaitForFunctionAsync("() => !window.__alarmElement.paused");

        ElementState element = await Element();

        Assert.That((element.Paused, element.Muted, element.Loop), Is.EqualTo((false, false, true)));
    }

    [Test]
    public async Task SetAlarm_Off_StopsAndRewindsTheLoop()
    {
        await FirstClick();

        await SetAlarm(true);
        await Page.WaitForFunctionAsync("() => window.__alarmElement.currentTime > 0");
        await SetAlarm(false);

        ElementState element = await Element();

        Assert.That((element.Paused, element.Time), Is.EqualTo((true, 0.0)));
    }

    // The installed PWA rings offline too.
    [Test]
    public async Task ServiceWorker_CachesTheSound()
    {
        // An async predicate returns a promise, which WaitForFunctionAsync takes as true at once, so this polls EvaluateAsync.
        string cached = $$"""
            async () => {
                await navigator.serviceWorker.ready;
                for (const key of await caches.keys())
                    if (await (await caches.open(key)).match('{{SoundUrl}}'))
                        return true;
                return false;
            }
            """;

        System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();

        while (!await Page.EvaluateAsync<bool>(cached))
        {
            if (waited.Elapsed > TimeSpan.FromSeconds(30))
                Assert.Fail($"{SoundUrl} was not in the service worker's cache within 30 s");

            await Task.Delay(200);
        }
    }
}
