// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;

namespace E2E.XUnit.V3.Tests.LeftRunningBody;

/// <summary>Where the fixture's run puts its report and its outcome marker, handed to the nested process through the environment.</summary>
internal static class LeftRunningResults
{
    private const string RootVariable = "E2E_LEFT_RUNNING_ROOT";

    // The nested run is a process of its own: it finds the directory its parent chose through the environment it inherits.
    private static readonly string Root = ChooseRoot();

    private static string ChooseRoot()
    {
        var inherited = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(inherited))
        {
            return inherited;
        }

        var root = Path.Combine(Path.GetTempPath(), "e2e-left-running-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(RootVariable, root);
        return root;
    }

    /// <summary>The <c>results</c> directory of the fixture's run; <c>report.json</c> is its sibling.</summary>
    public static string Of(Type fixture) => Path.Combine(Root, fixture.Name, "results");

    /// <summary>The file the fixture's teardown writes the leftover work's outcome to.</summary>
    public static string OutcomePath => Path.Combine(Root, "outcome.txt");

    /// <summary>Chooses the directory, which hands it to a nested process started afterwards.</summary>
    public static void Prepare() => _ = Root;

    public static void Clear()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

/// <summary>
/// What a body that returns leaving work running does in the teardown (.NET-only: upstream's runner wraps the body in
/// its poll scope in <c>execute.ts</c>; here the xUnit before/after attribute names the scope in the body's flow).
/// The teardown (<see cref="DisposeAsync"/>) releases the leftover work and waits for it: the teardown itself can
/// still drive the app, the leftover work cannot. Explicit, so a normal run never starts it;
/// <see cref="LeftRunningBodyTests"/> runs it in a process of its own.
/// </summary>
public sealed class LeftRunningBodyFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private string? _lateOutcome;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override string? ResultsDirectory => LeftRunningResults.Of(GetType());

    [Fact(Explicit = true)]
    public async Task The_body_leaves_a_task_running()
    {
        var leftover = Task.Run(async () =>
        {
            _started.TrySetResult();
            await _release.Task;
            try
            {
                await Screen.NavigateAsync("/browser");
                _lateOutcome = "opened";
            }
            catch (Exception ex)
            {
                _lateOutcome = (ex as TestException)?.Code ?? ex.GetType().Name;
            }
            finally
            {
                _done.TrySetResult();
            }
        });
        _ = leftover;
        await _started.Task;
    }

    public override async ValueTask DisposeAsync()
    {
        var teardownDroveApp = false;
        try
        {
            await Screen.NavigateAsync("/");
            teardownDroveApp = true;
            _release.TrySetResult();
            await _done.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Directory.CreateDirectory(Path.GetDirectoryName(LeftRunningResults.OutcomePath)!);
            await File.WriteAllTextAsync(
                LeftRunningResults.OutcomePath,
                _lateOutcome + Environment.NewLine + teardownDroveApp
            );
        }
        finally
        {
            await base.DisposeAsync();
        }
    }
}
