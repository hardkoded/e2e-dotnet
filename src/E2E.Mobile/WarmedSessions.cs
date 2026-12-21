// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>A session warm opened, under the name finish reports it by. Upstream's <c>WarmedSession</c> (<c>pool.ts</c>).</summary>
internal sealed record WarmedSession(string Session, IDeviceClient Client);

/// <summary>One warmed session whose close did not go through: <see cref="Reason"/> is null while the close was still running at the deadline. Upstream's <c>SessionClose</c> (<c>warm.ts</c>).</summary>
internal sealed record SessionClose(string Session, string? Reason);

/// <summary>One slot <see cref="WarmedSessions.WarmSessionAsync"/> warms. Upstream's <c>WarmSlot</c> (<c>warm.ts</c>).</summary>
internal sealed record WarmSlot
{
    public required MobilePlatform Platform { get; init; }

    public required SlotBinding Binding { get; init; }

    /// <summary>The session the slot's worker resumes.</summary>
    public required string Session { get; init; }

    public required int Slot { get; init; }

    public required int Slots { get; init; }

    /// <summary>Whether another session's claim fails the runner step too, so the local pool can move the slot to another device.</summary>
    public bool Movable { get; init; }
}

/// <summary>
/// Warming a worker slot's device in prepare, the same for a local device and a leased one: boot it and start the iOS automation runner under
/// the session its worker resumes, close every session warmed this way when the run is done with it, and undo it all when prepare fails
/// part-way. The sessions one run's prepare warmed, by name, and the outcome of each close, an abandoned slot included. Upstream's
/// <c>WarmedSessions</c> and <c>warm.ts</c>.
/// </summary>
internal sealed class WarmedSessions
{
    /// <summary>The reason a close that had not finished when the budget ended is named by.</summary>
    internal const string PendingClose = "the close did not finish in time";

    /// <summary>How long a prepare that failed part-way gets to undo what it did: no finish follows to give it a budget. Upstream's <c>ROLLBACK_TIMEOUT_MS</c>.</summary>
    internal static readonly TimeSpan RollbackTimeout = TimeSpan.FromSeconds(30);

    private readonly List<WarmedSession> _open = [];

    /// <summary>The closes of the sessions a slot gave up or finish started, whose outcome the rollback and finish still report: a close that was refused or is still running names its session there.</summary>
    private readonly ConcurrentDictionary<string, string?> _closes = new(StringComparer.Ordinal);

    /// <summary>The closes an abandoned slot started, which <see cref="CloseAsync"/> waits for with its own: upstream's <c>close</c> waits for every tracked close, not only the ones it starts.</summary>
    private readonly List<Task> _abandoned = [];

    // The closes a close that outlived its budget left running, so a caller can keep a device claimed until they settle.
    private Task _pending = Task.CompletedTask;

    /// <summary>The closes started by <see cref="CloseAsync"/> that had not settled when it returned, or a completed task.</summary>
    public Task PendingCloses()
    {
        lock (_abandoned)
        {
            return _pending;
        }
    }

    /// <summary>Holds a session before its first command: a boot that fails still opened it. Upstream's <c>hold</c>.</summary>
    public void Hold(string session, IDeviceClient client)
    {
        lock (_open)
        {
            _open.Add(new WarmedSession(session, client));
        }
    }

    /// <summary>Forgets the close outcomes an earlier run of the target left unreported: they belong to that run.</summary>
    public void Forget()
    {
        _closes.Clear();
    }

    /// <summary>Forgets a session the daemon never opened, so no close is sent for it. Upstream's <c>forget(session)</c>.</summary>
    public void Forget(string session)
    {
        lock (_open)
        {
            _open.RemoveAll(warmed => warmed.Session == session);
        }
    }

    /// <summary>Gives up a slot's device: closes its session, so the device is free for another session. Upstream's <c>abandon</c>.</summary>
    public async Task AbandonAsync(string session, CancellationToken cancellationToken)
    {
        List<WarmedSession> gone;
        var closes = _closes;
        lock (_open)
        {
            gone = [.. _open.Where(warmed => warmed.Session == session)];
            _open.RemoveAll(warmed => warmed.Session == session);
        }

        foreach (var warmed in gone)
        {
            closes[warmed.Session] = null;
        }

        // As upstream's `untilAborted(closing, signal)`: wait for the closes, or for the caller to cancel.
        var closing = Task.WhenAll(gone.Select(warmed => CloseTrackedAsync(warmed, closes, cancellationToken)));
        Track(closing);
        await closing.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Abandons a cancelled boot at once. The boot can still claim the device, so only the close on this client after the boot settles counts.
    /// Upstream's <c>abandonBoot</c>.
    /// </summary>
    public Task AbandonBoot(Task boot, IDeviceClient client, string session)
    {
        lock (_open)
        {
            _open.RemoveAll(warmed => warmed.Session == session);
        }

        _closes[session] = null;
        var warmed = new WarmedSession(session, client);
        _ = CloseAtOnceAsync();

        async Task CloseAtOnceAsync()
        {
            // The close at once is not tracked: its outcome is the boot's close, below. It starts inline, as upstream's `void close()` calls
            // `closeSession(client)` synchronously, so the call is sent before the caller can look at the command stream.
            using var bound = new CancellationTokenSource(RollbackTimeout);
            await client
                .CallAsync(DeviceMethods.SessionsClose, null, bound.Token)
                .ContinueWith(static _ => { }, TaskScheduler.Default)
                .ConfigureAwait(false);
        }
        var closing = Task.Run(async () =>
        {
            // A boot that failed still opened the session: close it all the same.
            await boot.ContinueWith(static _ => { }, TaskScheduler.Default).ConfigureAwait(false);

            await CloseTrackedAsync(warmed, _closes, CancellationToken.None).ConfigureAwait(false);
        });
        Track(closing);
        return closing;
    }

    private void Track(Task closing)
    {
        lock (_abandoned)
        {
            _abandoned.Add(closing);
        }
    }

    /// <summary>
    /// Closes every session still open and returns every close that did not go through, in name order, once all settled, the token was canceled,
    /// or <paramref name="timeout"/> (less a reserve to report in) ran out. A session that is gone was closed by its worker first. Upstream's
    /// <c>close</c>.
    /// </summary>
    public async Task<IReadOnlyList<SessionClose>> CloseAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken,
        TimeProvider clock
    )
    {
        List<WarmedSession> sessions;
        var closes = _closes;
        lock (_open)
        {
            sessions = [.. _open];
            _open.Clear();
        }

        // A session whose close does not finish in time stays on the list, with that as its reason.
        foreach (var warmed in sessions)
        {
            closes[warmed.Session] = null;
        }

        // Leave time to report unconfirmed closes before the caller's own deadline.
        var budget = timeout;
        if (budget > TimeSpan.FromMilliseconds(1) && budget != Timeout.InfiniteTimeSpan)
        {
            budget -= TimeSpan.FromTicks(Math.Min(TimeSpan.FromMilliseconds(250).Ticks, (budget.Ticks + 3) / 4));
        }

        Task[] abandoned;
        lock (_abandoned)
        {
            abandoned = [.. _abandoned];
            _abandoned.Clear();
        }

        await CleanupBudget
            .WithinAsync(
                token =>
                {
                    var closing = Task.WhenAll(
                        sessions
                            .Select(warmed => CloseTrackedAsync(warmed, closes, token))
                            .Concat(
                                abandoned.Select(pending =>
                                    pending.ContinueWith(static _ => { }, TaskScheduler.Default)
                                )
                            )
                    );
                    var tracked = closing.ContinueWith(
                        static done =>
                        {
                            _ = done.Exception;
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                    lock (_abandoned)
                    {
                        _pending = Task.WhenAll(_pending, tracked);
                    }

                    return closing;
                },
                budget,
                cancellationToken,
                clock
            )
            .ConfigureAwait(false);
        return
        [
            .. closes
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new SessionClose(pair.Key, pair.Value)),
        ];
    }

    /// <summary>
    /// The request <c>boot</c> takes for a selection. One that names no device asks agent-device to pick among several
    /// shut-down matches (on iOS an iPhone over an iPad over an Apple TV, on Android a phone or tablet over a TV, then the newest OS, then name order) instead of failing with <c>AMBIGUOUS_MATCH</c>;
    /// several booted matches still fail. Upstream's <c>bootRequest</c>.
    /// </summary>
    public static JsonObject BootRequest(DeviceSelection selection) =>
        (selection.Device ?? selection.Udid ?? selection.Serial) is null
            ? selection.ToArgs(("pick", JsonValue.Create("newest")))
            : selection.ToArgs();

    /// <summary><c>agent-device could not close session "&lt;name&gt;" (&lt;reason&gt;), ...</c>, or null when every close went through. Upstream's <c>unclosedSessions</c>.</summary>
    public static string? UnclosedSessions(IEnumerable<SessionClose> closes)
    {
        var open = string.Join(", ", closes.Select(close => $"\"{close.Session}\" ({close.Reason ?? PendingClose})"));
        return open.Length == 0 ? null : $"agent-device could not close session {open}";
    }

    /// <summary>
    /// Runs <paramref name="cleanup"/> after a prepare failed part-way with <paramref name="cause"/>, within 30 seconds, and returns the error
    /// to throw: <paramref name="cause"/> itself when the cleanup went through, else <see cref="WithDetail"/> of it. <paramref name="cleanup"/>
    /// settles once its token is canceled. Upstream's <c>rollback</c>.
    /// </summary>
    public static async Task<Exception> RollbackAsync(
        Exception cause,
        Func<CancellationToken, Task> cleanup,
        Action<string> log,
        TimeProvider clock
    )
    {
        using var deadline = new CancellationTokenSource(RollbackTimeout, clock);
        try
        {
            await cleanup(deadline.Token).ConfigureAwait(false);
            return cause;
        }
        catch (Exception failure)
        {
            // The prepare's own failure is the one the caller needs; the cleanup's is its detail.
            log($"cleanup after failed prepare: {failure.Message}");
            return WithDetail(cause, failure.Message);
        }
        finally
        {
            // A cleanup that reported ahead of its deadline may leave a close or a release running: tell it to stop.
            await deadline.CancelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>A new error of <paramref name="cause"/>'s kind and code, <paramref name="cause"/> its cause, with <paramref name="detail"/> on a line after its message. Upstream's <c>withDetail</c>.</summary>
    public static Exception WithDetail(Exception cause, string detail)
    {
        var text = $"{cause.Message}\n{detail}";
        return cause switch
        {
            ConfigurationException configuration => new ConfigurationException(configuration.Code, text, configuration),
            EngineException engine => new EngineException(engine.Code, text, engine.Retryable, engine),
            OperationCanceledException => new EngineException(
                EngineErrorCodes.Cancelled,
                text,
                retryable: false,
                cause
            ),
            _ => new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, cause),
        };
    }

    /// <summary>
    /// Boots a slot's device and starts the iOS automation runner on it, under the session its worker resumes, held in
    /// <paramref name="sessions"/> from the start. The app is left to the first test's <c>app.open()</c>, which launches it with the target's launch
    /// arguments and permissions: an open here would only be relaunched by it. A device another agent-device session refuses is a
    /// <see cref="TakenDevice"/> for a movable slot; any other failure is thrown as it is. Logs one line of how long the boot and the runner start
    /// took, a failed step included. Upstream's <c>warmSession</c>.
    /// </summary>
    public static async Task WarmSessionAsync(
        WarmedSessions sessions,
        IDeviceClient client,
        WarmSlot warm,
        MobilePrepareInfo info,
        CancellationToken cancellationToken
    )
    {
        var (platform, binding, session) = (warm.Platform, warm.Binding, warm.Session);
        var label = DeviceBindings.DeviceLabel(binding) ?? $"a booted {platform.WireName()} device";
        var where = DevicePool.DeviceSelectionFor(platform, binding);
        var at = $"session {session} on {label}";
        sessions.Hold(session, client);
        info.Log($"booting {label} ({warm.Slot + 1} of {warm.Slots})");
        var took = new List<string>();
        var booted = false;
        Task<JsonNode?>? boot = null;
        try
        {
            await TimedAsync(took, "boot", () =>
                    DeviceErrors.RunCommandAsync(
                        "boot",
                        token => boot = client.CallAsync(DeviceMethods.DevicesBoot, BootRequest(where), token),
                        cancellationToken,
                        at
                    )
                )
                .ConfigureAwait(false);
            booted = true;
            if (platform == MobilePlatform.Ios)
            {
                await TimedAsync(took, "iOS runner", () =>
                        PrepareRunnerAsync(client, where, info, at, warm.Movable, cancellationToken)
                    )
                    .ConfigureAwait(false);
            }
        }
        catch (Exception) when (!booted && boot is not null && cancellationToken.IsCancellationRequested)
        {
            var closing = sessions.AbandonBoot(boot, client, session);

            // A boot that already settled has only its close left: join it, so the rollback that follows reports its outcome, not a race with it.
            if (boot.IsCompleted)
            {
                // A close that outlasts the rollback is named by the rollback as unfinished.
                await Task.WhenAny(closing, Task.Delay(RollbackTimeout)).ConfigureAwait(false);
            }

            throw;
        }
        catch (Exception cause)
            when (DeviceErrors.IsDpUnsupported(cause) || DeviceErrors.IsDpUnsupported(cause.InnerException))
        {
            // The daemon refused every command, a close included: it never opened the session.
            sessions.Forget(session);
            throw;
        }
        catch (Exception cause)
            when (warm.Movable && binding.DeviceId is { } deviceId && DeviceErrors.DeviceHolder(cause) is { } holder)
        {
            // A short-lived command's claim after the boot ends with that command, so the worker's start may try the device again.
            throw new TakenDevice(
                deviceId,
                $"agent-device session \"{holder}\"",
                cause,
                booted && DeviceErrors.IsShortLivedClaim(cause),
                holder
            );
        }
        finally
        {
            info.Log($"{label}: {string.Join(", ", took)}");
        }
    }

    private static async Task CloseTrackedAsync(
        WarmedSession warmed,
        ConcurrentDictionary<string, string?> open,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await warmed.Client.CallAsync(DeviceMethods.SessionsClose, null, cancellationToken).ConfigureAwait(false);
            open.TryRemove(warmed.Session, out _);
        }
        catch (Exception cause)
            when (cause is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A session that is gone was closed by its worker first.
            if (DeviceErrors.IsNoSession(cause))
            {
                open.TryRemove(warmed.Session, out _);
            }
            else
            {
                open[warmed.Session] = DeviceErrors.Message(cause);
            }
        }
    }

    /// <summary>A <see cref="TimedAsync{T}"/> for a step with no result.</summary>
    private static async Task TimedAsync(List<string> took, string name, Func<Task> step)
    {
        await TimedAsync(took, name, async () =>
            {
                await step().ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one warm-up step and appends <c>&lt;name&gt; &lt;seconds&gt;s</c> to <paramref name="took"/>, also when the
    /// step throws, so the line warm logs for the slot says where a slow or failed prepare spent its time.
    /// </summary>
    private static async Task<T> TimedAsync<T>(List<string> took, string name, Func<Task<T>> step)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            return await step().ConfigureAwait(false);
        }
        finally
        {
            took.Add(
                $"{name} {Stopwatch.GetElapsedTime(start).TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)}s"
            );
        }
    }

    /// <summary>
    /// Starts the slot's iOS automation runner under <c>prepare ios-runner</c>, whose startup budget covers a cold
    /// simulator. Left to the first open, the start runs inside that request's 90 s envelope, which a cold runner on a
    /// loaded CI Mac outlasts. A runner that is busy or wedged ends the run
    /// here. Any other failure is logged and left to the first attempt.
    /// </summary>
    private static async Task PrepareRunnerAsync(
        IDeviceClient client,
        DeviceSelection where,
        MobilePrepareInfo info,
        string at,
        bool movable,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await DeviceErrors
                .RunCommandAsync(
                    "prepare ios-runner",
                    token =>
                        client.CallAsync(
                            DeviceMethods.CommandPrepare,
                            where.ToArgs(("action", JsonValue.Create("ios-runner"))),
                            token
                        ),
                    cancellationToken,
                    at
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (!cancellationToken.IsCancellationRequested
                && !DeviceErrors.IsRunnerFailure(cause)
                && !(movable && DeviceErrors.DeviceHolder(cause) is not null)
            )
        {
            info.Log(
                $"{at}: automation runner not prepared ({DeviceErrors.Message(cause)}); the first attempt starts it"
            );
        }
    }
}
