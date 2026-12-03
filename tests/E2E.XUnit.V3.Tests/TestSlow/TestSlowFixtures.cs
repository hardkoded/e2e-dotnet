// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.XUnit.V3.Tests.TestSlow;

/// <summary>Where each fixture's attempts and <c>report.json</c> go, so a test reads the report of the run it started.</summary>
internal static class TestSlowResults
{
    private const string RootVariable = "E2E_TEST_SLOW_ROOT";

    // The nested run is a process of its own: it finds the directory its parent chose through the environment it inherits.
    private static readonly string Root = ChooseRoot();

    private static string ChooseRoot()
    {
        var inherited = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(inherited))
        {
            return inherited;
        }

        var root = Path.Combine(Path.GetTempPath(), "e2e-test-slow-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(RootVariable, root);
        return root;
    }

    /// <summary>The <c>results</c> directory of the run of <paramref name="fixture"/>; <c>report.json</c> is its sibling.</summary>
    public static string Of(Type fixture) => Path.Combine(Root, fixture.Name, "results");

    public static string ReportOf(Type fixture) => Path.Combine(Path.GetDirectoryName(Of(fixture))!, "report.json");

    /// <summary>A marker file of the run of <paramref name="fixture"/>: what upstream's fixtures write to tell a retry from the first attempt.</summary>
    public static string MarkerOf(Type fixture, string name) => Path.Combine(Root, fixture.Name, name);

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
/// A base for the fixtures of <c>test-slow.test.ts</c>: explicit, so a normal run never starts them. The port's clock starts before the engine launches,
/// so every timeout is longer than upstream's (4 s for 300 ms), and each body sleeps past it.
/// </summary>
public abstract class TestSlowFixtureBase : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override string? ResultsDirectory => TestSlowResults.Of(GetType());

    protected override TimeSpan TestTimeout => TimeSpan.FromSeconds(4);

    /// <summary>Sleeps, then makes a call the timeout in force can cut.</summary>
    protected async Task SleepThenCallAsync(int seconds)
    {
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        await App.OpenAsync("/");
    }
}

/// <summary>The tests of <c>describe('test.slow')</c> that run with the fixture's 4 s timeout.</summary>
public sealed class SlowFixture : TestSlowFixtureBase
{
    [Fact(Explicit = true)]
    public async Task Slow_outlasts_its_own_timeout()
    {
        Slow();
        await SleepThenCallAsync(6);
    }

    [Fact(Explicit = true)]
    public async Task Slow_slows_an_attempt_once()
    {
        Slow();
        Slow();
        await SleepThenCallAsync(14);
    }

    [Fact(Explicit = true)]
    public async Task Slow_is_replaced_by_a_later_SetTimeout()
    {
        Slow();
        SetTimeout(TimeSpan.FromSeconds(3));
        Slow();
        await SleepThenCallAsync(10);
    }

    [Fact(Explicit = true)]
    public async Task Slow_times_out_without_it() => await SleepThenCallAsync(6);

    [Fact(Explicit = true)]
    public async Task Slow_leaves_the_timeout_on_a_false_condition()
    {
        Slow(false, "only on CI");
        await SleepThenCallAsync(6);
    }

    [Fact(Explicit = true)]
    public async Task Slow_takes_a_condition_and_a_reason()
    {
        Slow(true, "imports a large file");
        await SleepThenCallAsync(6);
    }

    [Fact(Explicit = true)]
    public async Task Slow_triples_the_timeout_in_force()
    {
        SetTimeout(TimeSpan.FromSeconds(3));
        Slow();
        await SleepThenCallAsync(10);
    }
}

/// <summary><c>describe('slowed from beforeEach')</c>.</summary>
public sealed class SlowedFromBeforeEachFixture : TestSlowFixtureBase
{
    // Not async around the base call: the base reserves the session slot in the flow of its caller.
    public override ValueTask InitializeAsync()
    {
        var started = base.InitializeAsync();
        return new ValueTask(SlowAfterAsync(started));
    }

    private async Task SlowAfterAsync(ValueTask started)
    {
        await started;
        Slow();
    }

    [Fact(Explicit = true)]
    public async Task Slow_outlasts_its_own_timeout_too() => await SleepThenCallAsync(6);
}

/// <summary><c>describe('slowed from beforeEach and the body')</c>.</summary>
public sealed class SlowedFromBeforeEachAndBodyFixture : TestSlowFixtureBase
{
    // Not async around the base call: the base reserves the session slot in the flow of its caller.
    public override ValueTask InitializeAsync()
    {
        var started = base.InitializeAsync();
        return new ValueTask(SlowAfterAsync(started));
    }

    private async Task SlowAfterAsync(ValueTask started)
    {
        await started;
        Slow();
    }

    [Fact(Explicit = true)]
    public async Task Slow_is_slowed_once()
    {
        Slow();
        await SleepThenCallAsync(14);
    }
}

/// <summary><c>describe('from afterEach')</c>.</summary>
public sealed class SlowFromAfterEachFixture : TestSlowFixtureBase
{
    public override async ValueTask DisposeAsync()
    {
        try
        {
            Slow();
        }
        finally
        {
            await base.DisposeAsync();
        }
    }

    [Fact(Explicit = true)]
    public void Slow_is_refused() { }
}

/// <summary><c>describe('from afterEach after the body slowed')</c>.</summary>
public sealed class SlowFromAfterEachAfterBodyFixture : TestSlowFixtureBase
{
    public override async ValueTask DisposeAsync()
    {
        try
        {
            Slow();
        }
        finally
        {
            await base.DisposeAsync();
        }
    }

    [Fact(Explicit = true)]
    public void Slow_is_refused_too() => Slow();
}
