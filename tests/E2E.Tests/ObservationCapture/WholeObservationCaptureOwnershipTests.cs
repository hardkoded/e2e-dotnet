// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;
using E2E.Tests.SemanticFallback;
using Microsoft.Playwright;

namespace E2E.Tests.ObservationCapture;

/// <summary>
/// Upstream's <c>describe('whole observation capture ownership')</c> (<c>packages/web/tests/unit/observation-capture.test.ts</c>, e2e-inc/e2e
/// at <c>f185ca8</c>, #1582). Upstream scripts a browser whose page returns handles and holds one stage of the read. The port reads a real page:
/// <see cref="WebEngineAdapter.ReadFrame"/> hands the reader a <c>HeldHandle</c> around the real handle the page script returned, which counts
/// disposals and holds the stage's reply; <see cref="WebEngineAdapter.CapturePage"/> counts and holds the screenshot. The two mask cases hold the mask
/// probes on the fake page of <see cref="SemanticCaptureFallbackTests"/>, which counts them.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WholeObservationCaptureOwnershipTests
{
    private static readonly TimeSpan Operation = TimeSpan.FromSeconds(2);

    private const string LostContext = "Execution context was destroyed, most likely because of a navigation.";

    [Fact]
    public async Task Disposes_a_reader_compiled_after_timeout_and_lets_the_next_capture_compile_its_own()
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => { }));
        var late = setup.NewReader();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var normal = setup.Compile;
        var compiles = 0;
        setup.Compile = async () =>
        {
            if (Interlocked.Increment(ref compiles) > 1)
            {
                return await normal();
            }

            await gate.Task;
            return late.Handle;
        };

        var first = await setup.Session.ObserveAsync(
            new ObserveOptions { PixelFallback = true },
            TimeSpan.FromSeconds(1),
            CancellationToken.None
        );

        Assert.True(first.TreeUnavailable);
        var next = await setup.Session.ObserveAsync(null, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.NotEmpty(next.Roots);
        gate.SetResult();
        await Fixture.UntilAsync(() => late.Disposals == 1);
        Assert.Equal(0, late.Reads);
        Assert.Equal(1, late.Disposals);
        var own = Assert.Single(setup.Readers, reader => !ReferenceEquals(reader, late));
        Assert.Equal(0, own.Disposals);
    }

    [Fact]
    public async Task Keeps_the_first_cached_reader_when_another_compile_finishes_later()
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => { }));
        var late = setup.NewReader();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var normal = setup.Compile;
        var compiles = 0;
        setup.Compile = async () =>
        {
            if (Interlocked.Increment(ref compiles) > 1)
            {
                return await normal();
            }

            await gate.Task;
            return late.Handle;
        };

        var first = WebEngineAdapter.CaptureObservationAsync(setup.Session, null, Operation, CancellationToken.None);
        await Fixture.UntilAsync(() => Volatile.Read(ref compiles) == 1);
        await WebEngineAdapter.CaptureObservationAsync(setup.Session, null, Operation, CancellationToken.None);
        gate.SetResult();
        await first;

        Assert.Equal(0, late.Reads);
        Assert.Equal(1, late.Disposals);
        var own = Assert.Single(setup.Readers, reader => !ReferenceEquals(reader, late));
        Assert.Equal(2, own.Reads);
        Assert.Equal(0, own.Disposals);
    }

    [Fact]
    public async Task Replaces_a_dead_reader_within_the_same_observation()
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => { }));
        await setup.Session.ObserveAsync(Operation, CancellationToken.None);
        var reader = Assert.Single(setup.Readers);
        reader.ReadOnce(() => Task.FromException<IJSHandle>(new PlaywrightException(LostContext)));

        var observation = await setup.Session.ObserveAsync(Operation, CancellationToken.None);

        Assert.NotEmpty(observation.Roots);
        Assert.Equal(1, reader.Disposals);
        Assert.Equal(2, setup.Readers.Count);
        Assert.Equal(1, setup.Readers[1].Reads);
    }

    [Fact]
    public async Task Leaves_a_second_lost_context_to_the_observation_retry()
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => { }));
        await setup.Session.ObserveAsync(Operation, CancellationToken.None);
        Assert
            .Single(setup.Readers)
            .ReadOnce(() => Task.FromException<IJSHandle>(new PlaywrightException(LostContext)));
        setup.Compile = () =>
        {
            var replacement = setup.NewReader();
            replacement.ReadOnce(() => Task.FromException<IJSHandle>(new PlaywrightException(LostContext)));
            return Task.FromResult(replacement.Handle);
        };

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            setup.Session.ObserveAsync(Operation, CancellationToken.None)
        );

        Assert.Equal(EngineErrorCodes.NodeStale, failure.Code);
        Assert.True(failure.Retryable);
        Assert.Equal(2, setup.Readers.Count);
        Assert.Equal(1, setup.Readers[1].Disposals);
    }

    [Theory]
    [InlineData("crash")]
    [InlineData("browser disconnect")]
    [InlineData("tab close")]
    public async Task Preserves_the_error_classification_during_a_cached_read(string @event)
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => { }));
        await setup.Session.ObserveAsync(Operation, CancellationToken.None);
        var reader = Assert.Single(setup.Readers);
        reader.ReadOnce(() =>
        {
            if (@event != "crash")
            {
                setup.PageClosed = true;
            }

            if (@event == "browser disconnect")
            {
                setup.Connected = false;
            }

            setup.Emit(@event == "crash" ? "Crash" : "Close");
            Assert.Equal(1, reader.Disposals);
            return Task.FromException<IJSHandle>(new PlaywrightException("JSHandle is disposed!"));
        });

        var retryable = @event == "tab close";
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            setup.Session.ObserveAsync(Operation, CancellationToken.None)
        );

        Assert.Equal(retryable ? EngineErrorCodes.NodeStale : EngineErrorCodes.EngineFailure, failure.Code);
        Assert.Equal(retryable, failure.Retryable);
        Assert.Single(setup.Readers);
    }

    // Upstream's it.each also covers 'element' and 'frame': the port makes element handles on demand (ElementList.FetchAsync), not during the
    // capture, so neither stage exists to stall. Both are skipped, and named in the PR report.
    [Theory]
    [InlineData("evaluation")]
    [InlineData("metadata")]
    [InlineData("elements")]
    public async Task Partial_Recovers_a_stalled_stage_and_disposes_late_handles(string stage)
    {
        await using var fixture = await Fixture.StartAsync(stage);

        var result = await fixture.Session.ObserveAsync(
            new ObserveOptions { PixelFallback = true },
            Operation,
            CancellationToken.None
        );

        Assert.True(result.TreeUnavailable);
        Assert.Equal(1, fixture.Screenshots);
        fixture.Gate.SetResult();
        await Fixture.UntilAsync(() => fixture.Captured.Count == 1 && fixture.Captured[0].Disposals == 1);
        var captured = fixture.Captured[0];
        Assert.Equal(1, captured.Disposals);
        if (stage == "evaluation")
        {
            Assert.Equal(0, captured.Evaluations);
        }

        if (stage == "metadata")
        {
            Assert.Equal(0, captured.Properties);
        }

        if (stage == "elements")
        {
            await Fixture.UntilAsync(() => fixture.Elements.Count == 1 && fixture.Elements[0].Disposals == 1);
            Assert.Equal(1, fixture.Elements[0].Disposals);
        }
    }

    [Fact]
    public async Task Times_out_stalled_metadata_within_the_operation_budget_when_fallback_is_disabled()
    {
        await using var fixture = await Fixture.StartAsync("metadata");

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            fixture.Session.ObserveAsync(null, Operation, CancellationToken.None)
        );

        Assert.Equal(EngineErrorCodes.OperationTimeout, failure.Code);
        Assert.Equal(0, fixture.Screenshots);
        Assert.Equal(1, fixture.Captured[0].Disposals);
        fixture.Gate.SetResult();
        await Task.Delay(100);
        Assert.Equal(0, fixture.Captured[0].Properties);
    }

    // Partial: upstream also asserts the first node's element handle was never made; the port makes element handles on demand, so none is made
    // during the capture whatever the disposal does.
    [Fact]
    public async Task Partial_Does_not_spend_the_capture_budget_waiting_for_metadata_disposal()
    {
        await using var fixture = await Fixture.StartAsync(null);
        fixture.NeverDispose = true;
        var started = Stopwatch.StartNew();

        var result = await fixture.Session.ObserveAsync(null, Operation, CancellationToken.None);

        Assert.True(started.Elapsed < Operation);
        Assert.False(result.TreeUnavailable);
        Assert.Equal(1, fixture.Captured[0].Disposals);
    }

    [Fact]
    public async Task Keeps_a_complete_tree_when_optional_screenshot_capture_exhausts_its_deadline()
    {
        await using var fixture = await Fixture.StartAsync(null);
        fixture.HoldScreenshot = true;

        var snapshot = await fixture.Session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(1),
            CancellationToken.None
        );

        Assert.False(snapshot.TreeUnavailable);
        Assert.Null(snapshot.Pixels);
        Assert.NotEmpty(snapshot.Roots);
        Assert.Equal(0, fixture.Elements.Sum(list => list.Disposals));
        fixture.Gate.SetResult();
        await Task.Delay(100);
    }

    // The mask probes are locator counts the fake page holds (SemanticCaptureFallbackTests.Setup), so the mask variant runs on that fake.
    [Fact]
    public async Task Keeps_a_complete_tree_when_optional_mask_capture_exhausts_its_deadline()
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        setup.Count[0] = () => gate.Task;
        var disposed = 0;
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => Interlocked.Increment(ref disposed)));

        try
        {
            var snapshot = await setup.Session.ObserveAsync(
                new ObserveOptions { Pixels = true },
                TimeSpan.FromSeconds(1),
                CancellationToken.None
            );

            Assert.False(snapshot.TreeUnavailable);
            Assert.Null(snapshot.Pixels);
            Assert.NotEmpty(snapshot.Roots);
            Assert.Equal(0, Volatile.Read(ref disposed));
        }
        finally
        {
            // Released on every path, so a failed assertion cannot leave the held probe for the session disposal to wait on.
            gate.TrySetResult(0);
        }

        // The observation has already returned, so a late screenshot would have to start from the released probe alone; a short wait bounds it.
        await Task.Delay(100);
        Assert.Equal(0, setup.ScreenshotCount());
    }

    [Fact]
    public async Task Refuses_a_full_page_observation_past_the_browsers_screenshot_size_with_UNSUPPORTED_CAPABILITY()
    {
        await using var fixture = await Fixture.StartAsync(null);
        fixture.ScreenshotFailure = new PlaywrightException(
            "page.screenshot: Protocol error (Page.screenshot): Cannot take screenshot larger than 32767"
        );

        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            fixture.Session.ObserveAsync(
                new ObserveOptions { Pixels = true, FullPage = true },
                Operation,
                CancellationToken.None
            )
        );

        Assert.Equal(EngineErrorCodes.UnsupportedCapability, refused.Code);
        Assert.Contains("32767", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Does_not_start_a_screenshot_when_cancelled_mask_probes_eventually_finish()
    {
        await using var setup = await SemanticCaptureFallbackTests.SetupAsync();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var probing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        setup.Count[0] = () =>
        {
            probing.TrySetResult();
            return gate.Task;
        };
        var disposed = 0;
        setup.Reader = () => Task.FromResult(setup.Document(["n1"], () => Interlocked.Increment(ref disposed)));
        using var controller = new CancellationTokenSource();

        try
        {
            // The budget outlasts the probe wait, so only the explicit cancel can end the call.
            var failure = Assert.ThrowsAsync<EngineException>(() =>
                setup.Session.ObserveAsync(
                    new ObserveOptions { Pixels = true },
                    TimeSpan.FromSeconds(10),
                    controller.Token
                )
            );
            await probing.Task.WaitAsync(TimeSpan.FromSeconds(10));
            controller.Cancel();

            Assert.Equal(EngineErrorCodes.Cancelled, (await failure).Code);
        }
        finally
        {
            // Released on every path, so a failed assertion cannot leave the held probe for the session disposal to wait on.
            gate.TrySetResult(0);
            controller.Cancel();
        }

        await Fixture.UntilAsync(() => Volatile.Read(ref disposed) == 1);
        await Task.Delay(100);
        Assert.Equal(0, setup.ScreenshotCount());
    }

    [Fact]
    public async Task Runs_a_concurrent_observation_after_the_one_in_flight_and_publishes_both_in_call_order()
    {
        await using var fixture = await Fixture.StartAsync("metadata");

        var older = fixture.Session.ObserveAsync(null, Operation, CancellationToken.None);
        await Fixture.UntilAsync(() => fixture.Reads == 1);
        var newer = fixture.Session.ObserveAsync(null, Operation, CancellationToken.None);
        await Task.Delay(200);
        Assert.Equal(1, fixture.Reads);
        fixture.Gate.SetResult();

        Assert.Equal("about:blank", (await older).Location);
        Assert.Equal("about:blank", (await newer).Location);
        Assert.Equal(2, fixture.Reads);
        await Fixture.UntilAsync(() => fixture.Elements.Count == 2);
        Assert.Equal(1, fixture.Elements[0].Disposals);
        Assert.Equal(0, fixture.Elements[1].Disposals);
    }

    [Fact]
    public async Task Cannot_publish_a_capture_after_its_page_was_replaced()
    {
        await using var fixture = await Fixture.StartAsync("elements");

        var failure = Assert.ThrowsAsync<EngineException>(() =>
            fixture.Session.ObserveAsync(null, TimeSpan.FromSeconds(30), CancellationToken.None)
        );
        await Fixture.UntilAsync(() => fixture.Captured.Count == 1 && fixture.Captured[0].Held);
        await WebEngineAdapter.SurfaceOf(fixture.Session)!.Page().CloseAsync();
        await fixture.Session.OpenAsync("about:blank", CancellationToken.None);
        fixture.Gate.SetResult();

        Assert.Equal(EngineErrorCodes.NodeStale, (await failure).Code);
        await Fixture.UntilAsync(() => fixture.Elements.Count == 1 && fixture.Elements[0].Disposals == 1);
        Assert.Equal(1, fixture.Elements[0].Disposals);
    }

    /// <summary>A real engine over a button page, with the reader's reply and the screenshot observed and optionally held.</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string? _stalled;
        private int _reads;
        private int _screenshots;

        private Fixture(string? stalled) => _stalled = stalled;

        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<HeldHandle> Captured { get; } = [];

        public List<HeldHandle> Elements { get; } = [];

        public bool NeverDispose { get; set; }

        public bool HoldScreenshot { get; set; }

        /// <summary>What the screenshot throws instead of capturing.</summary>
        public Exception? ScreenshotFailure { get; set; }

        public int Reads => Volatile.Read(ref _reads);

        public int Screenshots => Volatile.Read(ref _screenshots);

        public IEngineSession Session { get; private set; } = null!;

        public static async Task<Fixture> StartAsync(string? stalled)
        {
            var fixture = new Fixture(stalled);
            var engine = new WebEngineAdapter(headless: true)
            {
                ReadFrame = fixture.ReadAsync,
                CapturePage = fixture.CaptureAsync,
            };
            fixture.Session = await engine.StartAsync(
                new EngineStartOptions { ActionTimeout = Operation },
                CancellationToken.None
            );
            await fixture.Session.OpenAsync("about:blank", CancellationToken.None);
            await WebEngineAdapter.SurfaceOf(fixture.Session)!.Page().SetContentAsync("<button>Button</button>");
            return fixture;
        }

        public static async Task UntilAsync(Func<bool> condition)
        {
            var deadline = Stopwatch.StartNew();
            while (!condition())
            {
                Assert.True(deadline.Elapsed < TimeSpan.FromSeconds(10), "the condition never held");
                await Task.Delay(20);
            }
        }

        public async ValueTask DisposeAsync()
        {
            Gate.TrySetResult();
            await Session.DisposeAsync();
        }

        public HeldHandle Track(IJSHandle inner)
        {
            var held = new HeldHandle(inner, null, Gate.Task, this, isCaptured: false);
            lock (Elements)
            {
                Elements.Add(held);
            }

            return held;
        }

        private async Task<IJSHandle> ReadAsync(IFrame frame, IJSHandle reader, object arguments)
        {
            var first = Interlocked.Increment(ref _reads) == 1;
            var stalled = first ? _stalled : null;
            var real = await reader.EvaluateHandleAsync(DocumentReader.ReadExpression, arguments);
            if (stalled == "evaluation")
            {
                await Gate.Task;
            }

            var held = new HeldHandle(real, stalled, Gate.Task, this, isCaptured: true);
            lock (Captured)
            {
                Captured.Add(held);
            }

            return held;
        }

        private async Task<byte[]> CaptureAsync(IPage page, PageScreenshotOptions options)
        {
            Interlocked.Increment(ref _screenshots);
            if (ScreenshotFailure is { } failure)
            {
                throw failure;
            }

            if (HoldScreenshot)
            {
                await Gate.Task;
            }

            return await page.ScreenshotAsync(options);
        }
    }

    /// <summary>
    /// The handle the reader returns (upstream's <c>captured</c>), or the in-page array of elements it holds (upstream's <c>elements</c>). Counts
    /// each call, holds the stage's reply once the real call has run, and never finishes disposal on request.
    /// </summary>
    private sealed class HeldHandle(IJSHandle inner, string? stalled, Task gate, Fixture owner, bool isCaptured)
        : IJSHandle
    {
        private int _disposals;
        private int _evaluations;
        private int _held;
        private int _properties;

        public int Disposals => Volatile.Read(ref _disposals);

        public int Evaluations => Volatile.Read(ref _evaluations);

        /// <summary>True once the real reply is in hand and held.</summary>
        public bool Held => Volatile.Read(ref _held) == 1;

        public int Properties => Volatile.Read(ref _properties);

        public async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref _disposals);
            if (owner.NeverDispose)
            {
                await new TaskCompletionSource().Task;
            }

            await inner.DisposeAsync();
        }

        public async Task<T> EvaluateAsync<T>(string expression, object? arg = null)
        {
            Interlocked.Increment(ref _evaluations);
            var value = await inner.EvaluateAsync<T>(expression, arg);
            if (isCaptured && stalled == "metadata")
            {
                Volatile.Write(ref _held, 1);
                await gate;
            }

            return value;
        }

        public async Task<IJSHandle> GetPropertyAsync(string propertyName)
        {
            Interlocked.Increment(ref _properties);
            var property = await inner.GetPropertyAsync(propertyName);
            if (isCaptured && stalled == "elements")
            {
                Volatile.Write(ref _held, 1);
                await gate;
            }

            return isCaptured ? owner.Track(property) : property;
        }

        public Task<System.Text.Json.JsonElement?> EvaluateAsync(string expression, object? arg = null) =>
            inner.EvaluateAsync(expression, arg);

        public Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null) =>
            inner.EvaluateHandleAsync(expression, arg);

        public Task<Dictionary<string, IJSHandle>> GetPropertiesAsync() => inner.GetPropertiesAsync();

        public Task<System.Text.Json.JsonElement?> JsonValueAsync() => inner.JsonValueAsync();

        public Task<T> JsonValueAsync<T>() => inner.JsonValueAsync<T>();

        public IElementHandle? AsElement() => inner.AsElement();
    }
}
