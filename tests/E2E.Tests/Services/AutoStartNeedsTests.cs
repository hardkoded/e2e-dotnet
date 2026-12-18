// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Services;

/// <summary>
/// The port of upstream's <c>neededServices</c> and the target service visibility of e2e-inc/e2e#3223: a service with
/// <c>autoStart: false</c> starts only when a target lists it in <c>needs</c>, and only the targets that list it see its value.
/// </summary>
public sealed class AutoStartNeedsTests
{
    private static Service Yielding() => Define.DefineService(_ => Once());

    private static Service NotAutoStarting() => Define.DefineService(_ => Once(), null, null, false);

    private static async IAsyncEnumerable<object> Once()
    {
        await Task.Yield();
        yield return new object();
    }

    private static TargetConfig Target(params string[] needs) =>
        new()
        {
            Name = "web",
            Platform = "web",
            App = new AppConfig(),
            Needs = needs,
        };

    [Fact]
    public void NeededServices_Starts_only_the_services_a_target_needs()
    {
        var entries = new List<(string Name, Service Service)> { ("alpha", Yielding()), ("beta", NotAutoStarting()) };
        var targets = new List<TargetConfig> { Target() };
        var needed = NeededServices.Of(entries, targets);
        Assert.Equal(["alpha"], needed.Select(entry => entry.Name));
    }

    [Fact]
    public void NeededServices_Starts_a_service_a_target_needs_even_when_it_does_not_start_on_its_own()
    {
        var entries = new List<(string Name, Service Service)> { ("alpha", Yielding()), ("beta", NotAutoStarting()) };
        var targets = new List<TargetConfig> { Target("beta") };
        var needed = NeededServices.Of(entries, targets);
        Assert.Equal(["alpha", "beta"], needed.Select(entry => entry.Name));
    }

    [Fact]
    public void TargetServiceValues_Keeps_only_the_services_a_target_sees()
    {
        var alpha = Yielding();
        var beta = NotAutoStarting();
        var values = new ServiceValues(
            new Dictionary<string, object> { ["alpha"] = new object(), ["beta"] = new object() }
        );
        var target = Target();
        var seen = TargetServiceValues.Of(
            values,
            new List<(string Name, Service Service)> { ("alpha", alpha), ("beta", beta) },
            target
        );
        Assert.Equal(["alpha"], seen.Keys.ToArray());
    }

    [Fact]
    public void TargetServiceValues_Keeps_a_needed_service_for_the_target_that_needs_it()
    {
        var alpha = Yielding();
        var beta = NotAutoStarting();
        var values = new ServiceValues(
            new Dictionary<string, object> { ["alpha"] = new object(), ["beta"] = new object() }
        );
        var target = Target("beta");
        var seen = TargetServiceValues.Of(
            values,
            new List<(string Name, Service Service)> { ("alpha", alpha), ("beta", beta) },
            target
        );
        Assert.Equal(["alpha", "beta"], seen.Keys.ToArray());
    }

    [Fact]
    public void Needs_IsRead_From_The_Config()
    {
        var config = E2EConfig.Parse(
            """ { "targets": [ { "name": "web", "needs": { "beta": true } } ] } """,
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            _ => null
        );
        var target = Assert.Single(config.Targets);
        Assert.Equal(["beta"], target.Needs);
    }

    [Fact]
    public void TargetServiceValues_Returns_the_same_instance_when_all_entries_are_visible()
    {
        var alpha = Yielding();
        var values = new ServiceValues(new Dictionary<string, object> { ["alpha"] = new object() });
        var entries = new List<(string Name, Service Service)> { ("alpha", alpha) };
        var target = Target();
        var seen = TargetServiceValues.Of(values, entries, target);
        Assert.Same(values, seen);
    }

    [Fact]
    public void CheckTargetNeeds_Rejects_a_need_that_is_not_a_service()
    {
        var config = E2EConfig
            .Parse("{}", Directory.CreateTempSubdirectory("e2e-services-").FullName, _ => null)
            .WithTarget(
                new TargetConfig
                {
                    Name = "web",
                    Platform = "web",
                    App = new AppConfig(),
                    Needs = ["missing"],
                }
            );
        var failure = Assert.Throws<ConfigurationException>(() => ResolvedConfig.CheckTargetNeeds(config));
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Contains("needs \"missing\"", failure.Message, StringComparison.Ordinal);
    }
}
