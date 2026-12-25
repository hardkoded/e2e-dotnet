// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>The process behind a <see cref="Define.Server"/> service (upstream's <c>run/server-process.ts</c>).</summary>
internal static class ServerProcess
{
    /// <summary>Starts the server, yields where it listens, and stops it once the service is no longer needed (upstream's <c>runServer</c>).</summary>
    public static async IAsyncEnumerable<object> RunServer(
        ServerOptions spec,
        ServiceStartContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        // The caller's enumerator token ends the start as the signal does, but surfaces as a cancellation.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.Signal, cancellationToken);
        var signal = linked.Token;
        var projectRoot = context.ProjectRoot;
        Command.CheckLog(new CommandConfig { Executable = spec.Executable, Log = spec.Log }, "server()", projectRoot);
        var port = spec.Port ?? await FreePort(spec.Host, signal).ConfigureAwait(false);
        if (spec.Port is null)
        {
            // The services started with this one run their code, and one that fails at once cancels this one, before the port is used.
            await context.Launched.ConfigureAwait(false);
        }

        if (signal.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield break;
        }

        var url = ServerUrl(spec.Host, port);
        var timeout = spec.StartupTimeout ?? RunServices.DefaultStartupTimeout;
        var clock = Stopwatch.StartNew();
        var values = new ServerContext(port, context.Services);
        var args = spec.Args;
        if (spec.ArgsFunction is { } argsFunction)
        {
            args = await Called(token => argsFunction(values, token), "server() args", timeout, clock, signal)
                .ConfigureAwait(false);
            if (!signal.IsCancellationRequested)
            {
                args = Command.CommandArgs(args, "server() args");
            }
        }

        if (signal.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield break;
        }

        var env = spec.Env;
        if (spec.EnvFunction is { } envFunction)
        {
            env = await Called(token => envFunction(values, token), "server() env", timeout, clock, signal)
                .ConfigureAwait(false);
            if (!signal.IsCancellationRequested && env is null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "server() env must return an object of variable names to strings, like { PORT: '3000' }, got null"
                );
            }
        }

        if (signal.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield break;
        }

        var readyUrl = ReadyPathUrl(spec.ReadyPath, url);
        var reported = Task.CompletedTask;

        // Its continuations run inline, so what waited on it is reported before anything after the publish, a stop included.
        var published = new TaskCompletionSource();

        // Read after ExitReport, which is where `reported` is set.
        async Task Reported(Task exitReport)
        {
            await exitReport.ConfigureAwait(false);
            await reported.ConfigureAwait(false);
        }

        var server = new ManagedProcess(
            "the server",
            new CommandConfig
            {
                Executable = spec.Executable,
                Args = args,
                Cwd = spec.Cwd,
                Env = env is null ? null : Command.EnvVariables(env),
                InheritEnv = spec.InheritEnv,
                StartupTimeout = spec.StartupTimeout,
                ShutdownTimeout = spec.ShutdownTimeout,
                Log = spec.Log,
                ReuseExisting = spec.ReuseExisting,
            },
            projectRoot,
            new Readiness(readyUrl),
            new ManagedProcessHooks
            {
                Ci = context.Ci ?? E2EConfig.IsCi(name => context.Env.GetValueOrDefault(name)),
                Env = context.Env,
                Notice = (message, level) => Say(context, message, level),
                // An exit seen before the service is published waits for that, then is reported in order.
                Exited = () =>
                    reported = published.Task.ContinueWith(
                        _ => context.Exiting(),
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    ),
                UnexpectedExit = cause =>
                    reported = reported.ContinueWith(
                        _ => context.Fail(cause),
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    ),
            }
        );
        var ready = false;
        try
        {
            await server.StartAsync(signal).ConfigureAwait(false);
            if (signal.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield break;
            }

            context.Publishing();
            published.TrySetResult();
            if (!server.Reused)
            {
                context.Notice("listening at " + Urls.PrintableUrl(url));
            }
            else if (spec.EnvFunction is not null)
            {
                Say(
                    context,
                    "the process at "
                        + Urls.PrintableUrl(readyUrl)
                        + " didn't get the variables from its env function. Restart it with them, or give fixed ports to the services it uses",
                    NoticeLevel.Warning
                );
            }

            ready = true;
            yield return new ServerValue(url, port);
        }
        finally
        {
            // The signal of a ready server aborts on a second Ctrl+C or an overrun stop: the process is killed at once.
            await server.StopAsync(ready ? context.Signal : default).ConfigureAwait(false);

            // Releases an exit of a server that never got published: it does not count.
            published.TrySetResult();

            // An exit seen before the stop is reported before the run reads its errors.
            await Task.WhenAny(Reported(server.ExitReport), Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None))
                .ConfigureAwait(false);
        }
    }

    // Upstream's `ServerStartContext.notice(message, level?)`: a context the runner made carries the level.
    private static void Say(ServiceStartContext context, string message, NoticeLevel level)
    {
        if (context.LeveledNotice is { } leveled && leveled.For == context.Notice)
        {
            leveled.Say(message, level);
            return;
        }

        context.Notice(message);
    }

    private static string ReadyPathUrl(string readyPath, string url)
    {
        var origin = new Uri(url);
        var resolved = new Uri(origin, readyPath);
        return
            Uri.Compare(
                resolved,
                origin,
                UriComponents.SchemeAndServer,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase
            ) == 0
            ? resolved.AbsoluteUri
            : throw new ConfigurationException(
                "INVALID_CONFIG",
                "server() readyPath must stay on the server's origin (" + url + ")"
            );
    }

    private static string BindHost(string host) => host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;

    private static string ServerUrl(string host, int port)
    {
        var target = BindHost(host);
        if (target == "0.0.0.0")
        {
            target = "127.0.0.1";
        }
        else if (target == "::")
        {
            target = "::1";
        }

        var bracketed = target.Contains(':', StringComparison.Ordinal) ? "[" + target + "]" : target;
        return "http://" + bracketed + ":" + port.ToString(CultureInfo.InvariantCulture);
    }

    private static async Task<int> FreePort(string host, CancellationToken signal)
    {
        var bare = BindHost(host);

        try
        {
            var address = IPAddress.TryParse(bare, out var parsed)
                ? parsed
                : (await Dns.GetHostAddressesAsync(bare, signal).ConfigureAwait(false))[0];
            using var probe = new TcpListener(address, 0);
            probe.Start();
            return ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        catch (Exception cause) when (cause is SocketException or ArgumentException or IndexOutOfRangeException)
        {
            throw new EngineException("SERVICE_START_FAILED", "no free port on " + host + ": " + cause.Message, cause);
        }
    }

    private static Exception CallbackFailure(Exception cause, string what) =>
        cause is E2EException && ErrorSerializer.Classify(cause).Category != "test"
            ? cause
            : new ConfigurationException("INVALID_CONFIG", what + " threw: " + cause.Message, cause);

    // Upstream's `called`: an args or env function within what is left of the startup timeout, or null when the signal ended the wait.
    private static async Task<TResult?> Called<TResult>(
        Func<CancellationToken, Task<TResult>> call,
        string what,
        TimeSpan timeout,
        Stopwatch clock,
        CancellationToken signal
    )
        where TResult : class
    {
        var left = timeout - clock.Elapsed;

        // Task.Run: a function that blocks before its first await is still bounded.
        // The function's token is cancelled at the deadline too, so work it left does not stay pending.
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(signal);
        var token = deadline.Token;
        var cancelled = Task.CompletedTask;
        var running = Task.Run(
            async () =>
            {
                try
                {
                    return await call(token).ConfigureAwait(false);
                }
                catch (Exception cause) when (!signal.IsCancellationRequested)
                {
                    // Translated here, so a TimeoutException out of the wait below is the wait's own.
                    throw CallbackFailure(cause, what);
                }
            },
            CancellationToken.None
        );
        try
        {
            _ = running.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            return await running.WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero, signal).ConfigureAwait(false);
        }
        catch (Exception) when (signal.IsCancellationRequested)
        {
            return null;
        }
        catch (TimeoutException)
        {
            // Not awaited: a callback registered on the token may block or throw.
            cancelled = deadline.CancelAsync();
            throw new EngineException(
                "APP_UNREACHABLE",
                what
                    + " didn't return within "
                    + timeout.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)
                    + " ms"
            );
        }
        finally
        {
            // Disposed once the function and its cancellation are both over, so neither meets a disposed source.
            _ = Task.WhenAll(running, cancelled)
                .ContinueWith(
                    done =>
                    {
                        _ = done.Exception;
                        deadline.Dispose();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
        }
    }
}
