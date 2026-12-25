// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace E2E.Cli.Tests.CliSignals;

/// <summary>
/// Upstream's <c>describe('SignalLadder')</c> in <c>cli-signals.test.ts</c>. A real signal would reach the test process, so the ladder
/// listens to <see cref="FakeProcess"/>, which plays the part of <c>process.emit</c>, <c>isTTY</c>, and vitest's fake timers.
/// </summary>
public sealed class SignalLadderTests
{
    [Fact]
    public void Interrupts_on_the_first_signal_forces_on_the_second_exits_on_the_third()
    {
        var process = new FakeProcess();
        List<int> exits = [];
        using var ladder = process.Ladder();
        using var release = ladder.Arm(exits.Add);

        process.Emit(PosixSignal.SIGINT);
        Assert.True(ladder.InterruptSignal.IsCancellationRequested);
        Assert.False(ladder.ForceSignal.IsCancellationRequested);
        Assert.Empty(exits);

        process.Emit(PosixSignal.SIGTERM);
        Assert.True(ladder.ForceSignal.IsCancellationRequested);
        Assert.Empty(exits);

        process.Emit(PosixSignal.SIGINT);
        Assert.Equal([130], exits);
    }

    [Fact]
    public void Counts_one_Ctrl_C_delivered_twice_by_npm_as_one_interrupt_even_with_stdin_and_stdout_redirected_and_a_later_Ctrl_C_still_forces()
    {
        // Only stderr is a terminal.
        var process = new FakeProcess { InTerminal = true };
        List<int> exits = [];
        using var ladder = process.Ladder();
        using var release = ladder.Arm(exits.Add);

        process.Emit(PosixSignal.SIGINT);
        process.Emit(PosixSignal.SIGINT);
        Assert.True(ladder.InterruptSignal.IsCancellationRequested);
        Assert.False(ladder.ForceSignal.IsCancellationRequested);

        process.Advance(TimeSpan.FromMilliseconds(500));
        process.Emit(PosixSignal.SIGINT);
        Assert.True(ladder.ForceSignal.IsCancellationRequested);
        Assert.Empty(exits);
    }

    [Fact]
    public void Without_a_terminal_a_program_sending_signals_back_to_back_climbs_every_rung()
    {
        var process = new FakeProcess { InTerminal = false };
        List<int> exits = [];
        using var ladder = process.Ladder();
        using var release = ladder.Arm(exits.Add);

        process.Emit(PosixSignal.SIGINT);
        process.Emit(PosixSignal.SIGINT);
        Assert.True(ladder.ForceSignal.IsCancellationRequested);
        process.Emit(PosixSignal.SIGINT);
        Assert.Equal([130], exits);
    }

    [Fact]
    public void Interrupts_once_however_many_times_the_terminal_hangs_up_and_still_forces_on_a_later_Ctrl_C()
    {
        var process = new FakeProcess();
        List<int> exits = [];
        using var ladder = process.Ladder();
        using var release = ladder.Arm(exits.Add);

        for (var hangup = 0; hangup < 3; hangup += 1)
        {
            process.Emit(PosixSignal.SIGHUP);
        }

        Assert.True(ladder.InterruptSignal.IsCancellationRequested);
        Assert.False(ladder.ForceSignal.IsCancellationRequested);
        Assert.Empty(exits);

        process.Emit(PosixSignal.SIGINT);
        Assert.True(ladder.ForceSignal.IsCancellationRequested);
    }

    [Fact]
    public void Escalate_climbs_the_same_rungs_without_a_signal_for_a_Ctrl_C_delivered_as_a_keypress()
    {
        List<int> exits = [];
        using var ladder = new SignalLadder();

        ladder.Escalate(exits.Add);
        Assert.True(ladder.InterruptSignal.IsCancellationRequested);
        Assert.False(ladder.ForceSignal.IsCancellationRequested);
        ladder.Escalate(exits.Add);
        Assert.True(ladder.ForceSignal.IsCancellationRequested);
        Assert.Empty(exits);
        ladder.Escalate(exits.Add);
        Assert.Equal([130], exits);
    }

    [Fact]
    public void Release_removes_its_handlers()
    {
        var process = new FakeProcess();
        using var ladder = process.Ladder();
        var release = ladder.Arm(_ => { });
        Assert.Equal(1, process.ListenerCount(PosixSignal.SIGINT));
        release.Dispose();
        Assert.Equal(0, process.ListenerCount(PosixSignal.SIGINT));
    }

    private sealed class FakeProcess : TimeProvider
    {
        private readonly List<(PosixSignal Signal, Action Handler)> _listeners = [];
        private long _now;

        public bool InTerminal { get; init; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public SignalLadder Ladder() => new(Listen, () => InTerminal, this);

        public void Advance(TimeSpan by) => _now += by.Ticks;

        public int ListenerCount(PosixSignal signal) => _listeners.Count(listener => listener.Signal == signal);

        public void Emit(PosixSignal signal)
        {
            foreach (var listener in _listeners.Where(listener => listener.Signal == signal).ToArray())
            {
                listener.Handler();
            }
        }

        private Registration Listen(PosixSignal signal, Action handler)
        {
            var listener = (signal, handler);
            _listeners.Add(listener);
            return new Registration(() => _listeners.Remove(listener));
        }

        private sealed class Registration(Action remove) : IDisposable
        {
            public void Dispose() => remove();
        }
    }
}
