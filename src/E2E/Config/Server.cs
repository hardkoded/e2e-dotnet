// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E;

/// <summary>The value a <see cref="Define.Server"/> service yields (upstream's <c>ServerValue</c>, <c>types/services.ts</c>).</summary>
/// <param name="Url">
/// <c>http://&lt;host&gt;:&lt;port&gt;</c>, with an IPv6 host in brackets. A host of <c>0.0.0.0</c> or <c>::</c> is written as <c>127.0.0.1</c> or <c>::1</c>.
/// </param>
/// <param name="Port">The port the server listens on.</param>
public sealed record ServerValue(string Url, int Port);

/// <summary>
/// What a server's <c>args</c> or <c>env</c> function receives (upstream's <c>ServerContext</c>, <c>types/services.ts</c>).
/// </summary>
/// <param name="Port">The port the server listens on.</param>
/// <param name="Services">The values of the services in its <see cref="ServerOptions.Needs"/>, keyed by name.</param>
public sealed record ServerContext(int Port, ServiceValues Services);

/// <summary>Builds a server's arguments, called once each time the server starts (the function form of upstream's <c>args</c>).</summary>
public delegate Task<IReadOnlyList<string>> ServerArgsFunction(
    ServerContext context,
    CancellationToken cancellationToken
);

/// <summary>Builds a server's variables, called once each time the server starts (the function form of upstream's <c>env</c>). A null value is dropped.</summary>
public delegate Task<IReadOnlyDictionary<string, string?>> ServerEnvFunction(
    ServerContext context,
    CancellationToken cancellationToken
);

/// <summary>
/// Options of <see cref="Define.Server"/> (upstream's <c>ServerOptions</c>, <c>types/services.ts</c>): a process the runner spawns, never through
/// a shell, and the URL it polls until the process is ready. Without <see cref="Port"/>, <see cref="ArgsFunction"/> or <see cref="EnvFunction"/>
/// has to pass the picked port to the process.
/// </summary>
public sealed class ServerOptions
{
    /// <summary>The program to start, resolved with <c>PATH</c>. Required.</summary>
    public required string Executable { get; init; }

    /// <summary>Its arguments, passed one by one and as written. Not with <see cref="ArgsFunction"/>.</summary>
    public IReadOnlyList<string>? Args { get; init; }

    /// <summary>
    /// Its arguments as a function of the port and the needed services. .NET-only name: upstream's <c>args</c> takes an array or a function, and
    /// C# has no union type.
    /// </summary>
    public ServerArgsFunction? ArgsFunction { get; init; }

    /// <summary>The working directory, relative to the project root. Unset, that directory.</summary>
    public string? Cwd { get; init; }

    /// <summary>Variables the process gets, on top of <see cref="InheritEnv"/>. Not with <see cref="EnvFunction"/>.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>The variables as a function of the port and the needed services. .NET-only name, as <see cref="ArgsFunction"/>.</summary>
    public ServerEnvFunction? EnvFunction { get; init; }

    /// <summary>Variable names, or prefixes ending in <c>*</c>, copied from <see cref="ServiceStartContext.Env"/>: the runner's environment.</summary>
    public IReadOnlyList<string>? InheritEnv { get; init; }

    /// <summary>A fixed port, 1 through 65535. Unset, each run picks a free one on <see cref="Host"/>.</summary>
    public int? Port { get; init; }

    /// <summary>The host or interface the server listens on; default <c>127.0.0.1</c>.</summary>
    public string Host { get; init; } = "127.0.0.1";

    /// <summary>The path polled on the server's URL until it answers 200 through 499; default <c>/</c>.</summary>
    public string ReadyPath { get; init; } = "/";

    /// <summary>How long the <c>args</c> and <c>env</c> functions get together, and then the readiness probe; 60 seconds each when unset.</summary>
    public TimeSpan? StartupTimeout { get; init; }

    /// <summary>How long the process has to stop before it is killed; 10 seconds when unset.</summary>
    public TimeSpan? ShutdownTimeout { get; init; }

    /// <summary>A file inside the project root that takes the output of the process, appended to.</summary>
    public string? Log { get; init; }

    /// <summary>Attach to a process that already answers instead of failing. Needs a fixed <see cref="Port"/>. Ignored in CI.</summary>
    public bool? ReuseExisting { get; init; }

    /// <summary>Whether every run starts the server; default <c>true</c>. See <see cref="Service.AutoStart"/>.</summary>
    public bool? AutoStart { get; init; }

    /// <summary>The services this server uses, keyed by their names in <c>services</c>. See <see cref="Service.Needs"/>.</summary>
    public IReadOnlyDictionary<string, Service>? Needs { get; init; }
}

public static partial class Define
{
    private static readonly TimeSpan ServiceMargin = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A service that spawns <see cref="ServerOptions.Executable"/> on a port, waits until its readiness URL answers 200 through 499, and yields a
    /// <see cref="ServerValue"/> (upstream's <c>server()</c>, <c>config/server.ts</c>). Without a port, each start picks a free one. The targets
    /// that hold the service share one server, and so do runs in one process that hold the same config, targets, and run environment. An unexpected exit is reported
    /// through
    /// <see cref="ServiceStartContext.Fail"/>.
    /// </summary>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c> for an option that is not valid.</exception>
    public static Service Server(ServerOptions options)
    {
        var spec = CheckServer(options);
        var startup = spec.StartupTimeout ?? RunServices.DefaultStartupTimeout;
        var shutdown = spec.ShutdownTimeout ?? RunServices.DefaultShutdownTimeout;
        return new Service(
            context => ServerProcess.RunServer(spec, context),
            Capped((startup.TotalMilliseconds * 2) + shutdown.TotalMilliseconds + ServiceMargin.TotalMilliseconds),
            Capped(shutdown.TotalMilliseconds + ServiceMargin.TotalMilliseconds),
            spec.AutoStart,
            spec.Needs
        );
    }

    private static TimeSpan Capped(double milliseconds) =>
        TimeSpan.FromMilliseconds(Math.Min(milliseconds, int.MaxValue));

    // Upstream's `checkServer`: the options once, copied, so a later change to the caller's lists does not reach the server.
    private static ServerOptions CheckServer(ServerOptions options)
    {
        const string label = "server()";
        if (options is null)
        {
            throw Invalid(
                label
                    + " needs an options object, like Define.Server(new ServerOptions { Executable = \"pnpm\", Args = [\"dev\"], Port = 3000 })"
            );
        }

        if (string.IsNullOrWhiteSpace(options.Executable))
        {
            throw Invalid(label + ".executable is required, like \"pnpm\"");
        }

        if (options.Args is not null && options.ArgsFunction is not null)
        {
            throw Invalid(label + " takes args or an args function, not both");
        }

        if (options.Env is not null && options.EnvFunction is not null)
        {
            throw Invalid(label + " takes env or an env function, not both");
        }

        var args = options.Args is null ? null : Command.CommandArgs(options.Args, label + ".args");
        var env = options.Env is null ? null : Command.EnvVariables(options.Env);
        var inherit = options
            .InheritEnv?.Select(
                (entry, index) =>
                    Command.InheritPattern(
                        entry,
                        label + ".inheritEnv[" + index.ToString(CultureInfo.InvariantCulture) + "]"
                    )
            )
            .ToList()
            .AsReadOnly();
        if (options.Port is { } port && port is < 1 or > 65_535)
        {
            var zero = port == 0 ? "; omit port to have each run pick a free one" : "";
            throw Invalid(
                label
                    + ".port must be an integer from 1 through 65535, got "
                    + port.ToString(CultureInfo.InvariantCulture)
                    + zero
            );
        }

        if (!IsHost(options.Host))
        {
            throw Invalid(
                label
                    + ".host must be a host name or IP address without a port, like '127.0.0.1', got "
                    + Quoted(options.Host)
            );
        }

        if (
            options.ReadyPath is null
            || !options.ReadyPath.StartsWith('/')
            || options.ReadyPath.StartsWith("//", StringComparison.Ordinal)
        )
        {
            throw Invalid(
                label + ".readyPath must be a path starting with a single /, got " + Quoted(options.ReadyPath)
            );
        }

        CheckTimer(options.StartupTimeout, label + ".startupTimeout");
        CheckTimer(options.ShutdownTimeout, label + ".shutdownTimeout");
        if (options.Log is not null && string.IsNullOrWhiteSpace(options.Log))
        {
            throw Invalid(label + ".log must be a non-empty path");
        }

        if (options.ReuseExisting == true && options.Port is null)
        {
            throw Invalid(
                label
                    + ".reuseExisting needs a fixed port: without one, each run picks a new port, where no process runs yet"
            );
        }

        if (options.Port is null && options.ArgsFunction is null && options.EnvFunction is null)
        {
            throw Invalid(
                label
                    + " without a fixed port picks a free one each run. Pass it to the process with an args or env function, like ArgsFunction = (context, _) => Task.FromResult<IReadOnlyList<string>>([\"dev\", \"--port\", context.Port.ToString()]), or set port"
            );
        }

        return new ServerOptions
        {
            Executable = options.Executable,
            Args = args,
            ArgsFunction = options.ArgsFunction,
            Cwd = options.Cwd,
            Env = env?.ToDictionary(entry => entry.Key, entry => (string?)entry.Value, StringComparer.Ordinal),
            EnvFunction = options.EnvFunction,
            InheritEnv = inherit,
            Port = options.Port,
            Host = options.Host,
            ReadyPath = options.ReadyPath,
            StartupTimeout = options.StartupTimeout,
            ShutdownTimeout = options.ShutdownTimeout,
            Log = options.Log,
            ReuseExisting = options.ReuseExisting,
            AutoStart = options.AutoStart,
            Needs = options.Needs?.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal),
        };
    }

    private static void CheckTimer(TimeSpan? value, string label)
    {
        if (value is not { } time)
        {
            return;
        }

        var shown = time.TotalMilliseconds.ToString(CultureInfo.InvariantCulture);
        if (time <= TimeSpan.Zero || time.Ticks % TimeSpan.TicksPerMillisecond != 0)
        {
            throw Invalid(label + " must be a positive safe integer of milliseconds, got " + shown);
        }

        if (time.TotalMilliseconds > int.MaxValue)
        {
            throw Invalid(
                label
                    + " must be at most "
                    + int.MaxValue.ToString(CultureInfo.InvariantCulture)
                    + " milliseconds, got "
                    + shown
            );
        }
    }

    private static bool IsHost(string? host)
    {
        if (host is null)
        {
            return false;
        }

        var bare = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;
        if (bare.Contains(':', StringComparison.Ordinal))
        {
            // IPAddress takes "[::1]:3000" too, so a bracket left after the pair is a port or junk.
            return !bare.Contains('[', StringComparison.Ordinal)
                && !bare.Contains(']', StringComparison.Ordinal)
                && IPAddress.TryParse(bare, out var six)
                && six.AddressFamily == AddressFamily.InterNetworkV6;
        }

        if (bare != host)
        {
            return false;
        }

        var labels = host.Split('.');
        if (NumericLabel().IsMatch(labels[^1]))
        {
            // IPAddress takes short forms such as "1.2" too, so the four parts are counted.
            return labels.Length == 4
                && IPAddress.TryParse(host, out var four)
                && four.AddressFamily == AddressFamily.InterNetwork
                && four.ToString() == host;
        }

        return host.Length <= 253 && labels.All(part => HostLabel().IsMatch(part));
    }

    private static string Quoted(string? value) => value is null ? "null" : JsonSerializer.Serialize(value);

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", message);

    [GeneratedRegex(@"\A(?:[0-9]+|0x[0-9a-f]*)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumericLabel();

    [GeneratedRegex(
        @"\A[a-z0-9_](?:[a-z0-9_-]{0,61}[a-z0-9_])?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex HostLabel();
}
