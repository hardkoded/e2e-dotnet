// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>How the text written in a flow passes (upstream's <c>Passing</c>, <c>run/process-output.ts</c>).</summary>
internal enum OutputPassing
{
    /// <summary>The runner's own user code, such as a test filter or a reporter handed any other event: redacted, and told to every sink.</summary>
    Captured,

    /// <summary>A reporter handed output (upstream's <c>redacted</c>): redacted, and told to viewers only, so it is never handed back to it.</summary>
    Redacted,

    /// <summary>A reporter's <c>reportFiles</c> and <c>onRunFinished</c>, once the run is over: redacted, and printed without an event, on stderr in a run that owns its streams.</summary>
    Finishing,

    /// <summary>A reporter printing its summary (upstream's <c>printed</c>): redacted, and printed without an event, on the stream it was written to.</summary>
    Printed,

    /// <summary>An interactive reporter showing the run, which prints what the runner already redacted.</summary>
    Written,
}

/// <summary>
/// The runner process's user output: what reporters and test filters print, redacted across writes and told as <c>output</c> events with no
/// target (upstream's <c>RunnerOutput</c>, <c>run/process-output.ts</c>). .NET-only: a test framework's process runs tests that do not use e2e
/// too, so only what runs in one of this class's scopes is the runner's, where upstream claims everything its own process writes. In such a
/// process the redacted text goes on to the framework's writer as well. Not ported: the config load's hold, since a JSON config prints nothing,
/// and the alternate screen.
/// </summary>
internal sealed class RunnerOutput : IDisposable
{
    private static readonly AsyncLocal<(RunnerOutput Output, OutputPassing Passing)?> Passings = new();
    private static readonly Lock ClaimsGate = new();

    // The claims still open, newest last.
    private static readonly List<RunnerOutput> Claims = [];

    private readonly Lock _gate = new();
    private readonly Func<Redactor> _secrets;
    private readonly Dictionary<
        (OutputPassing Passing, OutputStream Stream),
        (LedgeredStream Redacted, TextWriter To, bool Owned)
    > _streams = [];
    private readonly bool _claims;
    private bool _disposed;
    private bool _flushesAtExit;

    private RunnerOutput(Func<Redactor> secrets, bool ownsStreams, bool claims)
    {
        _secrets = secrets;
        OwnsStreams = ownsStreams;
        _claims = claims;
        if (claims)
        {
            lock (ClaimsGate)
            {
                Claims.Add(this);
            }
        }
    }

    /// <summary>The output of the process's run, while one is claimed (upstream's <c>routing().process</c>).</summary>
    public static RunnerOutput? Process
    {
        get
        {
            lock (ClaimsGate)
            {
                return Claims.Count == 0 ? null : Claims[^1];
            }
        }
    }

    /// <summary>The scope the calling flow is in, if any (upstream's <c>passings</c>).</summary>
    public static (RunnerOutput Output, OutputPassing Passing)? Current => Passings.Value;

    /// <summary>Whether the process is the run's own, as a command's is, so user output goes to the events and not to the terminal.</summary>
    public bool OwnsStreams { get; }

    /// <summary>
    /// Claims the process's output for a run whose configured secrets are <paramref name="secrets"/> (upstream's <c>claimProcessOutput</c>).
    /// Dispose it when the run ends.
    /// </summary>
    public static RunnerOutput ClaimProcessOutput(IReadOnlyList<Secret> secrets, bool ownsStreams)
    {
        var configured = Redactor.For(secrets);
        return new RunnerOutput(() => configured, ownsStreams, claims: true);
    }

    /// <summary>
    /// An output of one config's own, beside the process's claim: what a test filter prints is redacted with its secrets. .NET-only: upstream's
    /// process runs one config. Dispose it to release what is held; one a filter may still write to is left alone, so no part of a value goes
    /// out on its own.
    /// </summary>
    public static RunnerOutput For(IReadOnlyList<Secret> secrets, bool ownsStreams)
    {
        var configured = Redactor.For(secrets);
        return new RunnerOutput(() => configured, ownsStreams, claims: false);
    }

    /// <summary>A line of the runner's own with the claim's secrets out, as upstream's claimed stderr writes it.</summary>
    public string Redact(string text) => _secrets().Redact(text);

    /// <summary>Puts the flow in a scope of <paramref name="passing"/> until the result is disposed (upstream's <c>passingAs</c>).</summary>
    public IDisposable PassingAs(OutputPassing passing)
    {
        var scope = new Scope(Passings.Value);
        Passings.Value = (this, passing);
        return scope;
    }

    /// <summary>
    /// One write of user code, redacted: the tail a later write could complete into a value waits for it, or for <see cref="Release"/>.
    /// <paramref name="to"/> is the writer under the capture, and <paramref name="owned"/> says whether the writing flow's run owns its streams.
    /// </summary>
    public void Write(OutputPassing passing, OutputStream stream, string text, TextWriter to, bool owned)
    {
        owned |= OwnsStreams;
        lock (_gate)
        {
            var held = _streams.TryGetValue((passing, stream), out var known)
                ? known.Redacted
                : new LedgeredStream(_secrets);
            _streams[(passing, stream)] = (held, to, owned);
            Emit(passing, stream, held.Push(text), to, owned, Over);
            if (_disposed && !_flushesAtExit)
            {
                // Work left behind still writes: a tail held for a later write goes out as the process exits (upstream's `end`). Only an
                // output written to this late is kept until then.
                _flushesAtExit = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Release();
            }
        }
    }

    /// <summary>Releases what is held for a later write, redacted (upstream's <c>release</c>).</summary>
    public void Release()
    {
        lock (_gate)
        {
            foreach (var ((passing, stream), (redacted, to, owned)) in _streams)
            {
                Emit(passing, stream, redacted.Flush(), to, owned, Over);
            }
        }
    }

    // The run this claim was for has ended.
    private bool Over => _claims && _disposed;

    /// <summary>
    /// Ends the claim. Work the run left behind, such as a reporter's timer, stays in its scope, so what it writes later is still redacted, as
    /// upstream's process keeps its output claimed, but is told to no reporter.
    /// </summary>
    public void Dispose()
    {
        try
        {
            // One hold, so a write lands either before the release, which flushes its tail, or after the flag, which keeps it until exit.
            lock (_gate)
            {
                try
                {
                    Release();
                }
                finally
                {
                    _disposed = true;
                }
            }
        }
        finally
        {
            lock (ClaimsGate)
            {
                Claims.Remove(this);
            }
        }
    }

    // `over`: no reporter is told any more, so a run that owns its streams prints what it would have told.
    private static void Emit(
        OutputPassing passing,
        OutputStream stream,
        string text,
        TextWriter to,
        bool owned,
        bool over
    )
    {
        if (text.Length == 0)
        {
            return;
        }

        if (!over && passing is not (OutputPassing.Finishing or OutputPassing.Printed))
        {
            // Delivered outside this scope, so what a sink prints of it is not the runner's in turn.
            var scope = Passings.Value;
            Passings.Value = null;
            try
            {
                RunEvents.Post(new OutputEvent(null, null, stream, text), viewers: passing == OutputPassing.Redacted);
            }
            finally
            {
                Passings.Value = scope;
            }
        }

        // Upstream's `leaveStdout`: during a run stdout holds only what a reporter prints there, from `onSummary`.
        var toStderr = owned && passing != OutputPassing.Printed && (over || passing == OutputPassing.Finishing);
        try
        {
            if (!owned || passing == OutputPassing.Printed)
            {
                OutputCapture.Print(to, text);
            }
            else if (toStderr)
            {
                OutputCapture.Error.Write(text);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // .NET-only: a framework closes a test's writer when the test ends, so text held for it goes to stderr, redacted like the rest.
            PrintFallback(text, alreadyStderr: toStderr);
        }
    }

    private static void PrintFallback(string text, bool alreadyStderr)
    {
        try
        {
            if (!alreadyStderr)
            {
                OutputCapture.Error.Write(text);
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            System.Diagnostics.Trace.TraceWarning("e2e: stderr is closed: " + ex.Message);
        }

        // The text has nowhere to go; the other held streams still do.
        System.Diagnostics.Trace.TraceWarning("e2e: dropped held reporter output");
    }

    private sealed class Scope((RunnerOutput Output, OutputPassing Passing)? previous) : IDisposable
    {
        public void Dispose() => Passings.Value = previous;
    }
}
