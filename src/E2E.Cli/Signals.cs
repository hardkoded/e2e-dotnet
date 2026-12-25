// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>
/// The Ctrl-C ladder of a command that owns the process (upstream's <c>SignalLadder</c> in <c>cli/signals.ts</c>): the first signal
/// cancels <see cref="InterruptSignal"/>, the second <see cref="ForceSignal"/>, and the third kills the app process trees and exits 130.
/// A closed terminal (<c>SIGHUP</c>) only interrupts, however often it arrives.
/// </summary>
internal sealed class SignalLadder : IDisposable
{
    // Upstream's `SAME_PRESS_MS`: npm and a shell can each deliver one Ctrl-C.
    private static readonly TimeSpan SamePress = TimeSpan.FromMilliseconds(50);

    private readonly CancellationTokenSource _graceful = new();
    private readonly CancellationTokenSource _forced = new();
    private readonly object _gate = new();
    private readonly Func<PosixSignal, Action, IDisposable> _listen;
    private readonly Func<bool> _inTerminal;
    private readonly TimeProvider _time;
    private int _rung;

    /// <summary>The parameters are test seams (.NET-only): upstream's tests emit signals on <c>process</c> and set its <c>isTTY</c>.</summary>
    public SignalLadder(
        Func<PosixSignal, Action, IDisposable>? listen = null,
        Func<bool>? inTerminal = null,
        TimeProvider? time = null
    )
    {
        _listen = listen ?? Listen;
        _inTerminal = inTerminal ?? InTerminal;
        _time = time ?? TimeProvider.System;
    }

    public CancellationToken InterruptSignal => _graceful.Token;

    public CancellationToken ForceSignal => _forced.Token;

    /// <summary>Climbs one rung: interrupt, then force, then kill the app process trees and call <paramref name="exit"/> with 130.</summary>
    public void Escalate(Action<int>? exit = null)
    {
        int rung;
        lock (_gate)
        {
            rung = ++_rung;
        }

        if (rung == 1)
        {
            Cancel(_graceful);
        }
        else if (rung == 2)
        {
            Cancel(_forced);
        }
        else
        {
            ManagedProcess.KillManagedProcessGroups();
            (exit ?? Environment.Exit)(130);
        }
    }

    /// <summary>Listens for <c>SIGINT</c>, <c>SIGTERM</c>, and <c>SIGHUP</c> until the result is disposed (upstream's <c>arm</c>).</summary>
    public IDisposable Arm(Action<int>? exit = null)
    {
        (PosixSignal Signal, long At)? last = null;
        Action Handler(PosixSignal signal) =>
            () =>
            {
                lock (_gate)
                {
                    var at = _time.GetTimestamp();
                    if (
                        _inTerminal()
                        && last is { } previous
                        && previous.Signal == signal
                        && _time.GetElapsedTime(previous.At, at) < SamePress
                    )
                    {
                        return;
                    }

                    last = (signal, at);
                }

                Escalate(exit);
            };

        return new Release([
            _listen(PosixSignal.SIGINT, Handler(PosixSignal.SIGINT)),
            _listen(PosixSignal.SIGTERM, Handler(PosixSignal.SIGTERM)),
            _listen(PosixSignal.SIGHUP, HangUp),
        ]);
    }

    public void Dispose()
    {
        _graceful.Dispose();
        _forced.Dispose();
    }

    // Disposing a registration does not wait for a handler already running, so a signal can arrive as the command finishes.
    private static void Cancel(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            return;
        }
    }

    private static PosixSignalRegistration Listen(PosixSignal signal, Action handler) =>
        PosixSignalRegistration.Create(signal, context =>
        {
            // The default action would end the process with its apps still running.
            context.Cancel = true;
            handler();
        });

    private static bool InTerminal() =>
        !Console.IsInputRedirected || !Console.IsOutputRedirected || !Console.IsErrorRedirected;

    private void HangUp()
    {
        lock (_gate)
        {
            _rung = Math.Max(_rung, 1);
        }

        Cancel(_graceful);
    }

    private sealed class Release(IDisposable[] registrations) : IDisposable
    {
        public void Dispose()
        {
            foreach (var registration in registrations)
            {
                registration.Dispose();
            }
        }
    }
}
