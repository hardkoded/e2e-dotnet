// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;

namespace E2E.NUnit.Tests.TestSlow;

/// <summary>Where each fixture's attempts and <c>report.json</c> go, so a test reads the report of the run it started.</summary>
internal static class TestSlowResults
{
    private static readonly string Root = Path.Combine(
        Path.GetTempPath(),
        "e2e-test-slow-" + Guid.NewGuid().ToString("N")
    );

    /// <summary>The <c>results</c> directory of the run of <paramref name="fixture"/>; <c>report.json</c> is its sibling.</summary>
    public static string Of(Type fixture) => Path.Combine(Root, fixture.Name, "results");

    public static string ReportOf(Type fixture) => Path.Combine(Path.GetDirectoryName(Of(fixture))!, "report.json");

    /// <summary>A marker file of the run of <paramref name="fixture"/>: what upstream's fixtures write to tell a retry from the first attempt.</summary>
    public static string MarkerOf(Type fixture, string name) => Path.Combine(Root, fixture.Name, name);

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
        await Screen.NavigateAsync("/");
    }
}

/// <summary>The tests of <c>describe('test.slow')</c> that run with the fixture's 4 s timeout.</summary>
[Explicit("Run by TestSlowTests")]
public sealed class SlowFixture : TestSlowFixtureBase
{
    [Test]
    public async Task Slow_outlasts_its_own_timeout()
    {
        Slow();
        await SleepThenCallAsync(6);
    }

    [Test]
    public async Task Slow_slows_an_attempt_once()
    {
        Slow();
        Slow();
        await SleepThenCallAsync(14);
    }

    [Test]
    public async Task Slow_is_replaced_by_a_later_SetTimeout()
    {
        Slow();
        SetTimeout(TimeSpan.FromSeconds(3));
        Slow();
        await SleepThenCallAsync(10);
    }

    [Test]
    public async Task Slow_times_out_without_it() => await SleepThenCallAsync(6);

    [Test]
    public async Task Slow_leaves_the_timeout_on_a_false_condition()
    {
        Slow(false, "only on CI");
        await SleepThenCallAsync(6);
    }

    [Test]
    public async Task Slow_takes_a_condition_and_a_reason()
    {
        Slow(true, "imports a large file");
        await SleepThenCallAsync(6);
    }

    [Test]
    public async Task Slow_triples_the_timeout_in_force()
    {
        SetTimeout(TimeSpan.FromSeconds(3));
        Slow();
        await SleepThenCallAsync(10);
    }
}

/// <summary><c>describe('slowed from beforeEach')</c>.</summary>
[Explicit("Run by TestSlowTests")]
public sealed class SlowedFromBeforeEachFixture : TestSlowFixtureBase
{
    [SetUp]
    public void SlowTheTest() => Slow();

    [Test]
    public async Task Slow_outlasts_its_own_timeout_too() => await SleepThenCallAsync(6);

    [Test]
    public async Task Slow_is_slowed_once()
    {
        Slow();
        await SleepThenCallAsync(14);
    }
}

/// <summary><c>describe('from afterEach')</c>.</summary>
[Explicit("Run by TestSlowTests")]
public sealed class SlowFromAfterEachFixture : TestSlowFixtureBase
{
    [TearDown]
    public void SlowTheTest() => Slow();

    [Test]
    public void Slow_is_refused() { }
}

/// <summary><c>describe('from afterEach after the body slowed')</c>.</summary>
[Explicit("Run by TestSlowTests")]
public sealed class SlowFromAfterEachAfterBodyFixture : TestSlowFixtureBase
{
    [TearDown]
    public void SlowTheTest() => Slow();

    [Test]
    public void Slow_is_refused_too() => Slow();
}

/// <summary>The retry tests of <c>test-slow.test.ts</c>. <c>[Retry(1)]</c> is NUnit's retry policy, standing for upstream's <c>retries: 1</c>.</summary>
[Explicit("Run by TestSlowTests")]
public sealed class SlowRetriesFixture : TestSlowFixtureBase
{
    [Test]
    [Retry(2)]
    public async Task Slow_slows_a_retry_again()
    {
        Slow();
        var marker = TestSlowResults.MarkerOf(GetType(), "slowed-retry.marker");
        if (!File.Exists(marker))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, "");
            Assert.Fail("first attempt fails");
        }

        // Past the 4 s option, inside the retry's own tripled 12 s.
        await SleepThenCallAsync(6);
    }

    [Test]
    [Retry(2)]
    public async Task Slow_starts_a_retry_from_its_own_timeout()
    {
        var marker = TestSlowResults.MarkerOf(GetType(), "retried.marker");
        if (!File.Exists(marker))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, "");
            Slow();
            Assert.Fail("first attempt fails");
        }

        await SleepThenCallAsync(14);
    }
}
