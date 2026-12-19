// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using E2E.Internal;

namespace E2E;

/// <summary>Calls a target's <c>app.command.env</c> function (upstream's <c>commandEnvs</c> in <c>run/provision.ts</c>).</summary>
internal static class CommandEnvs
{
    private static readonly TimeSpan DefaultStartupTimeout = TimeSpan.FromSeconds(60);

    // One call of an env function per run scope and function (upstream's `calls` map, keyed by the function), shared by every
    // target that names it; the service set the function is called with is part of the key, since targets that share a function
    // can see different services.
    private static readonly ConcurrentDictionary<(string Scope, CommandEnv Env, string ServiceSet), EnvCall> Calls =
        new();

    /// <summary>
    /// Calls the env function the config gave <paramref name="targetName"/>, with the services, and returns the variables it returned: checked like a
    /// static <c>env</c> object, with <c>{port}</c> expanded to the target URL's port. Null when the target has no env function. A config or
    /// infrastructure error the function throws keeps its code; any other error becomes <c>INVALID_CONFIG</c>, since the function is setup code. A
    /// function that does not return within the command's <c>startupTimeout</c> fails the start with <c>APP_UNREACHABLE</c>.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>?> ResolveAsync(
        E2EConfig config,
        string scope,
        string targetName,
        ResolvedApp app,
        ServiceValues services,
        CancellationToken cancellationToken,
        ServiceValues? envServices = null
    )
    {
        if (
            !config.CommandEnvs.TryGetValue(targetName, out var env)
            || app.Command is not { } command
            || app.ReadyUrl is null
        )
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var label = "target \"" + targetName + "\" app.command";
        var timeout = command.StartupTimeout ?? DefaultStartupTimeout;

        // Each distinct function runs once per run, so targets that share a function share its result. The call keeps when it started and when it
        // settled, so every target sharing it is held to its own startupTimeout from the start, whatever order the targets come in.
        var call = Calls.GetOrAdd((scope, env, ServiceSetOf(services)), _ =>
            StartEnvCall(env, envServices ?? services, label)
        );

        // The function cannot be forced to stop, so the wait is bounded and a result that comes later is ignored.
        IReadOnlyDictionary<string, string?>? returned;
        try
        {
            var remaining = timeout - Stopwatch.GetElapsedTime(call.StartedAt);
            var wait = remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
            if (
                await Task.WhenAny(call.Result, Task.Delay(wait, cancellationToken)).ConfigureAwait(false)
                != call.Result
            )
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw Unreachable(label, timeout);
            }

            // A call an earlier target waited on may have settled after this target's own budget ran out.
            if (call.SettledAt is { } settled && Stopwatch.GetElapsedTime(call.StartedAt, settled) > timeout)
            {
                throw Unreachable(label, timeout);
            }

            returned = await call.Result.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }

        return TargetApps.ReturnedEnv(returned, label, app.Base is { } baseUrl ? Urls.PortOf(baseUrl) : null);
    }

    /// <summary>Forgets the calls of a run scope, when the run ends and its services stop, so the next run calls the functions again.</summary>
    public static void Forget(string scope)
    {
        foreach (var key in Calls.Keys.Where(key => string.Equals(key.Scope, scope, StringComparison.Ordinal)))
        {
            Calls.TryRemove(key, out _);
        }
    }

    /// <summary>Forgets every call, when the run ends.</summary>
    public static void ForgetAll() => Calls.Clear();

    // A stable key for the service set an env function is called with: the sorted names, so targets that see the same
    // services share one call and targets that see different services do not.
    private static string ServiceSetOf(ServiceValues services) =>
        string.Join(",", services.Keys.OrderBy(key => key, StringComparer.Ordinal));

    private static EngineException Unreachable(string label, TimeSpan timeout) =>
        new(
            "APP_UNREACHABLE",
            label
                + ".env didn't return within "
                + ((long)timeout.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " ms"
        );

    // Starts one call (upstream's `startEnvCall`). A config or infrastructure error the function throws keeps its code. Any other error becomes
    // INVALID_CONFIG, since the function is setup code.
    private static EnvCall StartEnvCall(CommandEnv env, ServiceValues services, string label)
    {
        var call = new EnvCall(Stopwatch.GetTimestamp());
        call.Result = Task.Run(async () =>
        {
            try
            {
                return await env(services, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                throw cause is E2EException and not TestException
                    ? cause
                    : new ConfigurationException("INVALID_CONFIG", label + ".env threw: " + cause.Message, cause);
            }
            finally
            {
                call.SettledAt = Stopwatch.GetTimestamp();
            }
        });
        _ = call.Result.ContinueWith(static task => _ = task.Exception, TaskScheduler.Default);
        return call;
    }

    private sealed class EnvCall(long startedAt)
    {
        public long StartedAt { get; } = startedAt;

        public long? SettledAt { get; set; }

        public Task<IReadOnlyDictionary<string, string?>> Result { get; set; } = null!;
    }
}
