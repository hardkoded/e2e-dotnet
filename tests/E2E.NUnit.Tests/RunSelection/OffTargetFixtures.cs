// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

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

// No [Test] on the member: e2e mcp's collection reads every test of the assembly, and would refuse the run for this one.
[Serial]
public sealed class OverridingSerialFixture : E2ETest
{
    [Targets("web")]
    public void Serial_overrides() { }
}
