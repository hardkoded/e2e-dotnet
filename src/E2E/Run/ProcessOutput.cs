// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Immutable;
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

    /// <summary>The reporter that prints the run's document (upstream's <c>document</c>): printed as it is, so it is the only thing there.</summary>
    Document,
}

/// <summary>
/// Where runner output goes instead of the terminal while a run hands it to its reporters (upstream's <c>OutputView</c>,
/// <c>run/process-output.ts</c>).
/// </summary>
internal interface IOutputView
{
    /// <summary>Prints redacted text from <paramref name="stream"/>.</summary>
    void Show(OutputStream stream, string text);

    /// <summary>Prints redacted text a reporter wrote while it was handed output, which must not be handed back to it.</summary>
    void ShowHanded(OutputStream stream, string text);

    /// <summary>Prints what <see cref="Show"/> left unfinished; nothing more follows.</summary>
    void End();
}

/// <summary>
/// The runner process's user output: what reporters and test filters print, redacted across writes and told as <c>output</c> events with no
/// target (upstream's <c>RunnerOutput</c>, <c>run/process-output.ts</c>). .NET-only: a test framework's process runs tests that do not use e2e
/// too, so only what runs in one of this class's scopes is the runner's, where upstream claims everything its own process writes. In such a
/// process the redacted text goes on to the framework's writer as well. The terminal is two <see cref="TextWriter"/>s, upstream's
/// <c>TerminalWrite</c> per stream. Not ported: the config load's hold, since a JSON config prints nothing, and the alternate screen.
/// </summary>
internal sealed class RunnerOutput : IDisposable
{
    // How each output passes in this flow, and the one whose scope is innermost (upstream's `passings`).
    private static readonly AsyncLocal<PassingScopes?> Passings = new();
    private static readonly Lock ClaimsGate = new();

    // The claims still open, newest last.
    private static readonly List<RunnerOutput> Claims = [];

    private readonly Lock _gate = new();
    private readonly Func<Redactor> _secrets;
    private readonly Dictionary<
        (OutputPassing Passing, OutputStream Stream),
        (LedgeredStream Redacted, TextWriter? Under, bool Owned)
    > _streams = [];
    private readonly TextWriter? _stdout;
    private readonly TextWriter? _stderr;
    private readonly bool _claims;
    private IOutputView? _view;
    private bool _disposed;
    private bool _flushesAtExit;

    /// <summary>
    /// An output over a terminal of <paramref name="stdout"/> and <paramref name="stderr"/> that redacts with what <paramref name="ledger"/>
    /// holds (upstream's <c>new RunnerOutput(terminal, ledger)</c>). It claims nothing.
    /// </summary>
    public RunnerOutput(TextWriter stdout, TextWriter stderr, SecretLedger ledger)
        : this(() => ledger.Current, ownsStreams: false, claims: false)
    {
        (_stdout, _stderr) = (stdout, stderr);
    }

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

    /// <summary>The innermost scope the calling flow is in, if any: what a console write there belongs to.</summary>
    public static (RunnerOutput Output, OutputPassing Passing)? Current =>
        Passings.Value is { } scopes ? (scopes.Innermost, scopes.Of[scopes.Innermost]) : null;

    /// <summary>Whether the process is the run's own, as a command's is, so user output goes to the events and not to the terminal.</summary>
    public bool OwnsStreams { get; }

    /// <summary>
    /// Claims the process's output for a run whose configured secrets are <paramref name="secrets"/> (upstream's <c>claimProcessOutput</c>).
    /// Dispose it when the run ends.
    /// </summary>
    public static RunnerOutput ClaimProcessOutput(IReadOnlyList<Secret> secrets, bool ownsStreams)
    {
        var configured = Redactor.For(secrets);
        var output = new RunnerOutput(() => configured, ownsStreams, claims: true);
        output.ShowThrough(RunEventsView.Instance);
        return output;
    }

    /// <summary>
    /// An output of one config's own, beside the process's claim: what a test filter prints is redacted with its secrets. .NET-only: upstream's
    /// process runs one config. Dispose it to release what is held; one a filter may still write to is left alone, so no part of a value goes
    /// out on its own.
    /// </summary>
    public static RunnerOutput For(IReadOnlyList<Secret> secrets, bool ownsStreams)
    {
        var configured = Redactor.For(secrets);
        var output = new RunnerOutput(() => configured, ownsStreams, claims: false);
        output.ShowThrough(RunEventsView.Instance);
        return output;
    }

    /// <summary>A line of the runner's own with the claim's secrets out, as upstream's claimed stderr writes it.</summary>
    public string Redact(string text) => _secrets().Redact(text);

    /// <summary>
    /// Puts the flow in a scope of <paramref name="passing"/> for this output until the result is disposed (upstream's <c>passingAs</c>, behind
    /// <c>passThrough</c>, <c>asWritten</c>, <c>asPrinted</c>, <c>asDocument</c>, and <c>captured</c>).
    /// </summary>
    public IDisposable PassingAs(OutputPassing passing)
    {
        var previous = Passings.Value;
        var of = previous?.Of ?? ImmutableDictionary<RunnerOutput, OutputPassing>.Empty;
        Passings.Value = new PassingScopes(this, of.SetItem(this, passing));
        return new Scope(previous);
    }

    /// <summary>
    /// Passes what is printed to <paramref name="view"/> from now on, or to the terminal again when null. What the previous view was given is
    /// released to it first, unfinished lines included, and that view ended (upstream's <c>showThrough</c>).
    /// </summary>
    public void ShowThrough(IOutputView? view)
    {
        lock (_gate)
        {
            if (_view is { } previous)
            {
                Release();
                previous.End();
            }

            _view = view;
        }
    }

    /// <summary>Prints a line of the runner's own, as its other output (upstream's <c>printLine</c>).</summary>
    public void PrintLine(string line)
    {
        lock (_gate)
        {
            Deliver(OutputPassing.Captured, OutputStream.Stdout, line + "\n", under: null, owned: OwnsStreams);
        }
    }

    /// <summary>
    /// One write of user code, redacted as the flow's scope for this output says: the tail a later write could complete into a value waits for
    /// it, or for <see cref="Release"/>. <paramref name="callback"/> runs once the write is taken. .NET-only: <paramref name="under"/> is the
    /// writer under the console capture the write came through, and <paramref name="owned"/> says whether the writing flow's run owns its streams.
    /// </summary>
    public void Write(
        OutputStream stream,
        string text,
        Action? callback = null,
        TextWriter? under = null,
        bool owned = false
    )
    {
        var passing = Passings.Value?.Of.GetValueOrDefault(this) ?? OutputPassing.Captured;
        owned |= OwnsStreams;
        lock (_gate)
        {
            if (passing is OutputPassing.Written or OutputPassing.Document)
            {
                Deliver(passing, stream, text, under, owned);
            }
            else
            {
                var held = _streams.TryGetValue((passing, stream), out var known)
                    ? known.Redacted
                    : new LedgeredStream(_secrets);
                _streams[(passing, stream)] = (held, under, owned);
                Deliver(passing, stream, held.Push(text), under, owned);
            }

            if (_disposed && !_flushesAtExit)
            {
                // Work left behind still writes: a tail held for a later write goes out as the process exits (upstream's `end`). Only an
                // output written to this late is kept until then.
                _flushesAtExit = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Release();
            }
        }

        callback?.Invoke();
    }

    /// <summary>Releases what is held for a later write, redacted (upstream's <c>release</c>).</summary>
    public void Release()
    {
        lock (_gate)
        {
            foreach (var ((passing, stream), (redacted, under, owned)) in _streams.OrderBy(held => held.Key).ToList())
            {
                Deliver(passing, stream, redacted.Flush(), under, owned);
            }
        }
    }

    /// <summary>Releases what is still held, redacted, to the view and then to the terminal. Later writes stay redacted (upstream's <c>end</c>).</summary>
    public void End()
    {
        lock (_gate)
        {
            ShowThrough(null);
            Release();
        }
    }

    /// <summary>
    /// Ends a claim as <see cref="End"/> does. Work the run left behind, such as a reporter's timer, stays in its scope, so what it writes later
    /// is still redacted, as upstream's process keeps its output claimed, but is told to no reporter. .NET-only: an output of
    /// <see cref="For"/> keeps its view, since the run it belongs to goes on.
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
                    if (_claims)
                    {
                        End();
                    }
                    else
                    {
                        Release();
                    }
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

    // Upstream's routing of one piece of redacted or raw text, by its passing.
    private void Deliver(OutputPassing passing, OutputStream stream, string text, TextWriter? under, bool owned)
    {
        if (text.Length == 0)
        {
            return;
        }

        switch (passing)
        {
            case OutputPassing.Captured:
                Emit(stream, text, under, owned);
                break;
            case OutputPassing.Redacted:
                Handed(stream, text, under, owned);
                break;
            case OutputPassing.Finishing:
                ToTerminal(stream, text, under, owned);
                break;
            default:
                ReporterPrint(stream, text, under);
                break;
        }
    }

    private void Emit(OutputStream stream, string text, TextWriter? under, bool owned)
    {
        if (_view is not { } view)
        {
            ToTerminal(stream, text, under, owned);
            return;
        }

        view.Show(stream, text);
        KeepWriting(stream, text, under, owned);
    }

    private void Handed(OutputStream stream, string text, TextWriter? under, bool owned)
    {
        if (_view is not { } view)
        {
            ToTerminal(stream, text, under, owned);
            return;
        }

        view.ShowHanded(stream, text);
        KeepWriting(stream, text, under, owned);
    }

    // .NET-only: a framework's process shows the test what it printed too, beside what the view is shown.
    private void KeepWriting(OutputStream stream, string text, TextWriter? under, bool owned)
    {
        if (under is not null && !owned)
        {
            ToTerminal(stream, text, under, owned);
        }
    }

    // A reporter's own print stays on the stream it wrote to.
    private void ReporterPrint(OutputStream stream, string text, TextWriter? under) =>
        Print(stream, text, under, moved: false);

    // In a run that owns its streams, other output has left stdout (upstream's `leaveStdout`).
    private void ToTerminal(OutputStream stream, string text, TextWriter? under, bool owned) =>
        Print(stream, text, under, moved: owned);

    // `under` is the writer the capture took the text from; `moved` sends it to stderr instead.
    private void Print(OutputStream stream, string text, TextWriter? under, bool moved)
    {
        var toStderr = moved || stream == OutputStream.Stderr;
        try
        {
            var to =
                under is not null && !moved ? under
                : toStderr ? _stderr ?? OutputCapture.Error
                : _stdout ?? OutputCapture.Out;
            OutputCapture.Print(to, text);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // .NET-only: a framework closes a test's writer when the test ends, so text held for it goes to stderr, redacted like the rest.
            PrintFallback(text, alreadyStderr: toStderr && (under is null || moved));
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

    private sealed record PassingScopes(RunnerOutput Innermost, ImmutableDictionary<RunnerOutput, OutputPassing> Of);

    private sealed class Scope(PassingScopes? previous) : IDisposable
    {
        public void Dispose() => Passings.Value = previous;
    }

    // The view a run attaches (upstream's object in `run/runner.ts`): its output as `output` events.
    private sealed class RunEventsView : IOutputView
    {
        public static readonly RunEventsView Instance = new();

        public void Show(OutputStream stream, string text) => Post(stream, text, viewers: false);

        public void ShowHanded(OutputStream stream, string text) => Post(stream, text, viewers: true);

        public void End() { }

        private static void Post(OutputStream stream, string text, bool viewers)
        {
            // Delivered outside every scope, so what a sink prints of it is not the runner's in turn.
            var scopes = Passings.Value;
            Passings.Value = null;
            try
            {
                RunEvents.Post(new OutputEvent(null, null, stream, text), viewers);
            }
            finally
            {
                Passings.Value = scopes;
            }
        }
    }
}
