// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace E2E.Cli;

/// <summary>Upstream's <c>cli/broken-pipe.ts</c>.</summary>
internal static class BrokenPipe
{
    /// <summary>The raw errno .NET carries as the <see cref="Exception.HResult"/> of a failed write on Linux and macOS.</summary>
    private const int Eio = 5;

    private const int Epipe = 32;

    /// <summary>
    /// Wraps <paramref name="stream"/> so a write nobody reads any more is dropped: <c>EPIPE</c>, and <c>EIO</c> from a terminal
    /// that closed (<paramref name="isTty"/>). Any other error reaches the caller. .NET has no stream <c>error</c> event, so this
    /// returns a writer rather than adding a listener.
    /// </summary>
    public static TextWriter IgnoreBrokenPipes(TextWriter stream, bool isTty) => new Writer(stream, isTty);

    private sealed class Writer(TextWriter inner, bool isTty) : TextWriter(inner.FormatProvider)
    {
        public override Encoding Encoding => inner.Encoding;

        [AllowNull]
        public override string NewLine
        {
            get => inner.NewLine;
            set => inner.NewLine = value;
        }

        public override void Write(char value) => Guard(static (w, v) => w.Write(v), value);

        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

        public override void Write(ReadOnlySpan<char> buffer) => Write(new string(buffer));

        public override void Write(string? value) => Guard(static (w, v) => w.Write(v), value);

        public override void WriteLine() => Guard(static (w, _) => w.WriteLine(), 0);

        public override void WriteLine(string? value) => Guard(static (w, v) => w.WriteLine(v), value);

        public override void Flush() => Guard(static (w, _) => w.Flush(), 0);

        // Console's writers write synchronously, so the async forms do too.
        public override Task WriteAsync(char value) => Completed(() => Write(value));

        public override Task WriteAsync(string? value) => Completed(() => Write(value));

        public override Task WriteAsync(char[] buffer, int index, int count) =>
            Completed(() => Write(buffer, index, count));

        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) =>
            cancellationToken.IsCancellationRequested
                ? Task.FromCanceled(cancellationToken)
                : Completed(() => Write(buffer.Span));

        public override Task WriteLineAsync() => Completed(WriteLine);

        public override Task WriteLineAsync(char value) => Completed(() => WriteLine(value));

        public override Task WriteLineAsync(string? value) => Completed(() => WriteLine(value));

        public override Task WriteLineAsync(char[] buffer, int index, int count) =>
            Completed(() => WriteLine(new string(buffer, index, count)));

        public override Task WriteLineAsync(
            ReadOnlyMemory<char> buffer,
            CancellationToken cancellationToken = default
        ) =>
            cancellationToken.IsCancellationRequested
                ? Task.FromCanceled(cancellationToken)
                : Completed(() => WriteLine(new string(buffer.Span)));

        public override Task FlushAsync() => Completed(Flush);

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Completed(Flush);

        private static Task Completed(Action write)
        {
            try
            {
                write();
                return Task.CompletedTask;
            }
            catch (IOException ex)
            {
                return Task.FromException(ex);
            }
        }

        private void Guard<T>(Action<TextWriter, T> write, T value)
        {
            try
            {
                write(inner, value);
            }
            catch (IOException ex) when (ex.HResult == Epipe || (ex.HResult == Eio && isTty))
            {
                // Nobody reads this stream any more.
                return;
            }
        }
    }
}
