// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp;

/// <summary>What <see cref="HeldSession.Hold"/> starts a session from. Upstream's <c>HoldSpec</c>.</summary>
/// <param name="Launch">How the agent starts.</param>
/// <param name="Tools">The tools the session lists.</param>
/// <param name="Attempt">The attempt the session lives in: its end closes the session.</param>
/// <param name="Signal">Of the step or question that starts the session: its end stops a startup still in progress.</param>
/// <param name="OwnTool">Called when the agent ran a tool of its own.</param>
/// <param name="RegisterLogin">Has the run redact the login the agent keeps on disk; run once the agent's start settles, however it ends.</param>
internal sealed record HoldSpec(
    Func<CancellationToken, Task<AgentLaunch>> Launch,
    IReadOnlyList<ServedTool> Tools,
    ExecutorAttempt Attempt,
    CancellationToken Signal,
    Action<string> OwnTool,
    Action RegisterLogin
);

/// <summary>One agent session held for a test attempt, for its steps or for its judgments. Upstream's <c>HeldSession</c> (<c>held.ts</c>).</summary>
internal sealed class HeldSession
{
    private readonly Lock _gate = new();
    private readonly Task<AcpSession> _starting;
    private readonly Action _registerLogin;
    private AcpSession? _session;
    private bool _closed;
    private CancellationTokenRegistration _attemptEnd;

    private HeldSession(HoldSpec spec)
    {
        _registerLogin = spec.RegisterLogin;
        _starting = StartAsync(spec);
        _ = _starting.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

        // Serial members share one memory, each with its own attempt: a session closed with its attempt is not the next one's.
        var registration = spec.Attempt.CancellationToken.Register(Close);
        lock (_gate)
        {
            _attemptEnd = registration;
        }
    }

    /// <summary>Whether the session has had its rules, which only its first message carries.</summary>
    public bool Introduced { get; set; }

    /// <summary>Whether the session is closed, by <see cref="Close"/> or by the attempt's end.</summary>
    public bool Closed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>Starts a session that lives until it is closed or the attempt ends. Upstream's <c>holdSession</c>.</summary>
    public static HeldSession Hold(HoldSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return new HeldSession(spec);
    }

    /// <summary>Cancels the turn in flight. The task completes once the cancel has reached the agent and never faults.</summary>
    public Task Cancel() => _session?.Cancel() ?? Task.CompletedTask;

    /// <summary>Closes the agent: the next step or question starts a fresh one.</summary>
    public void Close()
    {
        AcpSession? session;
        CancellationTokenRegistration registration;
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            session = _session;
            registration = _attemptEnd;
        }

        registration.Dispose();
        session?.Close();
    }

    /// <summary>The session once it is up; a start that failed or outlived <paramref name="token"/> closes it. Upstream's <c>started</c>.</summary>
    /// <param name="token">Ends the wait.</param>
    /// <param name="redact">Covers the failure's text, which the agent's stderr may have put a key in.</param>
    public async Task<AcpSession> StartedAsync(CancellationToken token, Func<string, string> redact)
    {
        try
        {
            var started = await _starting.WaitAsync(token).ConfigureAwait(false);
            _registerLogin();
            return started;
        }
        catch (Exception error)
        {
            Close();
            _registerLogin();
            token.ThrowIfCancellationRequested();
            if (error is ConfigurationException)
            {
                throw;
            }

            throw new AgentException(
                "MODEL_PROVIDER_FAILED",
                $"The ACP agent did not start: {redact(error.Message)}",
                error
            );
        }
    }

    private async Task<AcpSession> StartAsync(HoldSpec spec)
    {
        // The step's end stops a startup still in progress; an open session lives until the attempt ends.
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(
            spec.Attempt.CancellationToken,
            spec.Signal
        );
        var how = await spec.Launch(startup.Token).ConfigureAwait(false);
        var started = await AcpSession.StartAsync(how, spec.Tools, startup.Token, spec.OwnTool).ConfigureAwait(false);
        lock (_gate)
        {
            _session = started;
            if (!_closed)
            {
                return started;
            }
        }

        started.Close();
        return started;
    }
}
