// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// The run events of one session (.NET-only: upstream's runner emits them for the pairs it dispatches; a .NET test run has no runner, so each
/// session, which is one attempt of a test, reports its own start, its steps, and its end to the process's events, see <see cref="RunEvents"/>).
/// A test that retries emits <c>test-started</c> and <c>test-finished</c> once per attempt; the later result holds every attempt so far. The
/// session knows which repeat of a repeated test it is (upstream's <c>pair.repeat</c>); the port has no test declaration order, so
/// <c>DeclarationIndex</c> is 0 where a session names its own test.
/// </summary>
internal sealed class SessionEvents
{
    private const string UnknownFile = "unknown";

    private readonly string _file;
    private readonly string _testId;
    private readonly string _title;
    private readonly string _agent;
    private readonly string _target;
    private readonly string? _serialId;
    private readonly int _attemptIndex;
    private readonly int _repeat;
    private readonly TestIdentity? _identity;
    private readonly string? _groupAttemptId;
    private readonly bool _testLifecycle;

    private SessionEvents(
        string file,
        string title,
        string agent,
        string target,
        string? serialId,
        string? method,
        int attemptIndex,
        int repeat,
        TestIdentity? identity,
        string? groupAttemptId,
        bool testLifecycle
    )
    {
        _groupAttemptId = groupAttemptId;
        _testLifecycle = testLifecycle;
        _identity = identity;
        _attemptIndex = attemptIndex;
        _repeat = repeat;
        _serialId = serialId;
        _file = file;
        _title = title;
        _agent = agent;
        _target = target;
        // A serial member is reported under its method, as the group's report names it.
        _testId = identity?.Id ?? Ids.TestId(file, [serialId is null ? title : method ?? title]);
        Output = new AttemptOutput(target, new OutputPair(_testId, agent, repeat));
    }

    /// <summary>What the attempt writes to the console, told as <c>output</c>.</summary>
    public AttemptOutput Output { get; }

    /// <summary>The events of the session <paramref name="options"/> starts on <paramref name="target"/>; null for a session that does not emit them.</summary>
    public static SessionEvents? For(E2ESessionOptions options, string target) =>
        options.EmitRunEvents
            ? new SessionEvents(
                string.IsNullOrEmpty(options.TestFile) ? UnknownFile : options.TestFile,
                options.TestTitle,
                options.Agent ?? "default",
                target,
                options.EventIdentity is not null ? options.EventSerialId
                    : options.SerialGroup
                        ? AttemptReport.SerialIdOf(
                            string.IsNullOrEmpty(options.TestFile) ? UnknownFile : options.TestFile,
                            options.SerialTypeArguments
                        )
                    : null,
                options.TestMethod,
                options.Attempt - 1,
                options.Repeat,
                options.EventIdentity,
                options.Shared?.AttemptId,
                options.EmitsTestLifecycle
            )
            : null;

    /// <summary>The attempt began executing (<c>test-started</c>, and <c>attempt-started</c> when the test is not a serial group's).</summary>
    public void Started()
    {
        if (_testLifecycle)
        {
            Emit(new TestStartedEvent(_testId, _agent, _repeat, _title, _file, _serialId, _target));
        }

        // A serial group's members report through the group, not through attempts of their own.
        if (_serialId is null)
        {
            Emit(new AttemptStartedEvent(_testId, _agent, _repeat, _target, _attemptIndex));
        }
    }

    /// <summary>A later member of the serial group began executing on the shared session (<c>test-started</c> with the group's id, so the list reporter holds only this member).</summary>
    public void MemberStarted(string title, string? method)
    {
        var testId = Ids.TestId(_file, [method ?? title]);
        // An unfinished line leaves with the member that wrote it.
        Output.HandOver(new OutputPair(testId, _agent, _repeat));
        Emit(new TestStartedEvent(testId, _agent, _repeat, title, _file, _serialId, _target));
    }

    /// <summary>Feeds each step's progress to the events (<c>step</c>), then to <paramref name="inner"/>, the progress the session's own caller listens to.</summary>
    public Action<StepProgress>? Progress(Action<StepProgress>? inner) =>
        progress =>
        {
            inner?.Invoke(progress);
            if (RunEvents.HasSubscribers)
            {
                // A serial member's steps are told under the group's attempt, as the group's record lists them.
                var told =
                    _groupAttemptId is { } attemptId && progress.Identity is { } identity
                        ? progress with
                        {
                            Identity = identity with { AttemptId = attemptId },
                        }
                        : progress;
                Emit(() => EventWire.Step(told, _testId, _agent, _target, _repeat));
            }
        };

    /// <summary>
    /// The attempt ended (<c>test-finished</c>): <paramref name="result"/> is the test's result with every attempt so far, as <see cref="ReportFile"/> was given it, and
    /// <paramref name="resultsRoot"/> is the directory its artifact paths start at.
    /// </summary>
    public void Finished(
        ReportResult result,
        string resultsRoot,
        Func<string, string> redact,
        TestIdentity? identity = null
    )
    {
        Output.Flush();
        // A serial member a run registered is told by the run, after its group.
        if (!RunEvents.HasSubscribers || (_identity is not null && _serialId is not null))
        {
            return;
        }

        Emit(() =>
        {
            var finished = EventWire.Result(
                result,
                identity ?? _identity ?? new TestIdentity([_title], _testId, _file, 0),
                resultsRoot,
                redact
            );
            // The attempt that just ended is the result's last, told before the test, which carries every attempt in full.
            if (_serialId is null && finished.Attempts.Count > 0)
            {
                RunEvents.Emit(
                    new AttemptFinishedEvent(
                        _testId,
                        _agent,
                        _repeat,
                        _target,
                        RunEventAttempt.Of(finished.Attempts[^1])
                    )
                );
            }

            return _testLifecycle ? new TestFinishedEvent(finished) : null;
        });
    }

    /// <summary>A serial group ended (<c>serial-group</c>): told before its members' <c>test-finished</c>, which carry no attempts of their own.</summary>
    public void SerialGroup(ReportSerialGroup group, string resultsRoot, Func<string, string> redact)
    {
        if (!RunEvents.HasSubscribers)
        {
            return;
        }

        Emit(() => EventWire.Group(group, resultsRoot, redact));
    }

    /// <summary>Emits what <paramref name="build"/> builds; nothing for a null build. A producer that cannot build its fact must not fail the test it reports: the events are a courtesy, as the report is.</summary>
    internal static void Emit(Func<RunEventFact?> build)
    {
        try
        {
            if (build() is { } fact)
            {
                RunEvents.Emit(fact);
            }
        }
#pragma warning disable CA1031 // Events are a courtesy: whatever fails in building one must not fail a test that passed.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            E2E.OutputCapture.Error.WriteLine("[e2e] could not emit a run event: " + ex.Message);
        }
    }

    private static void Emit(RunEventFact fact) => RunEvents.Emit(fact);
}
