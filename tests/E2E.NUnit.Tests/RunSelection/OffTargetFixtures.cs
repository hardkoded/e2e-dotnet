// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.NUnit.Tests.RunSelection;

/// <summary>Where each fixture's <c>report.json</c> goes, so a test reads the report of the run it started.</summary>
internal static class OffTargetResults
{
    private static readonly string Root = Path.Combine(
        Path.GetTempPath(),
        "e2e-off-target-" + Guid.NewGuid().ToString("N")
    );

    public static readonly E2EConfig Config = E2EConfig.Parse(
        """
        {
          "cache": { "mode": "off" },
          "targets": [
            { "name": "web", "platform": "web", "app": { "url": "https://web.test" } },
            { "name": "other", "platform": "web", "app": { "url": "https://other.test" } }
          ]
        }
        """,
        AppContext.BaseDirectory,
        _ => null
    );

    /// <summary>The same two targets with every attempt's trace kept, so a test can read the directory each target's attempt wrote.</summary>
    public static readonly E2EConfig RunConfig = E2EConfig.Parse(
        """
        {
          "cache": { "mode": "off" },
          "trace": "on",
          "targets": [
            { "name": "web", "platform": "web", "app": { "url": "https://web.test" } },
            { "name": "other", "platform": "web", "app": { "url": "https://other.test" } }
          ]
        }
        """,
        AppContext.BaseDirectory,
        _ => null
    );

    /// <summary>The two targets with the output directory that holds the fixture's report, so <c>--last-failed</c> reads it.</summary>
    public static E2EConfig ReadingFrom(Type fixture) =>
        E2EConfig.Parse(
            $$"""
            {
              "cache": { "mode": "off" },
              "output": "{{fixture.Name}}",
              "targets": [
                { "name": "web", "platform": "web", "app": { "url": "https://web.test" } },
                { "name": "other", "platform": "web", "app": { "url": "https://other.test" } }
              ]
            }
            """,
            Root,
            _ => null
        );

    public static string Of(Type fixture) => Path.Combine(Root, fixture.Name, "results");

    public static string ReportOf(Type fixture) => Path.Combine(Root, fixture.Name, "report.json");

    public static void Clear()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

[Explicit("Run by OffTargetTests")]
public sealed class OffTargetFixture : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => "web";

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    [Test]
    [Platforms("ios")]
    public void Ios_only() => throw new InvalidOperationException("must never run");

    [Test]
    [Targets("other", "web")]
    public void Web_here() => Assert.Pass();

    [Test]
    [Targets("other")]
    public void Other_target_only() => throw new InvalidOperationException("must never run");

    [Test]
    [Fixme]
    [Platforms("ios")]
    public void Ios_only_fixme() => throw new InvalidOperationException("must never run");

    [Test]
    [Targets("wbe")]
    public void Unknown_target() => throw new InvalidOperationException("must never run");
}

// A fixture on the config's second target, so nothing about it can be judged from the run's own target.
[Explicit("Run by OffTargetTests")]
public sealed class SecondTargetFixture : E2ETest
{
    // Read from a field, so the run fixture has to construct the class to ask it.
    private readonly string _target = "other";

    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => _target;

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    [Test]
    public void Runs_here() => Assert.Pass();

    [Test]
    [Fixme]
    public void Fixme_here() => throw new InvalidOperationException("must never run");

    [Test]
    [Targets("web")]
    public void Kept_off() => throw new InvalidOperationException("must never run");
}

// A fixture NUnit builds once per target. Only the run fixture's placement and OffTargetTests read it; no test of it runs.
[Explicit("Read by OffTargetTests")]
[TestFixture("web")]
[TestFixture("other")]
[TestFixture("web")]
[TestFixture("never-asked", Ignore = "runs no test")]
public sealed class ArgumentTargetFixture(string target) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => target;

    [Test]
    public void Runs_on_both() => Assert.Pass();

    [Test]
    [Targets("web")]
    public void Web_only() => Assert.Pass();
}

// A generic fixture, whose type argument names its target.
[Explicit("Read by OffTargetTests")]
[TestFixture(typeof(string))]
[TestFixture(typeof(int))]
public sealed class GenericTargetFixture<T> : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => typeof(T) == typeof(int) ? "other" : "web";

    [Test]
    public void Runs_generic() => Assert.Pass();
}

[Explicit("Read by OffTargetTests")]
[TestFixtureSource(nameof(Targets))]
public sealed class SourcedTargetFixture(string target) : E2ETest
{
    private static readonly string[] Targets = ["other"];

    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => target;

    [Test]
    public void Runs_sourced() => Assert.Pass();
}

[Explicit("Read by OffTargetTests")]
[TestFixture("web")]
public class BaseTargetFixture(string target) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => target;

    [Test]
    public void Inherited() => Assert.Pass();
}

// Its own [TestFixture] replaces the base one, as NUnit has it.
[Explicit("Read by OffTargetTests")]
[TestFixture("other")]
public sealed class DerivedTargetFixture(string target) : BaseTargetFixture(target);

// One of its instances cannot be built to be asked, so the other does not say where the test runs.
[Explicit("Read by OffTargetTests")]
[TestFixture("web")]
[TestFixture("throws")]
public sealed class HalfReadableTargetFixture : E2ETest
{
    private readonly string _target;

    public HalfReadableTargetFixture(string target) =>
        _target = target == "throws" ? throw new InvalidOperationException(target) : target;

    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => _target;

    [Test]
    public void Unplaced() => Assert.Pass();
}

// Both instances are on one target; the argument picks the engine, so its platform.
[Explicit("Read by OffTargetTests")]
[TestFixture("web")]
[TestFixture("ios")]
public sealed class PlatformArgumentFixture(string platform) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => "web";

    protected override IEngineDefinition? CreateEngineDefinition() =>
        DocumentEngine.Create(new DocumentWorld()) with
        {
            Platform = platform,
        };

    [Test]
    [Platforms("ios")]
    public void Runs_on_ios() => Assert.Pass();
}

[Explicit("Run by OffTargetTests")]
[Serial]
[Platforms("ios")]
public sealed class OffTargetSerialFixture : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => "web";

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    [Test]
    public void Serial_member() => throw new InvalidOperationException("must never run");
}

[Explicit("Run by OffTargetTests")]
public sealed class OffTargetConsumerFixture : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => "web";

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    [E2ESetup("off-target setup", Saves = ["off-target session"])]
    [Platforms("ios")]
    public void Off_target_setup() => throw new InvalidOperationException("must never run");

    [Test]
    [E2ESession("off-target session")]
    public void Consumes() => throw new InvalidOperationException("must never run");
}

// A fixture NUnit builds once per target and runs its test on each: each instance keeps its own report row and trace.
[Explicit("Run by OffTargetTests")]
[TestFixture("web")]
[TestFixture("other")]
public sealed class TwoTargetRunFixture(string target) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.RunConfig;

    protected override string TargetName => target;

    // One title for both instances, so without target scoping their result and trace directory would be the same.
    protected override string CacheTitle(global::NUnit.Framework.TestContext.TestAdapter test) =>
        typeof(TwoTargetRunFixture).FullName + "." + nameof(Passes_on_both);

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    protected override IEngineDefinition? CreateEngineDefinition() =>
        DocumentEngine.Create(new DocumentWorld()) with
        {
            Platform = "web",
        };

    [Test]
    public void Passes_on_both() => Assert.Pass();
}

// A fixture NUnit builds once per target whose only test is registered fixme: the run reports it once for each target.
[Explicit("Run by OffTargetTests")]
[TestFixture("web")]
[TestFixture("other")]
public sealed class FixmeTargetFixture(string target) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => target;

    [Test]
    [Fixme]
    public void Not_ready() => throw new InvalidOperationException("must never run");
}

// A fixture NUnit builds once per target, whose test passes on web and fails on the other.
[Explicit("Run by OffTargetTests")]
[TestFixture("web")]
[TestFixture("other")]
public sealed class PartlyLeftOutFixture(string target) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => target;

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    protected override IEngineDefinition? CreateEngineDefinition() =>
        DocumentEngine.Create(new DocumentWorld()) with
        {
            Platform = "web",
        };

    [Test]
    public void Passes_on_web_only() => Assert.That(TargetName, Is.EqualTo("web"));
}

// A fixture NUnit builds once per target, but one instance cannot be built, so the test is unplaced; its test passes on web only.
[Explicit("Run by OffTargetTests")]
[TestFixture("web")]
[TestFixture("other")]
[TestFixture("throws")]
public sealed class UnplacedLeftOutFixture : E2ETest
{
    private readonly string _target;

    public UnplacedLeftOutFixture(string target) =>
        _target = target == "throws" ? throw new InvalidOperationException(target) : target;

    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => _target;

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    protected override IEngineDefinition? CreateEngineDefinition() =>
        DocumentEngine.Create(new DocumentWorld()) with
        {
            Platform = "web",
        };

    [Test]
    public void Only_on_web() => Assert.That(TargetName, Is.EqualTo("web"));
}

// A fixture built with an argument, whose left-out test has a case per row.
[Explicit("Run by OffTargetTests")]
[TestFixture("web")]
public sealed class TitledLeftOutFixture(string target) : E2ETest
{
    protected override E2EConfig Config => OffTargetResults.Config;

    protected override string TargetName => target;

    protected override string? ResultsDirectory => OffTargetResults.Of(GetType());

    [TestCase(1)]
    [TestCase(2)]
    [Fixme]
    public void Not_ready_case(int number) => throw new InvalidOperationException($"case {number} must never run");
}

// No [Test] on the member: e2e mcp's collection reads every test of the assembly, and would refuse the run for this one.
[Serial]
public sealed class OverridingSerialFixture : E2ETest
{
    [Targets("web")]
    public void Serial_overrides() { }
}
