// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>What a launch gives the app besides its target: the target's launch arguments, whether the app is a macOS one (which gets the fresh-state arguments first), the environment it inherits, and whether it comes forward. Upstream's <c>LaunchSpec</c>.</summary>
internal sealed record LaunchSpec(
    IReadOnlyList<string> Arguments,
    bool Macos,
    IReadOnlyDictionary<string, string> Environment,
    bool Activate
);

/// <summary>What a target launches: a <c>.app</c> bundle on disk, or an installed app by bundle id or name.</summary>
internal sealed record LaunchTarget(string? Path, string? BundleId, string Label);

/// <summary>What the process needs of the surface that owns it. Upstream's <c>AppProcessHost</c>.</summary>
internal interface IAppProcessHost
{
    /// <summary>The loaded driver, or none once the engine was disposed.</summary>
    IDesktopDriver? Driver();

    /// <summary>The loaded driver; throws when there is none.</summary>
    IDesktopDriver RequireDriver();

    /// <summary>The process the surface read is gone, or another took its place: nothing it bound names a control that exists.</summary>
    void OnGone();
}

/// <summary>
/// <para>
/// The app process the desktop engine launched and alone may quit: its launch, the token that tells it from every other copy of the app, the
/// launch record a later run's sweep reads, and the quit that waits for it to exit. Launches and quits run one at a time
/// (<see cref="Serially{T}"/>). What the surface knows of the app's screen is not kept here: <see cref="IAppProcessHost.OnGone"/> tells it the
/// process it read is gone. Port of upstream's <c>AppProcess</c> in <c>app-process.ts</c>.
/// </para>
/// <para>
/// An <c>e2e mcp</c> session with <c>desktop({ attach: true })</c> may instead attach to a copy the user runs (<see cref="AttachAsync"/>). That
/// copy is never the engine's: no launch record names it, so no sweep kills it, and a quit only lets it go.
/// </para>
/// </summary>
internal sealed class AppProcess(IAppProcessHost host)
{
    /// <summary>How long a quit waits for a launch whose outcome was unknown to report the process it started.</summary>
    private const int PendingSettleMs = 3_000;

    /// <summary>How much of a quit's budget is kept for a killed process to exit.</summary>
    private const int ExitWaitMs = 500;

    /// <summary>How long a quit looks for an app a launch that answered without one may still have started.</summary>
    private const int LateAppMs = 2_000;

    /// <summary>How often it looks.</summary>
    private const int LateAppPollMs = 100;

    /// <summary>The cause of an input that was never sent, because the operation's budget ran out first.</summary>
    internal static readonly Exception NotSent = new InvalidOperationException(
        "the operation ran out of budget before anything was sent"
    );

    /// <summary>Launch arguments every launch gets first: no window or document the app saved at its last quit comes back.</summary>
    private static readonly string[] FreshStateArguments = ["-ApplePersistenceIgnoreState", "YES"];

    /// <summary>
    /// A launch whose outcome is unknown: its token, and the driver's answer, which may still name the process it started, or say it started none
    /// (<c>not_started</c>: refused before <c>open</c> ran).
    /// </summary>
    internal sealed record PendingLaunch(string Target, string Token, Task<LaunchOutcome> Settled);

    /// <summary>What a launch answered: the process, none started (<see cref="NotStarted"/>), or nothing known.</summary>
    internal sealed record LaunchOutcome(Launched? Launched, bool NotStarted);

    /// <summary>What a state directory's launch record keeps: the launch's token, and once the process is known, its id and when it started.</summary>
    internal sealed record LaunchRecord(string Token, int? Pid = null, long? Started = null);

    private readonly IAppProcessHost _host = host;

    /// <summary>When that process started, which a later process given the same id does not share.</summary>
    private long? _started;

    /// <summary>The token the launch put in that process's environment.</summary>
    private string? _token;

    /// <summary>
    /// A launch whose outcome is unknown (it timed out, or failed after it may have started the app), so the next quit can still find and end the
    /// process it started.
    /// </summary>
    private PendingLaunch? _pending;

    /// <summary>The launch or quit running now, which the next one waits for.</summary>
    private Task _lifecycle = Task.CompletedTask;

    private readonly object _lifecycleLock = new();

    /// <summary>The app's name, for messages and the observed location.</summary>
    public string? AppName { get; private set; }

    /// <summary>The process the engine launched, which it alone quits; another instance of the same app is never touched.</summary>
    public int? Pid { get; private set; }

    /// <summary>Whether <see cref="Pid"/> is a copy the user started, which the session attached to: the engine reads and drives it, and never quits it.</summary>
    public bool Attached { get; private set; }

    /// <summary>The worker's private state directory, which holds its owner file and launch record.</summary>
    public string? Home { get; private set; }

    /// <summary>
    /// Starts over for a new host: nothing of the last one's app carries over, so a dispose after a failed <c>init</c> quits nothing it did not
    /// launch. A launch the last host could not settle stays in its own launch record, which a sweep takes.
    /// </summary>
    public void ClearLaunch()
    {
        AppName = null;
        Pid = null;
        _started = null;
        _token = null;
        _pending = null;
        Attached = false;
    }

    /// <summary>Creates the state directory that holds the next launch's record, named for this worker so a later sweep can tell it was left behind. Upstream's <c>open</c>.</summary>
    public async Task OpenAsync(IDesktopDriver driver)
    {
        Home = Directory.CreateTempSubdirectory(LaunchOwnership.StatePrefix).FullName;
        var processId = Environment.ProcessId;
        var started = driver.ProcessStarted(processId);
        await File.WriteAllTextAsync(
                Path.Combine(Home, LaunchOwnership.OwnerFile),
                started is null
                    ? processId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : $"{processId}\n{started}"
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Removes the state directory, unless <c>quit</c> failed and the app or a launch whose process was never found may still run: then it stays
    /// named in the launch record, which the next run's sweep quits. Upstream's <c>close</c>.
    /// </summary>
    public async Task CloseAsync(bool quit)
    {
        var leftRunning = !quit && (Pid is not null || _token is not null || _pending is not null);
        if (Home is { } home)
        {
            try
            {
                if (leftRunning)
                {
                    await LaunchOwnership.AbandonAsync(home).ConfigureAwait(false);
                }
                else
                {
                    Directory.Delete(home, recursive: true);
                }
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // Best effort, as upstream: the sweep takes what is left.
            }
        }

        Home = null;
    }

    /// <summary>
    /// Launches <paramref name="target"/> fresh, once any copy the engine launched before is quit: the process it starts is the engine's from then
    /// on, found by the token in its environment. Callers run it through <see cref="Serially{T}"/>. Upstream's <c>launch</c>.
    /// </summary>
    public async Task<Launched> LaunchAsync(LaunchTarget target, LaunchSpec spec, DesktopOperation operation)
    {
        var driver = _host.RequireDriver();
        // A failed launch that left no process is nothing to clean up before a new one.
        await QuitNowAsync(
                operation.Signal,
                operation.TimeoutMs,
                reportMissing: false,
                timeoutSignal: operation.TimeoutSignal
            )
            .ConfigureAwait(false);
        if (operation.TimeoutMs <= 0)
        {
            throw new EngineException(
                "OPERATION_TIMEOUT",
                $"launch {target.Label}: the operation's budget ran out before it was sent",
                retryable: false,
                NotSent
            );
        }

        // Marks the process this launch starts, so it is told apart from every other copy by evidence, never by timing.
        var token = Guid.NewGuid().ToString();
        // Written before anything is sent, so the app stays findable by its token if this worker is killed mid-launch.
        await WriteRecordAsync(new LaunchRecord(token)).ConfigureAwait(false);
        // The write takes time too: a launch sent with no budget left would start the app after the open gave up.
        if (operation.TimeoutMs <= 0)
        {
            throw new EngineException(
                "OPERATION_TIMEOUT",
                $"launch {target.Label}: the operation's budget ran out before it was sent",
                retryable: false,
                NotSent
            );
        }

        // Started by `CallAsync`, which starts nothing once the signal aborted: a cancelled open never launches the app.
        Task<Envelope<Launched>>? started = null;
        // A cut-off launch whose `open` has not run yet starts no app.
        var inputId = _host.RequireDriver().InputId();
        Task<Envelope<Launched>> Start() =>
            started = driver.LaunchAsync(
                new LaunchRequest
                {
                    Path = target.Path,
                    BundleId = target.BundleId,
                    Arguments = spec.Macos ? [.. FreshStateArguments, .. spec.Arguments] : spec.Arguments,
                    Environment = spec.Environment,
                    Token = token,
                    // In the background unless `physicalInput` or the run's `--headed`: otherwise the app takes the keyboard from whoever is at the Mac.
                    Activate = spec.Activate,
                    TimeoutMs = operation.TimeoutMs,
                    ClaimMs = LaunchWait.LaunchReadyMs,
                    InputId = inputId,
                }
            );
        Launched launched;
        try
        {
            launched = await DesktopDriverCalls
                .CallAsync(
                    Start,
                    new DriverCall
                    {
                        Label = $"launch {target.Label}",
                        Input = true,
                        Signal = operation.Signal,
                        TimeoutSignal = operation.TimeoutSignal,
                        TimeoutMs = operation.TimeoutMs,
                        OnCutOff = () => driver.CancelInput(inputId),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // A launch the driver refused started nothing; any other may have started the app, which the next quit looks for.
            if (started is not null && !(cause is DriverFailure { NotDelivered: true }))
            {
                _pending = new PendingLaunch(target.Label, token, SettleLaunchAsync(started));
            }

            throw LaunchFailure(cause, target, spec.Arguments.Count > 0);
        }

        AppName = launched.App == "" ? target.Label : launched.App;
        Pid = launched.Pid;
        _token = token;
        _started = launched.Started ?? driver.ProcessStarted(launched.Pid);
        // The process and when it started, so a later run can quit it, and never a later process given the same id.
        await WriteRecordAsync(new LaunchRecord(token, launched.Pid, _started)).ConfigureAwait(false);
        return launched;
    }

    /// <summary>
    /// Attaches to the copy of <paramref name="target"/> that runs now, once any copy the engine launched before is quit, and answers it; answers
    /// nothing when no copy runs, so the caller launches one. Several copies, none in front, are refused: which one the user means cannot be told.
    /// No launch record names the copy, so neither a quit nor a later run's sweep ends it. Callers run it through <see cref="Serially{T}"/>.
    /// Upstream's <c>attach</c>.
    /// </summary>
    public async Task<RunningCopy?> AttachAsync(LaunchTarget target, DesktopOperation operation)
    {
        var driver = _host.RequireDriver();
        await QuitNowAsync(
                operation.Signal,
                operation.TimeoutMs,
                reportMissing: false,
                timeoutSignal: operation.TimeoutSignal
            )
            .ConfigureAwait(false);
        // The quit takes time too: a lookup with no budget left could still answer, and attach after the open gave up.
        if (operation.TimeoutMs <= 0)
        {
            throw new EngineException(
                "OPERATION_TIMEOUT",
                $"look for a running copy of {target.Label}: the operation's budget ran out before it was sent",
                retryable: false,
                NotSent
            );
        }

        IReadOnlyList<RunningCopy> copies;
        try
        {
            copies = await DesktopDriverCalls
                .CallAsync(
                    () => driver.RunningCopiesAsync(target.Path, target.Path is null ? target.BundleId : null),
                    new DriverCall
                    {
                        Label = $"look for a running copy of {target.Label}",
                        Input = false,
                        Signal = operation.Signal,
                        TimeoutSignal = operation.TimeoutSignal,
                        TimeoutMs = operation.TimeoutMs,
                    }
                )
                .ConfigureAwait(false);
        }
        catch (DriverFailure cause) when (cause.Code == "APP_NOT_FOUND")
        {
            throw LaunchFailure(cause, target, false);
        }
        catch (Exception cause)
        {
            throw DesktopDriverCalls.Translate(cause, $"look for a running copy of {target.Label}", false);
        }

        if (copies.Count == 0)
        {
            return null;
        }

        var active = copies.Where(copy => copy.Active).ToList();
        var chosen =
            copies.Count == 1 ? copies[0]
            : active.Count == 1 ? active[0]
            : null;
        if (chosen is null)
        {
            throw new EngineException(
                "INVALID_STATE",
                $"{copies.Count} copies of {target.Label} are running (processes {string.Join(", ", copies.Select(running => running.Pid))}), and none is in front, so the session cannot tell which one to attach to; bring one forward or quit the others, then open the app again",
                retryable: false
            );
        }

        AppName = chosen.App == "" ? target.Label : chosen.App;
        Pid = chosen.Pid;
        _started = chosen.Started ?? driver.ProcessStarted(chosen.Pid);
        _token = null;
        Attached = true;
        return chosen;
    }

    /// <summary>
    /// <see cref="QuitAsync"/> for a caller that asked for the app to end: a copy the session attached to is never quit, so it throws
    /// <paramref name="refusal"/>. Decided in the queue, so an attach still running when the call came cannot turn the quit into a quiet detach.
    /// Upstream's <c>quitLaunched</c>.
    /// </summary>
    public Task QuitLaunchedAsync(
        CancellationToken signal,
        int timeoutMs,
        Func<Exception> refusal,
        CancellationToken timeoutSignal = default,
        Func<Task<Action?>>? beforeQuit = null
    ) =>
        Serially(async () =>
        {
            if (Attached)
            {
                throw refusal();
            }

            var finish = beforeQuit is null ? null : await beforeQuit().ConfigureAwait(false);
            try
            {
                await QuitNowAsync(signal, timeoutMs, timeoutSignal: timeoutSignal).ConfigureAwait(false);
            }
            finally
            {
                finish?.Invoke();
            }

            return 0;
        });

    private static async Task<LaunchOutcome> SettleLaunchAsync(Task<Envelope<Launched>> started)
    {
        try
        {
            var answer = await started.ConfigureAwait(false);
            return answer.Ok
                ? new LaunchOutcome(answer.Data, false)
                : new LaunchOutcome(null, answer.Error?.Disposition?.Delivery == "not_delivered");
        }
        catch (Exception)
        {
            return new LaunchOutcome(null, false);
        }
    }

    /// <summary>The engine error for a failed launch, naming what to fix where the driver says what went wrong; <paramref name="launchArguments"/> is whether the target declared any.</summary>
    private static Exception LaunchFailure(Exception cause, LaunchTarget target, bool launchArguments)
    {
        if (cause is DriverFailure { NotDelivered: true } refused)
        {
            if (refused.Code == "APP_NOT_FOUND")
            {
                return new EngineException(
                    "ENGINE_FAILURE",
                    $"{refused.Message}; check the target's app.bundleId or app.appPath",
                    retryable: false,
                    cause
                );
            }

            if (DetailIs(refused, "kind", "not_started"))
            {
                return new EngineException(
                    "ENGINE_FAILURE",
                    $"launch {target.Label}: {refused.Message}{LaunchReport.SecondCopyClause("; ", refused.RunningBefore, launchArguments)}",
                    retryable: false,
                    cause
                );
            }
        }

        if (cause is DriverFailure unclaimed && DetailIs(unclaimed, "kind", "unclaimed"))
        {
            return new EngineException(
                "ACTION_MAY_HAVE_COMMITTED",
                $"{unclaimed.Message}, so none can be shown to be its own; the end of the attempt looks for it again{LaunchReport.HandOffClause("; ", unclaimed.RunningBefore)}",
                retryable: false,
                cause
            );
        }

        return DesktopDriverCalls.Translate(cause, $"launch {target.Label}", true);
    }

    /// <summary>Whether a failure's detail is the string <paramref name="expected"/>, whether the driver wrote it as text or as a JSON value.</summary>
    internal static bool DetailIs(DriverFailure failure, string key, string expected) =>
        failure.Details.GetValueOrDefault(key) switch
        {
            string text => text == expected,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString() == expected,
            _ => false,
        };

    /// <summary>Puts the launch record in the state directory, renamed into place so a worker killed mid-write never leaves half a record.</summary>
    private async Task WriteRecordAsync(LaunchRecord record)
    {
        if (Home is null)
        {
            return;
        }

        var file = Path.Combine(Home, LaunchOwnership.AppFile);
        var fields = new Dictionary<string, object?> { ["token"] = record.Token };
        if (record.Pid is { } pid)
        {
            fields["pid"] = pid;
        }

        if (record.Started is { } started)
        {
            fields["started"] = started;
        }

        await File.WriteAllTextAsync($"{file}.partial", JsonSerializer.Serialize(fields)).ConfigureAwait(false);
        File.Move($"{file}.partial", file, overwrite: true);
    }

    /// <summary>
    /// Runs launches and quits of this surface one at a time: two at once would each launch a copy into the one process id and launch record the
    /// engine keeps, and the end of the attempt would quit only one of them.
    /// </summary>
    public Task<T> Serially<T>(Func<Task<T>> run)
    {
        Task<T> next;
        lock (_lifecycleLock)
        {
            next = RunAfterAsync(_lifecycle, run);
            _lifecycle = next.ContinueWith(static _ => { }, TaskScheduler.Default);
        }

        return next;

        static async Task<T> RunAfterAsync(Task previous, Func<Task<T>> run)
        {
            await previous.ConfigureAwait(false);
            return await run().ConfigureAwait(false);
        }
    }

    /// <summary><see cref="QuitNowAsync"/> once no other launch or quit of this surface is running.</summary>
    public Task QuitAsync(CancellationToken signal, int timeoutMs, CancellationToken timeoutSignal = default) =>
        Serially(async () =>
        {
            await QuitNowAsync(signal, timeoutMs, timeoutSignal: timeoutSignal).ConfigureAwait(false);
            return 0;
        });

    /// <summary>
    /// Quits the app the engine launched, forcefully: a test needs it gone, not asked to save. It is ended by its process id, so another instance
    /// of the same app (the developer's own copy) is left alone, and waited for, so the next launch cannot find it still running. A process that
    /// exited on its own, or whose id the OS gave to another process since, is not running any more, and nothing is killed. Until the process is
    /// known to be gone, the engine keeps it as its own, so a quit that failed is tried again. A failed launch that turns out to have left no
    /// process is reported, so the user can look for a copy by hand, unless <paramref name="reportMissing"/> is false, as before a new launch.
    /// </summary>
    private async Task QuitNowAsync(
        CancellationToken signal,
        int timeoutMs,
        bool reportMissing = true,
        CancellationToken timeoutSignal = default
    )
    {
        var deadline = LaunchOwnership.Now() + timeoutMs;
        var pending = _pending;
        if (Pid is null && pending is not null)
        {
            // The driver may still report the process the launch started: wait for it, short of the quit's budget by `ExitWaitMs`, so a process found at the end can still be seen to exit.
            var wait = Math.Min(Math.Max(timeoutMs - ExitWaitMs, 0), PendingSettleMs);
            var (timedOut, settled) = await SettleWithinAsync(pending.Settled, wait, signal).ConfigureAwait(false);
            if (signal.IsCancellationRequested)
            {
                throw DesktopDriverCalls.AbortError(
                    signal,
                    timeoutSignal,
                    $"looking for the process a launch of {pending.Target} started"
                );
            }

            // The driver gave the launch up before `open` ran: it started no app, and there is nothing to look for.
            if (settled is { NotStarted: true })
            {
                _pending = null;
                if (Home is not null)
                {
                    DeleteQuietly(Path.Combine(Home, LaunchOwnership.AppFile));
                }

                return;
            }

            // A process carrying the launch's token is its own, whether or not the driver reported it.
            var carriers = await _host.RequireDriver().ProcessesCarryingAsync(pending.Token).ConfigureAwait(false)
                ?? throw new EngineException(
                    "ENGINE_FAILURE",
                    $"could not tell whether a launch of {pending.Target} started the app: looking for its token among the processes failed; quitting tries again",
                    retryable: false
                );
            var owned = new HashSet<int>(carriers);
            // The process the launch answered with, while it is still that process: its id may be another's by now.
            if (
                !timedOut
                && settled?.Launched is { } answered
                && (
                    carriers.Contains(answered.Pid)
                    || (
                        answered.Started is { } answeredStart
                        && _host.RequireDriver().ProcessStarted(answered.Pid) == answeredStart
                    )
                )
            )
            {
                owned.Add(answered.Pid);
            }

            // A launch that answered without a process may have started the app a moment later: look again, within the budget.
            if (owned.Count == 0 && !timedOut)
            {
                var whole = LaunchOwnership.Now() + LateAppMs;
                foreach (
                    var pid in await LateCarriersAsync(
                            pending.Token,
                            Math.Min(deadline - ExitWaitMs, whole),
                            whole,
                            signal,
                            pending.Target,
                            timeoutSignal
                        )
                        .ConfigureAwait(false)
                )
                {
                    owned.Add(pid);
                }
            }

            if (!await LaunchOwnership.KilledAsync([.. owned], deadline, signal, timeoutSignal).ConfigureAwait(false))
            {
                throw new EngineException(
                    "ENGINE_FAILURE",
                    $"the process a launch of {pending.Target} started did not exit; quitting tries again",
                    retryable: false
                );
            }

            // A launch still running may yet start the app: it stays pending.
            if (owned.Count == 0 && timedOut)
            {
                throw new EngineException(
                    "ENGINE_FAILURE",
                    $"could not tell whether a launch of {pending.Target} started the app: it had not finished; quitting tries again",
                    retryable: false
                );
            }

            _pending = null;
            foreach (var pid in owned)
            {
                _host.RequireDriver().ForgetProcess(pid);
            }

            if (Home is not null)
            {
                DeleteQuietly(Path.Combine(Home, LaunchOwnership.AppFile));
            }

            if (owned.Count > 0 || !reportMissing)
            {
                return;
            }

            throw new EngineException(
                "ENGINE_FAILURE",
                $"a launch of {pending.Target} failed, and no process it started was found; if the app is running, quit it by hand",
                retryable: false
            );
        }

        var current = Pid;
        var launchToken = _token;
        _host.OnGone();
        // An app that exited on its own leaves only its token, which the processes it started still carry.
        if (current is null && launchToken is null)
        {
            return;
        }

        // A copy the user started is theirs: the session lets it go and leaves it running.
        if (Attached && current is { } attachedPid)
        {
            _host.Driver()?.ForgetProcess(attachedPid);
            Drop();
            return;
        }

        var app = current is { } named ? $"the app (process {named})" : "the app";
        var ownedNow = new List<int>();
        if (current is { } running && await RunningAsync(running).ConfigureAwait(false))
        {
            ownedNow.Add(running);
        }

        // The processes that carry the app's launch token, as the sweep after a killed worker finds them, and their descendants: they go with the app, so none outlives the test.
        var startedByApp = launchToken is null
            ? []
            : await _host.RequireDriver().ProcessesCarryingAsync(launchToken).ConfigureAwait(false)
                ?? throw new EngineException(
                    "ENGINE_FAILURE",
                    $"could not tell which processes {app} started: looking for its launch token failed; quitting tries again",
                    retryable: false
                );
        foreach (var carrier in startedByApp)
        {
            if (!ownedNow.Contains(carrier))
            {
                ownedNow.Add(carrier);
            }
        }

        if (!await LaunchOwnership.KilledAsync(ownedNow, deadline, signal, timeoutSignal).ConfigureAwait(false))
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                $"{app} or a process it started did not exit",
                retryable: false
            );
        }

        if (current is { } forgotten)
        {
            _host.Driver()?.ForgetProcess(forgotten);
        }

        Drop();
        if (Home is not null)
        {
            DeleteQuietly(Path.Combine(Home, LaunchOwnership.AppFile));
        }
    }

    private static void DeleteQuietly(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Best effort, as upstream's `rm(..., { force: true }).catch(() => undefined)`.
        }
    }

    /// <summary>
    /// The processes carrying a launch's token, looked for until one appears or <paramref name="until"/> passes; none when none did through the whole
    /// wait, which ends at <paramref name="whole"/>. A cancel throws <c>CANCELLED</c> (or <c>OPERATION_TIMEOUT</c> when the budget ran out), and a scan that failed or a wait cut short of
    /// <paramref name="whole"/> <c>ENGINE_FAILURE</c>, so the launch stays pending.
    /// </summary>
    private async Task<IReadOnlyList<int>> LateCarriersAsync(
        string token,
        long until,
        long whole,
        CancellationToken signal,
        string target,
        CancellationToken timeoutSignal = default
    )
    {
        // None found is a finding only after a whole wait of scans that answered: a cancel, a scan that failed, or a wait the budget cut short
        // proves nothing, and the launch's record must stay for the next quit or sweep.
        var failed = false;
        while (LaunchOwnership.Now() < until && !signal.IsCancellationRequested)
        {
            await LaunchOwnership.SleepAsync(LateAppPollMs, CancellationToken.None).ConfigureAwait(false);
            var carriers = await _host.RequireDriver().ProcessesCarryingAsync(token).ConfigureAwait(false);
            if (carriers is null)
            {
                failed = true;
            }
            else if (carriers.Count > 0)
            {
                return carriers;
            }
        }

        if (signal.IsCancellationRequested)
        {
            throw DesktopDriverCalls.AbortError(
                signal,
                timeoutSignal,
                $"looking for the process a launch of {target} started"
            );
        }

        if (failed)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                $"could not tell whether a launch of {target} started the app: looking for its token among the processes failed; quitting tries again",
                retryable: false
            );
        }

        if (until < whole)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                $"could not tell whether a launch of {target} started the app: the quit ran out of time to look for it; quitting tries again",
                retryable: false
            );
        }

        return [];
    }

    /// <summary>
    /// Whether the process the engine launched still runs: the id alone does not show that, since another process can take it over once the app
    /// quits, so it must have started when the launch's did, or else carry the launch's token. A process that cannot be told either way throws, and
    /// stays the engine's, so a quit tries again and the launch record stays.
    /// </summary>
    public async Task<bool> RunningAsync(int pid)
    {
        if (!LaunchOwnership.Alive(pid))
        {
            return false;
        }

        var driver = _host.RequireDriver();
        if (_started is { } started)
        {
            var now = driver.ProcessStarted(pid);
            if (now is { } at)
            {
                return at == started;
            }

            // Gone between the two looks; still there, its start unreadable, it is the app only if it carries the token.
            if (!LaunchOwnership.Alive(pid))
            {
                return false;
            }
        }

        var carriers = _token is null ? null : await driver.ProcessesCarryingAsync(_token).ConfigureAwait(false);
        if (carriers is null)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                $"could not tell whether process {pid} is still the app the engine launched; quitting tries again",
                retryable: false
            );
        }

        return carriers.Contains(pid);
    }

    /// <summary>
    /// Forgets the process, which exited on its own, but keeps its launch token: a process it started may still run, and the next quit ends it.
    /// Upstream's <c>exited</c>.
    /// </summary>
    public void Exited()
    {
        var token = _token;
        Drop();
        _token = token;
    }

    /// <summary>Forgets the launched or attached process, once it is gone or let go.</summary>
    public void Drop()
    {
        Pid = null;
        _started = null;
        _token = null;
        Attached = false;
    }

    /// <summary>The driver's answer within <paramref name="ms"/>, or a timeout; a cancelled wait answers at once. Upstream's <c>settleWithin</c>.</summary>
    private static async Task<(bool TimedOut, T? Value)> SettleWithinAsync<T>(
        Task<T> promise,
        int ms,
        CancellationToken signal
    )
    {
        using var timer = new CancellationTokenSource();
        var limit = Task.Delay(Math.Max(ms, 0), timer.Token);
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = signal.Register(() => aborted.TrySetResult());
        try
        {
            var winner = await Task.WhenAny(promise, limit, aborted.Task).ConfigureAwait(false);
            return winner == promise ? (false, await promise.ConfigureAwait(false)) : (true, default);
        }
        finally
        {
            await timer.CancelAsync().ConfigureAwait(false);
        }
    }
}
