// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ObservationTests;

/// <summary>
/// What a test that watches the compiled readers keeps of them. Upstream's <c>interceptDocumentReads</c> (<c>packages/web/tests/helpers/document-reads.ts</c>,
/// e2e-inc/e2e#2982) replaces <c>evaluateHandle</c> on a host, so each compiled reader's own <c>evaluateHandle</c> is the call the test sees. The
/// port has no host to patch: <see cref="Compile"/> stands in for <see cref="WebEngineAdapter.CompileReader"/> (every reader the engine compiles is wrapped, so
/// its disposals are counted) and <see cref="Read"/> for <see cref="WebEngineAdapter.ReadFrame"/> (each read on a compiled reader goes through the test's
/// <c>intercept</c>).
/// </summary>
internal sealed class DocumentReads
{
    private readonly ConcurrentDictionary<IFrame, List<CountingHandle>> _readers = new();

    /// <summary>The reader reads each document through; null runs it as it is.</summary>
    public Func<IFrame, Func<Task<IJSHandle>>, Task<IJSHandle>>? Intercept { get; set; }

    /// <summary>Compiles the reader as the engine does and records it, in the order its frame compiled them (upstream's <c>readerReleases</c>).</summary>
    public async Task<IJSHandle> Compile(IFrame frame)
    {
        var reader = new CountingHandle(await frame.EvaluateHandleAsync(DocumentReader.ReaderSource));
        var readers = _readers.GetOrAdd(frame, _ => []);
        lock (readers)
        {
            readers.Add(reader);
        }

        return reader;
    }

    /// <summary>Reads one document with the reader, through <see cref="Intercept"/>.</summary>
    public Task<IJSHandle> Read(IFrame frame, IJSHandle reader, object arguments)
    {
        Task<IJSHandle> Run() => reader.EvaluateHandleAsync(DocumentReader.ReadExpression, arguments);
        return Intercept is { } intercept ? intercept(frame, Run) : Run();
    }

    /// <summary>Completes when <paramref name="frame"/> commits a navigation (upstream's <c>page.waitForEvent('framenavigated', (navigated) =&gt; navigated === frame)</c>).</summary>
    public static async Task NavigatedAsync(IFrame frame)
    {
        var navigated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Heard(object? sender, IFrame committed)
        {
            if (ReferenceEquals(committed, frame))
            {
                navigated.TrySetResult();
            }
        }

        frame.Page.FrameNavigated += Heard;
        try
        {
            await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            frame.Page.FrameNavigated -= Heard;
        }
    }

    /// <summary>Waits until <paramref name="condition"/> holds.</summary>
    public static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(20);
        }
    }

    /// <summary>The readers compiled for <paramref name="frame"/> so far.</summary>
    public IReadOnlyList<CountingHandle> For(IFrame frame)
    {
        if (!_readers.TryGetValue(frame, out var readers))
        {
            return [];
        }

        lock (readers)
        {
            return [.. readers];
        }
    }

    /// <summary>A handle that counts its disposals and otherwise is the one it wraps.</summary>
    internal sealed class CountingHandle(IJSHandle inner, Action? disposing = null) : IJSHandle
    {
        private int _disposals;
        private int _reads;

        /// <summary>How many reads were run on the handle.</summary>
        public int Reads => Volatile.Read(ref _reads);

        public int Disposals => Volatile.Read(ref _disposals);

        public async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref _disposals);
            disposing?.Invoke();
            await inner.DisposeAsync();
        }

        public Task<T> EvaluateAsync<T>(string expression, object? arg = null) =>
            inner.EvaluateAsync<T>(expression, arg);

        public Task<System.Text.Json.JsonElement?> EvaluateAsync(string expression, object? arg = null) =>
            inner.EvaluateAsync(expression, arg);

        public Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null)
        {
            Interlocked.Increment(ref _reads);
            return inner.EvaluateHandleAsync(expression, arg);
        }

        public Task<IJSHandle> GetPropertyAsync(string propertyName) => inner.GetPropertyAsync(propertyName);

        public Task<Dictionary<string, IJSHandle>> GetPropertiesAsync() => inner.GetPropertiesAsync();

        public Task<System.Text.Json.JsonElement?> JsonValueAsync() => inner.JsonValueAsync();

        public Task<T> JsonValueAsync<T>() => inner.JsonValueAsync<T>();

        public IElementHandle? AsElement() => inner.AsElement();
    }
}
