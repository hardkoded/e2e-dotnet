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
/// A base for the fixtures of <c>test-slow.test.ts</c>: explicit, so a normal run never starts them. The port's clock once started before the engine launched (it now starts after it, as upstream's does),
/// so every timeout is longer than upstream's (8 s for 300 ms), and each body sleeps past it.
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

    /// <summary>
    /// The fixture's timeout in seconds. The port's clock once started before the engine launched (it now starts after it, as upstream's does), so a launch that is slow (a loaded runner) uses up part of it; it
    /// is wide enough that no launch does, and every sleep and every expected timeout is a multiple of it.
    /// </summary>
    public const int BaseSeconds = 8;

    protected override TimeSpan TestTimeout => TimeSpan.FromSeconds(BaseSeconds);

    /// <summary>
    /// How long a test that must outlast <see cref="BaseSeconds"/> but still finish inside its tripled timeout sleeps: just past the base, so the launch that
    /// the clock also counts can take most of the tripled timeout (3 x 8 s - 9 s = 15 s) before the test runs out of time.
    /// </summary>
    public const int JustPastBaseSeconds = BaseSeconds + 1;

    /// <summary>Sleeps, then makes a call the timeout in force can cut.</summary>
    protected async Task SleepThenCallAsync(double seconds)
    {
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        await Screen.NavigateAsync("/");
    }
}

/// <summary>The tests of <c>describe('test.slow')</c> that run with the fixture's timeout (<see cref="TestSlowFixtureBase.BaseSeconds"/>).</summary>
public sealed class SlowFixture : TestSlowFixtureBase
{
    [Fact(Explicit = true)]
    public async Task Slow_outlasts_its_own_timeout()
    {
        Slow();
        await SleepThenCallAsync(JustPastBaseSeconds);
    }

    [Fact(Explicit = true)]
    public async Task Slow_slows_an_attempt_once()
    {
        Slow();
        Slow();
        await SleepThenCallAsync(BaseSeconds * 7 / 2);
    }

    [Fact(Explicit = true)]
    public async Task Slow_is_replaced_by_a_later_SetTimeout()
    {
        Slow();
        SetTimeout(TimeSpan.FromSeconds(BaseSeconds * 3 / 4));
        Slow();
        await SleepThenCallAsync(BaseSeconds * 5 / 2);
    }

    [Fact(Explicit = true)]
    public async Task Slow_times_out_without_it() => await SleepThenCallAsync(BaseSeconds * 3 / 2);

    [Fact(Explicit = true)]
    public async Task Slow_leaves_the_timeout_on_a_false_condition()
    {
        Slow(false, "only on CI");
        await SleepThenCallAsync(BaseSeconds * 3 / 2);
    }

    [Fact(Explicit = true)]
    public async Task Slow_takes_a_condition_and_a_reason()
    {
        Slow(true, "imports a large file");
        await SleepThenCallAsync(JustPastBaseSeconds);
    }

    [Fact(Explicit = true)]
    public async Task Slow_triples_the_timeout_in_force()
    {
        SetTimeout(TimeSpan.FromSeconds(BaseSeconds * 3 / 4));
        Slow();
        await SleepThenCallAsync(BaseSeconds * 5 / 2);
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
    public async Task Slow_outlasts_its_own_timeout_too() => await SleepThenCallAsync(JustPastBaseSeconds);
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
        await SleepThenCallAsync(BaseSeconds * 7 / 2);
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
