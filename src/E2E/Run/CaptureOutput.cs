// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// What one attempt writes to the console, redacted across writes and told as <c>output</c> events (upstream's <c>captureOutput</c>,
/// <c>run/worker/main.ts</c>). .NET-only shape: upstream's worker runs one pair at a time, so it keeps one redactor per stream; the tests of a
/// .NET test process run side by side, so each attempt keeps its own.
/// </summary>
internal sealed class AttemptOutput(string target, OutputPair pair)
{
    private readonly Lock _gate = new();
    private LedgeredStream? _stdout;
    private LedgeredStream? _stderr;
    private OutputPair _pair = pair;
    private Func<Redactor> _own = () => Redactor.None;

    /// <summary>Redacts with <paramref name="own"/> too from here on: what the attempt learns, such as a secret an act is given.</summary>
    public void Adopt(Func<Redactor> own) => Volatile.Write(ref _own, own);

    public void Write(OutputStream stream, string text)
    {
        lock (_gate)
        {
            ref var held = ref stream == OutputStream.Stdout ? ref _stdout : ref _stderr;
            held ??= new LedgeredStream(() => Volatile.Read(ref _own)());
            Post(stream, held.Push(text));
        }
    }

    /// <summary>Releases what is held for a later write.</summary>
    public void Flush()
    {
        lock (_gate)
        {
            Post(OutputStream.Stdout, _stdout?.Flush() ?? "");
            Post(OutputStream.Stderr, _stderr?.Flush() ?? "");
        }
    }

    /// <summary>The next writes are <paramref name="next"/>'s; what is held leaves with the pair that wrote it.</summary>
    public void HandOver(OutputPair next)
    {
        lock (_gate)
        {
            Flush();
            _pair = next;
        }
    }

    private void Post(OutputStream stream, string text)
    {
        if (text.Length > 0)
        {
            RunEvents.Post(new OutputEvent(target, _pair, stream, text));
        }
    }
}

/// <summary>
/// One stream redacted by two ledgers, as a session redacts a line: the process's, then <paramref name="own"/>, the attempt's or the run's.
/// </summary>
internal sealed class LedgeredStream(Func<Redactor> own)
{
    private readonly StreamRedactor _process = new(Secrecy.CurrentRedactor);
    private readonly StreamRedactor _own = new(own);

    public string Push(string text) => _own.Push(_process.Push(text));

    public string Flush() => _own.Push(_process.Flush()) + _own.Flush();
}

/// <summary>
/// Turns what is written to <see cref="Console.Out"/> and <see cref="Console.Error"/> into <c>output</c> events (upstream's <c>captureOutput</c>,
/// which replaces <c>process.stdout.write</c> and <c>process.stderr.write</c>). A write belongs to the attempt published in its flow. In a test
/// framework's process the text goes on to the framework's writer as well, which shows it with the test; inside a run of <see cref="Runner"/>,
/// which owns its streams, it goes to the events alone, and to stderr when no reporter shows the run.
/// </summary>
internal static class OutputCapture
{
    private static readonly Lock Gate = new();

    /// <summary>The run of <see cref="Runner"/> the flow is inside, if any.</summary>
    private static readonly AsyncLocal<Run?> Owned = new();

    private static int _installed;
    private static (TextWriter Ours, TextWriter Theirs)? _out;
    private static (TextWriter Ours, TextWriter Theirs)? _error;

    /// <summary>Set while a write is passed on, so a writer of ours further down does not tell it again.</summary>
    [ThreadStatic]
    private static bool _passing;

    /// <summary>
    /// Where the library prints its own lines, past the capture: they are the runner's, not the test's (upstream's runner writes them to the
    /// terminal's own stream).
    /// </summary>
    public static TextWriter Out => Past(Beneath(_out, Console.Out));

    /// <summary><see cref="Out"/> for stderr.</summary>
    public static TextWriter Error => Past(Beneath(_error, Console.Error));

    /// <summary>Whether the flow is inside a run that captures its output and prints it itself (see <see cref="CaptureOutput"/>).</summary>
    public static bool InOwnedRun => Owned.Value is { Ended: false };

    /// <summary>Captures the console until the result is disposed.</summary>
    public static IDisposable Install()
    {
        lock (Gate)
        {
            _installed++;

            // A writer set over ours since, such as one that collects a run's console, is wrapped in its turn.
            if (_out is not { } standard || !ReferenceEquals(Console.Out, standard.Ours))
            {
                _out = Replace(Console.Out, OutputStream.Stdout, Console.SetOut, () => Console.Out);
            }

            if (_error is not { } error || !ReferenceEquals(Console.Error, error.Ours))
            {
                _error = Replace(Console.Error, OutputStream.Stderr, Console.SetError, () => Console.Error);
            }
        }

        return new Installation();
    }

    /// <summary>
    /// Captures the console for a run on <paramref name="target"/> that owns its streams: what is written in the caller's flow from here on is
    /// the run's, between its tests too, redacted with <paramref name="secrets"/>, the run's configured ones, which no session may have opened
    /// yet. Call it from the method whose flow runs the tests.
    /// </summary>
    public static IDisposable CaptureOutput(string target, IReadOnlyList<Secret> secrets)
    {
        var installation = Install();
        var configured = Redactor.For(secrets);
        var run = new Run(target, new LedgeredStream(() => configured), new LedgeredStream(() => configured));
        Owned.Value = run;
        // Upstream's `runner (printing)` sink (run/reporter-host.ts): with no reporter showing the run, its output is printed on stderr, as the
        // events carry it, redacted across writes.
        var printing = RunEvents.Subscribe(
            new RunEventSubscriber("runner (printing)", runEvent => PrintUnshown(run, runEvent)) { Printing = true }
        );
        return new OwnedRun(installation, printing, run);
    }

    private static void PrintUnshown(Run run, RunEvent runEvent)
    {
        if (runEvent.Fact is OutputEvent said && ReferenceEquals(Owned.Value, run) && !RunEvents.ShowsRun)
        {
            Error.Write(said.Text);
        }
    }

    private static TextWriter Beneath((TextWriter Ours, TextWriter Theirs)? captured, TextWriter current) =>
        captured is { } held && ReferenceEquals(current, held.Ours) ? held.Theirs : current;

    private static (TextWriter Ours, TextWriter Theirs) Replace(
        TextWriter theirs,
        OutputStream stream,
        Action<TextWriter> set,
        Func<TextWriter> get
    )
    {
        set(new CapturedWriter(theirs, stream));
        // The console wraps what it is given, so keep what it answers to know it again.
        return (get(), theirs);
    }

    private static void Restore()
    {
        lock (Gate)
        {
            if (--_installed > 0)
            {
                return;
            }

            // A writer someone set over ours stays; ours under it only passes text on.
            if (_out is { } standard && ReferenceEquals(Console.Out, standard.Ours))
            {
                Console.SetOut(standard.Theirs);
            }

            if (_error is { } error && ReferenceEquals(Console.Error, error.Ours))
            {
                Console.SetError(error.Theirs);
            }

            (_out, _error) = (null, null);
        }
    }

    // `pass` makes the same call on the framework's writer: one that buffers may hand a line on only when it is written as a line.
    // A writer set over ours may still lead to it, so a line of the library's is passed on all the way.
    private static TextWriter Past(TextWriter writer) =>
        Volatile.Read(ref _installed) == 0 ? writer : new PassingWriter(writer);

    private static void Write<T>(
        TextWriter theirs,
        OutputStream stream,
        T value,
        Action<TextWriter, T> pass,
        string text
    )
    {
        // A writer of ours above this one, or one no longer installed, only passes the text on.
        if (_passing || Volatile.Read(ref _installed) == 0)
        {
            pass(theirs, value);
            return;
        }

        // What a reporter or a test filter prints is the runner's, not the test's.
        if (RunnerOutput.Current is var (runner, passing))
        {
            if (passing == OutputPassing.Written)
            {
                Pass(theirs, value, pass);
            }
            else
            {
                runner.Write(stream, text, under: theirs, owned: Owned.Value is { Ended: false });
            }

            return;
        }

        // A sink printing an event and work a sink started are not the test's output.
        if (RunEvents.Delivering || RunEventEmitter.InSink)
        {
            pass(theirs, value);
            return;
        }

        var run = Owned.Value is { Ended: false } owned ? owned : null;
        if (run is null)
        {
            Pass(theirs, value, pass);
        }

        if (Attempts.CurrentAttempt()?.Output is { } attempt)
        {
            attempt.Write(stream, text);
        }
        else if (run is not null)
        {
            run.Write(stream, text);
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> to the writer under the capture. .NET-only: redaction turns a write into a string of its own, and a
    /// <see cref="TextWriter"/> may hand a line on only when it is written as a line, so text that ends a line is written as one.
    /// </summary>
    public static void Print(TextWriter to, string text) => Pass(to, text, static (writer, said) =>
        {
            // A writer that buffers may hand a line on only when it is written as a line.
            if (said.EndsWith(writer.NewLine, StringComparison.Ordinal))
            {
                writer.WriteLine(said[..^writer.NewLine.Length]);
            }
            else
            {
                writer.Write(said);
            }
        });

    private static void Pass<T>(TextWriter writer, T value, Action<TextWriter, T> pass)
    {
        var passing = _passing;
        _passing = true;
        try
        {
            pass(writer, value);
        }
        finally
        {
            _passing = passing;
        }
    }

    private sealed class Run(string target, LedgeredStream stdout, LedgeredStream stderr)
    {
        private readonly Lock _gate = new();

        public volatile bool Ended;

        public void Write(OutputStream stream, string text)
        {
            lock (_gate)
            {
                Post(stream, (stream == OutputStream.Stdout ? stdout : stderr).Push(text));
            }
        }

        public void End()
        {
            lock (_gate)
            {
                Ended = true;
                Post(OutputStream.Stdout, stdout.Flush());
                Post(OutputStream.Stderr, stderr.Flush());
            }
        }

        private void Post(OutputStream stream, string text)
        {
            if (text.Length > 0)
            {
                RunEvents.Post(new OutputEvent(target, null, stream, text));
            }
        }
    }

    private sealed class Installation : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                Restore();
            }
        }
    }

    private sealed class OwnedRun(IDisposable installation, IDisposable printing, Run run) : IDisposable
    {
        public void Dispose()
        {
            run.End();
            // Delivers what was posted before it stops listening.
            printing.Dispose();
            installation.Dispose();
        }
    }

    private sealed class PassingWriter(TextWriter to) : TextWriter(to.FormatProvider)
    {
        public override Encoding Encoding => to.Encoding;

        public override void Write(char value) => Pass(to, value, static (writer, said) => writer.Write(said));

        public override void Write(string? value) => Pass(to, value, static (writer, said) => writer.Write(said));

        public override void WriteLine(string? value) =>
            Pass(to, value, static (writer, said) => writer.WriteLine(said));

        public override void Flush() => to.Flush();
    }

    /// <summary>One write of the console is one event, so a line is not told apart from its end.</summary>
    private sealed class CapturedWriter(TextWriter theirs, OutputStream stream) : TextWriter(theirs.FormatProvider)
    {
        public override Encoding Encoding => theirs.Encoding;

        public override void Write(char value) =>
            OutputCapture.Write(theirs, stream, value, static (to, said) => to.Write(said), value.ToString());

        public override void Write(string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                OutputCapture.Write(theirs, stream, value, static (to, said) => to.Write(said), value);
            }
        }

        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

        public override void Write(ReadOnlySpan<char> buffer) => Write(new string(buffer));

        public override void WriteLine() => WriteLine(string.Empty);

        public override void WriteLine(string? value) =>
            OutputCapture.Write(theirs, stream, value, static (to, said) => to.WriteLine(said), value + NewLine);

        public override void WriteLine(ReadOnlySpan<char> buffer) => WriteLine(new string(buffer));

        public override void Flush() => theirs.Flush();
    }
}
