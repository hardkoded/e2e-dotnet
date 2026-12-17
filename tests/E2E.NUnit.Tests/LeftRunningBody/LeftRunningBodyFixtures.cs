// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;

namespace E2E.NUnit.Tests.LeftRunningBody;

/// <summary>
/// What a body that returns leaving work running does in the teardown (.NET-only: upstream's runner wraps the body in
/// its poll scope in <c>execute.ts</c>; here the NUnit wrapper that runs the test method does). The teardown releases
/// the leftover work and waits for it: the teardown itself can still drive the app, the leftover work cannot.
/// Explicit, so a normal run never starts it; <see cref="LeftRunningBodyTests"/> runs it in a runner of its own.
/// </summary>
[Explicit("Run by LeftRunningBodyTests")]
public sealed class LeftRunningBodyFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    private static TaskCompletionSource _started = NewSignal();

    private static TaskCompletionSource _release = NewSignal();

    private static TaskCompletionSource _done = NewSignal();

    /// <summary>What the leftover work's late call did: <c>opened</c> when it reached the app, else the failure it got.</summary>
    public static string? LateOutcome;

    /// <summary>Whether the teardown drove the app before releasing the leftover work.</summary>
    public static bool TeardownDroveApp;

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Fresh signals for the next nested run (the nested runner shares this process).</summary>
    public static void Reset()
    {
        _started = NewSignal();
        _release = NewSignal();
        _done = NewSignal();
        LateOutcome = null;
        TeardownDroveApp = false;
    }

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task The_body_leaves_a_task_running()
    {
        var leftover = Task.Run(async () =>
        {
            _started.TrySetResult();
            await _release.Task;
            try
            {
                await Screen.NavigateAsync("/browser");
                LateOutcome = "opened";
            }
            catch (Exception ex)
            {
                LateOutcome = (ex as TestException)?.Code ?? ex.GetType().Name;
            }
            finally
            {
                _done.TrySetResult();
            }
        });
        _ = leftover;
        await _started.Task;
    }

    [TearDown]
    public async Task ReleaseLeftoverAsync()
    {
        await Screen.NavigateAsync("/");
        TeardownDroveApp = true;
        _release.TrySetResult();
        await _done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
