// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Cli.SessionTools;
using E2E.Internal;

namespace E2E.Cli.Session;

/// <summary>
/// Signal and unhandled-error hooks for a long-lived session host process (<c>e2e mcp</c> and the <c>e2e session</c>
/// daemon). Upstream's <c>session/process.ts</c> <c>guardSessionProcess</c>.
/// </summary>
internal sealed class SessionProcessGuard : IDisposable
{
    private readonly SessionOutput _output;
    private readonly string _prefix;
    private readonly Action<string> _onStop;
    private readonly PosixSignalRegistration _sigint;
    private readonly PosixSignalRegistration _sigterm;
    private readonly PosixSignalRegistration _sighup;
    private int _signalled;
    private volatile bool _crashed;

    public SessionProcessGuard(SessionOutput output, string prefix, Action<string> onStop)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(onStop);
        _output = output;
        _prefix = prefix;
        _onStop = onStop;
        _sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSignal);
        _sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);
        _sighup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, OnSignal);
        TaskScheduler.UnobservedTaskException += OnUnobserved;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
    }

    /// <summary>True when an error nobody caught ended the process; upstream's <c>crashed</c>.</summary>
    public bool Crashed => _crashed;

    private void OnSignal(PosixSignalContext context)
    {
        // The first signal closes every session. Another, while that teardown runs, exits at once, killing the app process
        // trees first: the default action would leave them running.
        context.Cancel = true;
        if (Interlocked.Exchange(ref _signalled, 1) == 0)
        {
            _onStop("signal received");
            return;
        }

        // A repeated SIGHUP is ignored: shells send it twice when a terminal closes.
        if (context.Signal == PosixSignal.SIGHUP)
        {
            return;
        }

        ManagedProcess.KillManagedProcessGroups();
        Environment.Exit(130);
    }

    // .NET would print an uncaught error straight to stderr past redaction and exit with apps still running. Log it redacted,
    // held like user output while a config loads, and shut down cleanly.
    private void OnUncaught(object? cause)
    {
        _crashed = true;
        ReportUncaught(_output, _prefix, cause, fatal: true);
        _onStop("uncaught error");
    }

    // A task nobody awaited (a cancelled engine call) is logged, redacted; it does not end the server.
    private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        args.SetObserved();
        ReportUncaught(_output, _prefix, args.Exception);
    }

    private void OnUnhandled(object sender, UnhandledExceptionEventArgs args) => OnUncaught(args.ExceptionObject);

    public void Dispose()
    {
        TaskScheduler.UnobservedTaskException -= OnUnobserved;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
        _sigint.Dispose();
        _sigterm.Dispose();
        _sighup.Dispose();
    }

    /// <summary>Logs an error nobody caught, redacted and held like what user code prints (upstream's <c>onUncaught</c>).</summary>
    public static void ReportUncaught(SessionOutput output, string prefix, object? cause, bool fatal = false)
    {
        ArgumentNullException.ThrowIfNull(output);
        var text = cause is AggregateException aggregate ? aggregate.Flatten().ToString() : cause?.ToString();
        var line = prefix + ": [error] uncaught: " + text;
        if (fatal)
        {
            output.ReportFatal(line);
        }
        else
        {
            output.Report(line);
        }
    }
}

/// <summary>What <see cref="SessionProcess.CreateProjectSessionHost"/> wires into a host.</summary>
internal sealed class ProjectSessionHostOptions
{
    public required string Cwd { get; init; }

    public required string Version { get; init; }

    public required SessionGateway Gateway { get; init; }

    public string? ConfigPath { get; init; }

    public string? DefaultTarget { get; init; }

    public bool Headed { get; init; }

    public int? MaxSessions { get; init; }

    public TimeSpan? Idle { get; init; }

    public TimeSpan? Ttl { get; init; }

    public SessionOutput? Output { get; init; }

    public SecretLedger? Secrets { get; init; }

    public Action<string, string> Log { get; init; } = static (_, _) => { };

    public Action? OnSessionEnd { get; init; }

    public Action? OnEmpty { get; init; }

    /// <summary>Test hook (.NET-only): builds the host from the wired options, so a test can stand in its open and close.</summary>
    public Func<SessionHostOptions, SessionHost>? CreateHost { get; init; }
}

/// <summary>Creates a <see cref="SessionHost"/> wired to a project directory, config loader, and engine loader (upstream's <c>createProjectSessionHost</c>).</summary>
internal static class SessionProcess
{
    public static SessionHost CreateProjectSessionHost(ProjectSessionHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var output = options.Output;
        var hostOptions = new SessionHostOptions
        {
            Gateway = options.Gateway,
            LocateConfig = configPath =>
                Config.LocateProjectConfig(options.Cwd, configPath ?? options.ConfigPath, options.Gateway),
            LoadConfig = path => Task.Run(() => E2EConfig.Load(path)),
            LoadEngineConfig = session =>
                Task.Run(() => Config.LoadEngineConfig(options.Cwd, options.ConfigPath, session, options.Gateway)),
            WithholdOutput = output is null ? static load => load() : load => output.WithholdDuringAsync(load),
            TrackWork = output is null ? null : output.TrackWork,
            Secrets = options.Secrets,
            Headed = options.Headed,
            MaxSessions = options.MaxSessions ?? SessionHost.SessionBounds.Default,
            Idle = options.Idle ?? SessionHost.SessionIdle,
            Ttl = options.Ttl ?? SessionHost.SessionTtl,
            DefaultTarget = options.DefaultTarget,
            Log = options.Log,
            OnSessionEnd = options.OnSessionEnd,
            OnEmpty = options.OnEmpty,
        };
        return options.CreateHost is { } createHost ? createHost(hostOptions) : new SessionHost(hostOptions);
    }
}
