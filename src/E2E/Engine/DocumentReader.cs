// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// Compiled semantic readers belong to a single Playwright frame's execution context. Upstream's <c>web/src/document-reader.ts</c>
/// (e2e-inc/e2e#2982): the reader's source is sent once per frame, and every later observation of that frame calls the handle it
/// compiled to.
/// </summary>
internal static partial class DocumentReader
{
    /// <summary>What compiles the reader in a frame: a handle to the function. Upstream's <c>readerSource</c>, which its <c>host.evaluateHandle</c> returns as a function handle.</summary>
    public const string ReaderSource = $"() => ({PageScript.Collect})";

    /// <summary>What one read calls on the compiled handle with its options (upstream's <c>reader.evaluateHandle((read, readOptions) => read(readOptions), options)</c>).</summary>
    public const string ReadExpression = "(read, options) => read(options)";

    /// <summary>
    /// Compiles the reader in <paramref name="frame"/>'s engine world (the isolated utility world on Chromium, Playwright's main world
    /// elsewhere). The default of the engine's compile seam, and what .NET-only tests call to stand in for it.
    /// </summary>
    public static Task<IJSHandle> CompileAsync(IFrame frame) => PageWorld.CompileFunctionAsync(frame, ReaderSource);

    /// <summary>Runs a compiled reader on its document with <paramref name="options"/>. The default of the engine's read seam.</summary>
    public static Task<IJSHandle> RunAsync(IJSHandle reader, object options) =>
        PageWorld.CallHandleAsync(reader, ReadExpression, options);

    private static readonly ConditionalWeakTable<IPage, PageReaders> s_pageReaders = new();

    [GeneratedRegex(
        "JSHandle is disposed!|object has been collected to prevent unbounded heap growth",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex DeadHandlePattern();

    /// <summary>Keeps a failed page distinct from a frame that can be read again (upstream's <c>checkReaderPage</c>).</summary>
    public static void CheckReaderPage(IPage page, Exception? cause = null)
    {
        var ended = s_pageReaders.TryGetValue(page, out var state) ? state.Ended : null;
        if (ended == PageEnd.Crashed)
        {
            throw new EngineException(EngineErrorCodes.EngineFailure, "Target crashed", retryable: false, cause);
        }

        if (ended == PageEnd.Closed || page.IsClosed)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "Target page, context or browser has been closed",
                retryable: false,
                cause
            );
        }
    }

    /// <summary>
    /// Runs a fresh read. Compilation that outlasts its capture never enters the cache (upstream's <c>readDocument</c>).
    /// <paramref name="compile"/> and <paramref name="read"/> are the two calls it makes on the frame, so a test can stand in for either;
    /// <paramref name="checkScope"/> fails a capture whose page the session replaced (upstream's <c>scope.check()</c>).
    /// </summary>
    public static async Task<IJSHandle> ReadDocumentAsync(
        IFrame frame,
        object options,
        OperationBudget budget,
        Func<IFrame, Task<IJSHandle>> compile,
        Func<IFrame, IJSHandle, object, Task<IJSHandle>> read,
        Action checkScope
    )
    {
        var page = frame.Page;
        CheckReaderTarget(page, frame);
        var state = ReadersFor(page);
        for (var attempt = 0; ; attempt++)
        {
            var reader = state.Get(frame);
            try
            {
                if (reader is null)
                {
                    var pending = compile(frame);
                    IJSHandle compiled;
                    try
                    {
                        compiled = await budget.WithinAsync(pending).ConfigureAwait(false);
                    }
                    catch
                    {
                        // A compilation the budget abandoned is released when it arrives and never cached.
                        WebSupport.DisposeWhenSettled(pending);
                        throw;
                    }

                    try
                    {
                        CheckReaderTarget(page, frame);
                    }
                    catch
                    {
                        WebSupport.DisposeQuietly(compiled);
                        throw;
                    }

                    // Another capture may have cached its reader while this one compiled.
                    reader = state.Adopt(frame, compiled);
                    if (!ReferenceEquals(reader, compiled))
                    {
                        WebSupport.DisposeQuietly(compiled);
                    }

                    if (reader is null)
                    {
                        // The page ended or the frame detached while this capture compiled: its reader is not cached.
                        CheckReaderTarget(page, frame);
                        throw StaleReader(null);
                    }
                }

                var reading = read(frame, reader, options);
                try
                {
                    return await budget.WithinAsync(reading).ConfigureAwait(false);
                }
                catch
                {
                    // A read the budget abandoned is released when it arrives.
                    WebSupport.DisposeWhenSettled(reading);
                    throw;
                }
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                CheckReaderTarget(page, frame, cause);
                if (!(WebErrors.IsNavigationRace(cause) || DeadHandlePattern().IsMatch(WebErrors.Message(cause))))
                {
                    throw;
                }

                // Same-document navigations keep the reader alive. Replace it only when the handle itself fails,
                // leaving any newer reader another capture installed.
                if (reader is not null)
                {
                    state.Forget(frame, reader);
                }

                if (reader is null || attempt > 0)
                {
                    throw StaleReader(cause);
                }

                checkScope();
            }
        }
    }

    /// <summary>Asks the normal observation retry to read the new document (upstream's <c>staleReader</c>).</summary>
    private static EngineException StaleReader(Exception? cause) =>
        new(EngineErrorCodes.NodeStale, "observation lost its document reader", retryable: true, cause);

    /// <summary>A detached frame stays detached even when another document takes its place (upstream's <c>checkReaderTarget</c>).</summary>
    private static void CheckReaderTarget(IPage page, IFrame frame, Exception? cause = null)
    {
        CheckReaderPage(page, cause);
        // A read that ran out of its budget keeps saying so: only the capture's own deadline decides what a timeout costs (port only).
        if (frame.IsDetached && cause is not EngineException { Code: EngineErrorCodes.OperationTimeout })
        {
            throw StaleReader(cause);
        }
    }

    /// <summary>One set of lifecycle listeners per page, shared by all its frames (upstream's <c>readersFor</c>).</summary>
    private static PageReaders ReadersFor(IPage page) => s_pageReaders.GetValue(page, static key =>
        {
            var state = new PageReaders();
            void Detach(object? sender, IFrame frame) => state.Forget(frame);
            void Crash(object? sender, IPage crashed) => state.End(PageEnd.Crashed);
            void Close(object? sender, IPage closed)
            {
                state.End(PageEnd.Closed);
                closed.FrameDetached -= Detach;
                closed.Crash -= Crash;
            }

            key.Crash += Crash;
            key.FrameDetached += Detach;
            key.Close += Close;
            return state;
        });

    private enum PageEnd
    {
        Crashed,
        Closed,
    }

    /// <summary>The compiled readers of one page by frame, and how the page ended, if it did (upstream's <c>PageReaders</c>).</summary>
    private sealed class PageReaders
    {
        private readonly Lock _gate = new();
        private readonly Dictionary<IFrame, IJSHandle> _handles = [];
        private PageEnd? _ended;

        public PageEnd? Ended
        {
            get
            {
                lock (_gate)
                {
                    return _ended;
                }
            }
        }

        public IJSHandle? Get(IFrame frame)
        {
            lock (_gate)
            {
                return _handles.GetValueOrDefault(frame);
            }
        }

        /// <summary>Caches <paramref name="compiled"/> unless another capture cached a reader first; answers the reader to use, or null once the page ended.</summary>
        public IJSHandle? Adopt(IFrame frame, IJSHandle compiled)
        {
            lock (_gate)
            {
                // A frame that detached after the last check has no detach event left to release its reader.
                if (_ended is not null || frame.IsDetached)
                {
                    return null;
                }

                if (_handles.TryGetValue(frame, out var existing))
                {
                    return existing;
                }

                _handles[frame] = compiled;
                return compiled;
            }
        }

        /// <summary>Releases the reader even when Playwright has already destroyed its context (upstream's <c>forgetReader</c>).</summary>
        public void Forget(IFrame frame, IJSHandle? only = null)
        {
            IJSHandle? handle;
            lock (_gate)
            {
                if (!_handles.TryGetValue(frame, out handle) || (only is not null && !ReferenceEquals(handle, only)))
                {
                    return;
                }

                _handles.Remove(frame);
            }

            WebSupport.DisposeQuietly(handle);
        }

        public void End(PageEnd reason)
        {
            IJSHandle[] handles;
            lock (_gate)
            {
                _ended ??= reason;
                handles = [.. _handles.Values];
                _handles.Clear();
            }

            foreach (var handle in handles)
            {
                WebSupport.DisposeQuietly(handle);
            }
        }
    }
}
