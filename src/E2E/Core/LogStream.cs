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
    private readonly Func<int, Action<T>, CancellationToken, IDisposable> _subscribe;
    private readonly int _after;

    internal LogStream(
        Func<int, CancellationToken, Task<IReadOnlyList<T>>> read,
        Func<int> last,
        Action require,
        Func<int, Action<T>, CancellationToken, IDisposable> subscribe,
        int after
    )
    {
        _read = read;
        _last = last;
        _require = require;
        _subscribe = subscribe;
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
        return new LogStream<T>(_read, _last, _require, _subscribe, _last());
    }

    /// <summary>
    /// Calls <paramref name="listener"/> with each entry this view holds, oldest first, then with each one that arrives, until the returned
    /// <see cref="IDisposable"/> is disposed, <paramref name="cancellationToken"/> is canceled, or the attempt ends (upstream's
    /// <c>subscribe(listener, { signal })</c>). The existing entries arrive just after <c>Subscribe</c> returns, so the listener can dispose
    /// what it returned from its first entry. Every listener receives entries in the order the stream holds them, even when a listener logs.
    /// Call <c>Watch().Subscribe(...)</c> to receive only new entries. A listener runs inside the engine's notification, so what it throws
    /// is ignored: a failing listener neither blocks later entries nor fails the attempt. Throws <c>UNSUPPORTED_CAPABILITY</c> when the
    /// engine does not declare it.
    /// </summary>
    /// <param name="listener">Called with each entry, one at a time, after the secrets of the attempt are redacted from it.</param>
    /// <param name="cancellationToken">Upstream's <c>signal</c>: stops the subscription when it is canceled.</param>
    /// <returns>Stops the subscription when disposed; disposing it again does nothing.</returns>
    public IDisposable Subscribe(Action<T> listener, CancellationToken cancellationToken = default) =>
        _subscribe(_after, listener, cancellationToken);
}
