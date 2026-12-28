// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Engine;

/// <summary>The helpers of upstream's <c>engine.test.ts</c>: <c>started</c>, <c>call</c>, and the runtimes its <c>afterEach</c> disposes.</summary>
public abstract class EngineTestBase : SurfaceTestBase
{
    private readonly List<EngineWorker> _workers = [];

    internal static EngineCall Call(CancellationToken signal = default) =>
        new(signal, TimeSpan.FromSeconds(10), OperationOrigin.Test);

    internal static EngineDisposeOptions Disposing() => new() { Timeout = TimeSpan.FromSeconds(2) };

    internal static EngineStartOptions<DesktopWorkerData> Starting(List<string> notices) =>
        new()
        {
            ProjectRoot = Directory.GetCurrentDirectory(),
            App = new EngineAppInfo { BundleId = "dev.e2e.spike.form" },
            OnEvent = notice => notices.Add(notice.Message),
        };

    internal static Task<EngineSessionHandle> Open(EngineWorker worker, EngineOpenOptions? options = null)
    {
        try
        {
            return worker.Open(options ?? new EngineOpenOptions());
        }
        catch (Exception refused)
        {
            return Task.FromException<EngineSessionHandle>(refused);
        }
    }

    /// <summary>A screen to hand <c>Extend</c>, whose members are not called through it.</summary>
    internal static E2E.Screen Focused() =>
        new WindowScreen(
            new LocatorEngine(
                new LocatorEngineOptions
                {
                    Observe = _ => throw new NotSupportedException(),
                    Locate = (_, _, _) => throw new NotSupportedException(),
                    Perform = (_, _, _, _) => throw new NotSupportedException(),
                    Cancellation = () => CancellationToken.None,
                    ActionTimeout = TimeSpan.FromSeconds(5),
                    AssertionTimeout = TimeSpan.FromSeconds(5),
                }
            ),
            () => { },
            null,
            (_, _, _) => throw new NotSupportedException()
        );

    internal async Task<(EngineWorker Worker, FakeDriver Fake, List<string> Notices)> Started(
        FakeDriver? fake = null,
        DesktopOptions? options = null
    )
    {
        var driver = fake ?? NewFake(new Scenario { ["snapshot"] = [SnapshotAnswer("macos/sign-in-form")] });
        var engine = DesktopEngine.Create(
            options ?? new DesktopOptions { Settle = false },
            () => driver,
            new DesktopHost("darwin")
        );
        var notices = new List<string>();
        var worker = await engine.Start!(Starting(notices) with { OnEvent = notice => Note(notice.Message) });
        _workers.Add(worker);
        return (worker, driver, notices);

        void Note(string line)
        {
            notices.Add(line);
            Logs.Add(line);
        }
    }

    public override async Task DisposeAsync()
    {
        foreach (var worker in _workers)
        {
            try
            {
                await worker.Dispose(Disposing());
            }
            catch (Exception cause)
            {
                // As upstream's `.catch(() => undefined)`: the test's own assertion is the failure to report.
                Logs.Add($"dispose after the test: {cause.Message}");
            }
        }

        _workers.Clear();
        await base.DisposeAsync();
    }
}
