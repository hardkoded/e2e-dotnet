// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>Where in the app's code a console entry came from (upstream's <c>LogLocation</c>, <c>types.ts</c>).</summary>
/// <param name="Url">A URL, a file path, or a runtime name (<c>https://...</c>, <c>file:///...</c>, <c>node:...</c>).</param>
/// <param name="Line">1-based line number, when the engine knows it.</param>
/// <param name="Column">1-based column number, when the engine knows it.</param>
public sealed record LogLocation(string Url, int? Line = null, int? Column = null);

/// <summary>One entry the app wrote to its console, secrets redacted (upstream's <c>LogEntry</c>).</summary>
/// <param name="At">When the harness received it.</param>
/// <param name="Level">How bad the entry is.</param>
/// <param name="Text">The text, cut past 65,536 characters with a <c>…[cut: &lt;n&gt; more characters]</c> marker.</param>
/// <param name="Location">Where in the app's code it came from, when the engine knows it.</param>
public sealed record LogEntry(DateTimeOffset At, AppLogLevel Level, string Text, LogLocation? Location = null);

/// <summary>One error nothing in the app caught, secrets redacted (upstream's <c>AppError</c>).</summary>
/// <param name="At">When the harness received it.</param>
/// <param name="Name">The error's name, such as <c>TypeError</c>; empty when the engine reports none.</param>
/// <param name="Message">The error's message.</param>
/// <param name="Stack">The stack as the app's runtime printed it; empty when the engine reports none.</param>
public sealed record AppError(DateTimeOffset At, string Name, string Message, string Stack);

/// <summary>
/// What an attempt kept of the app's console or its errors, oldest first (upstream's <c>LogStream</c>). It keeps 500 errors, 500 console
/// errors and warnings, and 500 other console entries, each dropping its oldest past the cap, so chatter never pushes an error out. Each
/// test, retry, and context starts with none.
/// </summary>
/// <typeparam name="T">A <see cref="LogEntry"/> or an <see cref="AppError"/>.</typeparam>
public sealed class LogStream<T>
{
    private readonly Func<int, CancellationToken, Task<IReadOnlyList<T>>> _read;
    private readonly Func<int> _last;
    private readonly Action _require;
    private readonly int _after;

    internal LogStream(
        Func<int, CancellationToken, Task<IReadOnlyList<T>>> read,
        Func<int> last,
        Action require,
        int after
    )
    {
        _read = read;
        _last = last;
        _require = require;
        _after = after;
    }

    /// <summary>
    /// Every entry this view holds now, as a new list. Runs as the step <c>app.logs.snapshot</c> or <c>app.errors.snapshot</c>, or the screen's
    /// <c>screen.logs.snapshot</c> or <c>screen.errors.snapshot</c>. Throws <c>UNSUPPORTED_CAPABILITY</c> when the engine does not declare it.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public Task<IReadOnlyList<T>> SnapshotAsync(CancellationToken cancellationToken = default) =>
        _read(_after, cancellationToken);

    /// <summary>
    /// A view of the same entries holding only those that arrive after this call. Throws <c>UNSUPPORTED_CAPABILITY</c> when the engine does
    /// not declare it.
    /// </summary>
    public LogStream<T> Watch()
    {
        _require();
        return new LogStream<T>(_read, _last, _require, _last());
    }
}
