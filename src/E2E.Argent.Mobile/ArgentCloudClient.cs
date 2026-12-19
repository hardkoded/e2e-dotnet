// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Argent.Mobile;

/// <summary>One <c>argent-cloud</c> session: its own daemon, login and machine, named by <c>ARGENT_CLOUD_SESSION</c> (upstream's <c>CloudSession</c>).</summary>
/// <param name="Bin">The <c>argent-cloud</c> executable.</param>
/// <param name="Env">Environment every <c>argent-cloud</c> call of this session runs with.</param>
internal sealed record CloudSession(string Bin, IReadOnlyDictionary<string, string?> Env);

/// <summary>A simulator of a leased machine, as <c>simctl list</c> reports it (upstream's <c>Simulator</c>).</summary>
internal sealed record Simulator(string Udid, string Name, string State, string Runtime);

/// <summary>What a failed <c>reverse start</c> means (upstream's <c>'retry' | 'done' | 'fatal'</c>).</summary>
internal enum ReverseVerdict
{
    Retry,
    Done,
    Fatal,
}

/// <summary>
/// The calls to <c>argent-cloud</c>, Argent Cloud's client (upstream's <c>cloud.ts</c>). C# has no free functions, so they are static
/// members of this holder (.NET-only name). <c>argentCloud</c> is <see cref="CallAsync"/>.
/// </summary>
internal static partial class ArgentCloudClient
{
    /// <summary>What one call may print before it is stopped.</summary>
    private const int MaxOutput = 64 * 1024 * 1024;

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    /// <summary>Runs <c>argent-cloud</c> with <paramref name="args"/> in the session and returns what it printed; its stderr, with the API key removed, is in the error.</summary>
    public static async Task<string> CallAsync(
        CloudSession session,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken = default,
        TimeSpan? timeout = null
    )
    {
        try
        {
            return await RunAsync(session.Bin, args, session.Env, cancellationToken, timeout ?? DefaultTimeout)
                .ConfigureAwait(false);
        }
        catch (CloudRunException cause)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var detail = Redact(
                cause.Stderr.Trim() is { Length: > 0 } stderr ? stderr : cause.Message,
                session.Env.GetValueOrDefault("ARGENT_CLOUD_API_KEY")
            );

            // The cause keeps no stderr: as printed, it holds the API key if the client echoed it.
            throw new InvalidOperationException(
                $"argent-cloud {args[0]} failed{(detail.Length == 0 ? "" : $": {detail}")}",
                new CloudRunException(cause.Message, "")
            );
        }
    }

    private static string Redact(string text, string? secret) =>
        string.IsNullOrEmpty(secret) ? text : text.Replace(secret, "[ARGENT_CLOUD_API_KEY]", StringComparison.Ordinal);

    /// <summary>
    /// Runs the client and returns its stdout; fails with its stderr when it fails. Stopped by <paramref name="cancellationToken"/>,
    /// <paramref name="timeout"/> or too much output, it gets SIGTERM, then SIGKILL 5 s later, and the call settles only once it has
    /// exited, so nothing it still does overlaps the next call.
    /// </summary>
    private static async Task<string> RunAsync(
        string bin,
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?> env,
        CancellationToken cancellationToken,
        TimeSpan timeout
    )
    {
        var start = new ProcessStartInfo(bin)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var (key, value) in env)
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new CloudRunException("could not start the process", "");
        }
        catch (System.ComponentModel.Win32Exception cause)
        {
            // An argent-cloud that cannot be started (not found, not executable) prints nothing; its cause is in the message.
            throw new CloudRunException(cause.Message, "");
        }

        using (process)
        {
            process.StandardInput.Close();
            var failure = (CloudRunException?)null;
            using var finished = new CancellationTokenSource();
            var overflowed = false;
            void Stop(string reason)
            {
                if (Interlocked.CompareExchange(ref failure, new CloudRunException(reason, ""), null) is not null)
                {
                    return;
                }

                Posix.Kill(process.Id, Posix.Sigterm);
                _ = EscalateAsync(process, finished.Token);
            }

            var stdout = new Capped(() =>
            {
                overflowed = true;
                Stop($"printed more than {MaxOutput / 1024 / 1024} MiB");
            });
            var stderr = new Capped(() =>
            {
                overflowed = true;
                Stop($"printed more than {MaxOutput / 1024 / 1024} MiB");
            });
            var kept = 0L;
            var reading = Task.WhenAll(
                stdout.ReadAsync(
                    process.StandardOutput.BaseStream,
                    () => Interlocked.Read(ref kept),
                    count => Interlocked.Add(ref kept, count)
                ),
                stderr.ReadAsync(
                    process.StandardError.BaseStream,
                    () => Interlocked.Read(ref kept),
                    count => Interlocked.Add(ref kept, count)
                )
            );
            using var expiry = new CancellationTokenSource(timeout);
            using var stopOnTimeout = expiry.Token.Register(() =>
                Stop($"timed out after {timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s")
            );
            using var stopOnCancel = cancellationToken.Register(() => Stop("stopped"));
            try
            {
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                await reading.ConfigureAwait(false);
            }
            finally
            {
                await finished.CancelAsync().ConfigureAwait(false);
            }

            if (failure is null && process.ExitCode == 0)
            {
                return stdout.Text();
            }

            // Cut short, stderr could end inside the key, which redaction would then miss: the error says why instead.
            throw failure is null
                ? new CloudRunException(
                    $"exited with {process.ExitCode.ToString(CultureInfo.InvariantCulture)}",
                    stderr.Text()
                )
                : new CloudRunException(failure.Message, overflowed ? "" : stderr.Text());
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private static async Task EscalateAsync(Process process, CancellationToken finished)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), finished).ConfigureAwait(false);
            Posix.Kill(process.Id, Posix.Sigkill);
        }
        catch (OperationCanceledException)
        {
            // It exited.
            System.Diagnostics.Debug.WriteLine("ignored");
        }
    }

    /// <summary>One pipe's output, kept up to the call's limit. Past it the pipe is still read, so the client is not blocked on it, but nothing is kept.</summary>
    private sealed class Capped(Action overflow)
    {
        private readonly MemoryStream _kept = new();

        public async Task ReadAsync(Stream pipe, Func<long> total, Func<int, long> add)
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await pipe.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                if (total() + read > MaxOutput)
                {
                    overflow();
                    continue;
                }

                add(read);
                _kept.Write(buffer, 0, read);
            }
        }

        public string Text() => Encoding.UTF8.GetString(_kept.GetBuffer(), 0, (int)_kept.Length);
    }

    /// <summary>The failure of one client run, before it is named after the call. Its stderr is kept apart, to be redacted.</summary>
    internal sealed class CloudRunException(string message, string stderr) : Exception(message)
    {
        public string Stderr { get; } = stderr;
    }

    /// <summary>Logs the session in. Its daemon starts with it (upstream's <c>login</c>).</summary>
    public static async Task LoginAsync(CloudSession session, CancellationToken cancellationToken)
    {
        // The API key travels in ARGENT_CLOUD_API_KEY, not in argv where `ps` would show it.
        await CallAsync(session, ["login"], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Waits up to <paramref name="timeoutSeconds"/> for a machine. Returns the machine's name (upstream's <c>acquire</c>).</summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    public static async Task<string> AcquireAsync(
        CloudSession session,
        int timeoutSeconds,
        CancellationToken cancellationToken
    )
    {
        var output = await CallAsync(
                session,
                ["acquire", "--timeout", timeoutSeconds.ToString(CultureInfo.InvariantCulture), "--json"],
                cancellationToken,
                TimeSpan.FromSeconds(timeoutSeconds + 60)
            )
            .ConfigureAwait(false);
        try
        {
            using var lease = JsonDocument.Parse(output);
            if (
                lease.RootElement.ValueKind == JsonValueKind.Object
                && lease.RootElement.TryGetProperty("machine_id", out var machine)
                && machine.ValueKind == JsonValueKind.String
            )
            {
                return machine.GetString()!;
            }
        }
        catch (JsonException)
        {
            // Named below without it.
            System.Diagnostics.Debug.WriteLine("ignored");
        }

        return "a machine";
    }

    /// <summary>Releases the session's machine, and makes an <c>acquire</c> still waiting for one fail (upstream's <c>logout</c>).</summary>
    public static async Task LogoutAsync(CloudSession session, CancellationToken cancellationToken)
    {
        await CallAsync(session, ["logout"], cancellationToken, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
    }

    /// <summary>Stops the session's daemon, which <c>logout</c> leaves running, and removes its socket (upstream's <c>stopSession</c>).</summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    public static async Task StopSessionAsync(CloudSession session)
    {
        try
        {
            await CallAsync(session, ["daemon", "stop"], CancellationToken.None, TimeSpan.FromSeconds(10))
                .ConfigureAwait(false);
        }
        finally
        {
            // argent-cloud leaves the stopped daemon's socket behind; one per lease piles up in HOME (else /tmp, as argent-cloud does).
            var home = session.Env.GetValueOrDefault("HOME");
            try
            {
                File.Delete(
                    Path.Combine(
                        string.IsNullOrEmpty(home) ? "/tmp" : home,
                        $".sim-remote-daemon-{session.Env.GetValueOrDefault("ARGENT_CLOUD_SESSION")}.sock"
                    )
                );
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // Not ours to remove, or gone.
                System.Diagnostics.Debug.WriteLine(cause.Message);
            }
        }
    }

    /// <summary>The iOS simulators the machine lists as available (upstream's <c>simulators</c>).</summary>
    public static async Task<IReadOnlyList<Simulator>> SimulatorsAsync(
        CloudSession session,
        CancellationToken cancellationToken
    )
    {
        var output = await CallAsync(session, ["simctl", "list", "devices", "available", "-j"], cancellationToken)
            .ConfigureAwait(false);
        using var list = JsonDocument.Parse(output);
        var result = new List<Simulator>();
        if (
            list.RootElement.ValueKind != JsonValueKind.Object
            || !list.RootElement.TryGetProperty("devices", out var runtimes)
            || runtimes.ValueKind != JsonValueKind.Object
        )
        {
            return result;
        }

        foreach (var runtime in runtimes.EnumerateObject())
        {
            if (
                !runtime.Name.Contains("SimRuntime.iOS", StringComparison.Ordinal)
                || runtime.Value.ValueKind != JsonValueKind.Array
            )
            {
                continue;
            }

            foreach (var device in runtime.Value.EnumerateArray())
            {
                if (
                    device.ValueKind == JsonValueKind.Object
                    && Text(device, "udid") is { } udid
                    && Text(device, "name") is { } name
                    && Text(device, "state") is { } state
                )
                {
                    result.Add(new Simulator(udid, name, state, runtime.Name));
                }
            }
        }

        return result;
    }

    private static string? Text(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// The simulator to lease: the one named <paramref name="name"/>, else a booted iPhone, else the first iPhone, newest runtime first.
    /// An iPhone of a runtime made for a single device (<c>iOS-27-2-iPhone19-4</c>, a preview device) is taken only when there is no
    /// other (upstream's <c>pickSimulator</c>).
    /// </summary>
    public static Simulator? PickSimulator(IReadOnlyList<Simulator> available, string? name)
    {
        var newestFirst = available.OrderByDescending(static device => RuntimeVersion(device.Runtime)).ToList();
        if (name is not null)
        {
            return newestFirst.Find(device => device.Name == name);
        }

        var phones = newestFirst
            .Where(static device => device.Name.StartsWith("iPhone", StringComparison.Ordinal))
            .ToList();
        static Simulator? Pick(List<Simulator> from) =>
            from.Find(static device => device.State == "Booted") ?? from.FirstOrDefault();
        return Pick(phones.Where(static device => GeneralRuntime().IsMatch(device.Runtime)).ToList()) ?? Pick(phones);
    }

    private static int RuntimeVersion(string runtime)
    {
        var match = RuntimeNumber().Match(runtime);
        return match.Success
            ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 1000)
                + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
            : 0;
    }

    /// <summary>Boots the simulator and waits for it (upstream's <c>boot</c>).</summary>
    public static async Task BootAsync(CloudSession session, string udid, CancellationToken cancellationToken)
    {
        await CallAsync(session, ["simctl", "bootstatus", udid, "-b"], cancellationToken, TimeSpan.FromMinutes(5))
            .ConfigureAwait(false);
    }

    /// <summary>Writes argent-cloud's own shims into <paramref name="directory"/>: its xcrun forwards simctl (upstream's <c>installShims</c>).</summary>
    public static async Task InstallShimsAsync(
        CloudSession session,
        string directory,
        CancellationToken cancellationToken
    )
    {
        await CallAsync(session, ["install-shims", "--dir", directory, "--shell", "posix"], cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Opens <c>argent-cloud reverse</c> so the simulator reaches <paramref name="port"/> on this machine, such as a dev server (upstream's <c>reverse</c>).</summary>
    public static async Task ReverseAsync(
        CloudSession session,
        string udid,
        int port,
        CancellationToken cancellationToken
    )
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await CallAsync(
                        session,
                        ["reverse", "start", udid, port.ToString(CultureInfo.InvariantCulture)],
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return;
            }
            catch (InvalidOperationException error)
            {
                var verdict = ReverseFailure(error.Message);
                if (verdict == ReverseVerdict.Done)
                {
                    return;
                }

                if (verdict == ReverseVerdict.Fatal || attempt == 4)
                {
                    throw;
                }

                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// What a failed <c>reverse start</c> means: the port forwarder sometimes answers 5xx right after a machine boots, which passes on
    /// retry, and a retry after a late success finds the tunnel up (upstream's <c>reverseFailure</c>).
    /// </summary>
    public static ReverseVerdict ReverseFailure(string message)
    {
        if (TunnelActive().IsMatch(message))
        {
            return ReverseVerdict.Done;
        }

        return GatewayError().IsMatch(message) ? ReverseVerdict.Retry : ReverseVerdict.Fatal;
    }

    [GeneratedRegex(@"iOS-(\d+)-(\d+)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RuntimeNumber();

    [GeneratedRegex(@"iOS-\d+-\d+\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex GeneralRuntime();

    [GeneratedRegex("tunnel already active", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TunnelActive();

    [GeneratedRegex(@"HTTP 5\d\d|Gateway Timeout", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex GatewayError();
}
