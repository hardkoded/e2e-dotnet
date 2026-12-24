// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.PreparedWorkers;

/// <summary>
/// Upstream: packages/e2e/tests/unit/prepared-workers.test.ts, <c>describe('PreparedEngines.dispose')</c>. The port prepares through
/// <see cref="PreparedEngines.PrepareWorkersAsync{TWorkerData}"/>, which registers the dispose that <see cref="PreparedEngines.DisposeAsync"/> runs.
/// </summary>
public sealed class PreparedEnginesDisposeTests
{
    private static async Task<PreparedEngines> Prepared(Func<EngineDisposeOptions, Task> dispose)
    {
        var engines = new PreparedEngines();
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "leasing",
            Version = "1.0.0",
            Platform = "leasing",
            Prepare = _ => Task.FromResult(new EnginePrepareResult<object?> { Dispose = dispose }),
        };
        await engines.PrepareWorkersAsync(
            engine,
            new EnginePrepareOptions
            {
                RunId = "run",
                TargetName = "web",
                ProjectRoot = "/tmp/project",
                MaxWorkers = 1,
                OnNotice = _ => { },
            }
        );
        return engines;
    }

    private static Task<PreparedEngines> PreparedOnSignal(Func<CancellationToken, Task> dispose) =>
        Prepared(options => dispose(options.Signal));

    [Fact]
    public async Task Aborts_the_dispose_signal_at_the_deadline_so_a_dispose_that_settles_on_it_reports_its_own_failure()
    {
        var signal = CancellationToken.None;
        var engines = await Prepared(options =>
        {
            signal = options.Signal;
            var settled = new TaskCompletionSource();
            options.Signal.Register(() =>
                settled.SetException(new InvalidOperationException("farm did not release browser lease-1 within 300ms"))
            );
            return settled.Task;
        });
        var failures = new List<Exception>();

        await engines.DisposeAsync(
            new PreparedDisposeScope { Timeout = TimeSpan.FromMilliseconds(300), OnFailure = failures.Add }
        );

        var failure = Assert.Single(failures);
        Assert.Contains("farm did not release browser lease-1 within 300ms", failure.Message, StringComparison.Ordinal);
        Assert.True(signal.IsCancellationRequested);
    }

    [Fact]
    public async Task Aborts_the_dispose_signal_as_soon_as_dispose_rejects_so_work_it_started_stops_before_the_deadline()
    {
        var signal = CancellationToken.None;
        var engines = await Prepared(options =>
        {
            signal = options.Signal;
            throw new InvalidOperationException("farm refused release");
        });
        var failures = new List<Exception>();

        await engines.DisposeAsync(
            new PreparedDisposeScope { Timeout = TimeSpan.FromSeconds(60), OnFailure = failures.Add }
        );

        var failure = Assert.Single(failures);
        Assert.Contains("farm refused release", failure.Message, StringComparison.Ordinal);
        Assert.True(signal.IsCancellationRequested);
    }

    [Fact]
    public async Task Reports_CLEANUP_TIMEOUT_for_a_dispose_that_rethrows_its_aborted_signal_at_the_deadline()
    {
        var engines = await PreparedOnSignal(async signal =>
        {
            await Task.Delay(Timeout.Infinite, signal);
        });
        var failures = new List<Exception>();

        await engines.DisposeAsync(
            new PreparedDisposeScope { Timeout = TimeSpan.FromMilliseconds(50), OnFailure = failures.Add }
        );

        var failure = Assert.IsType<EngineException>(Assert.Single(failures));
        Assert.Equal("CLEANUP_TIMEOUT", failure.Code);
        Assert.Contains(
            "releasing what engine leasing prepared for target \"web\" timed out",
            failure.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Abandons_a_dispose_that_ignores_its_signal_with_CLEANUP_TIMEOUT()
    {
        var engines = await PreparedOnSignal(_ => new TaskCompletionSource().Task);
        var failures = new List<Exception>();

        await engines.DisposeAsync(
            new PreparedDisposeScope { Timeout = TimeSpan.FromMilliseconds(50), OnFailure = failures.Add }
        );

        var failure = Assert.IsType<EngineException>(Assert.Single(failures));
        Assert.Equal("CLEANUP_TIMEOUT", failure.Code);
        Assert.Contains(
            "releasing what engine leasing prepared for target \"web\" timed out",
            failure.Message,
            StringComparison.Ordinal
        );
    }
}
