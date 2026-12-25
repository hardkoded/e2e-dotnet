// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Config;

/// <summary>The <c>describe('target needs')</c> cases of upstream's <c>config.test.ts</c> (e2e-inc/e2e#3223).</summary>
public sealed class TargetNeedsConfigTests
{
    [Fact]
    public void Keeps_the_services_a_target_needs_in_the_order_it_lists_them_and_an_empty_list_for_a_target_that_lists_none()
    {
        var config = Parse(
            """
            {
              "targets": [
                { "name": "web", "needs": { "payments": true, "email": true } },
                { "name": "ios" },
                { "name": "android", "needs": {} }
              ]
            }
            """
        );

        string[][] expected =
        [
            ["payments", "email"],
            [],
            [],
        ];
        Assert.Equal(expected, config.Targets.Select(target => target.Needs.ToArray()));
    }

    [Fact]
    public void Accepts_a_service_that_starts_on_its_own()
    {
        var config = Parse(
                """
                { "targets": [{ "name": "web", "needs": { "email": true } }] }
                """
            )
            .WithService("email", Always());

        Assert.Equal(["email"], Assert.Single(config.Targets).Needs);
        ResolvedConfig.CheckTargetNeeds(config);
    }

    [Fact]
    public void Partial_Orders_services_after_their_dependencies_and_otherwise_by_key_order_dropping_undefined_entries()
    {
        var backend = Define.DefineService(_ => Yielding(), autoStart: false);
        var seed = Define.DefineService(
            _ => Yielding(),
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var mailbox = Define.DefineService(_ => Yielding());

        // A null entry is not registered, where upstream's `undefined` one is dropped as the config resolves.
        var config = Parse("""{ "targets": [{ "name": "web" }] }""")
            .WithService("disabled", null)
            .WithService("seed", seed)
            .WithService("mailbox", mailbox)
            .WithService("backend", backend);

        var services = ResolvedServices.Resolve(config.ServiceEntries);

        Assert.Equal(["mailbox", "backend", "seed"], services.Select(entry => entry.Name));
        Assert.Equal(
            [
                [],
                [],
                ["backend"],
            ],
            services.Select(entry => entry.Needs.ToArray())
        );
    }

    private static async IAsyncEnumerable<object> Yielding()
    {
        await Task.Yield();
        yield return new object();
    }

    [Fact]
    public void Refuses_needs_that_are_not_an_object()
    {
        foreach (var needs in new[] { "\"email\"", "3", "[\"email\"]" })
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                Parse("{\"targets\":[{\"name\":\"web\",\"needs\":" + needs + "}]}")
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains("targets[0].needs must be an object of services", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("""{ "": true }""", "needs \"\", which is not a service")]
    [InlineData("""{ "emial": true }""", "needs \"emial\", which is not a service")]
    [InlineData("""{ "sms": true }""", "needs \"sms\", which is not a service")]
    [InlineData("""{ "disabled": true }""", "needs \"disabled\", which is not a service")]
    public void Refuses_needs(string needs, string message)
    {
        var config = Parse("{\"targets\":[{\"name\":\"web\",\"needs\":" + needs + "}]}").WithService("email", Always());

        var error = Assert.Throws<ConfigurationException>(() => ResolvedConfig.CheckTargetNeeds(config));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_needs_in_a_config_without_services_naming_the_target_by_its_index_before_it_has_a_name()
    {
        var config = Parse("""{ "targets": [{ "needs": { "email": true } }] }""");
        var error = Assert.Throws<ConfigurationException>(() => ResolvedConfig.CheckTargetNeeds(config));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("needs \"email\", which is not a service", error.Message, StringComparison.Ordinal);

        var invalid = Assert.Throws<ConfigurationException>(() => Parse("""{ "targets": [{ "needs": [1] }] }"""));
        Assert.Equal("INVALID_CONFIG", invalid.Code);
        Assert.Contains("targets[0].needs must be an object of services", invalid.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_the_config_digest_and_with_it_the_replay_cache_when_a_target_lists_needs()
    {
        var without = Parse("""{ "targets": [{ "name": "web" }] }""");
        var with = Parse("""{ "targets": [{ "name": "web", "needs": { "email": true } }] }""");

        Assert.Equal(ResolvedConfig.ComputeConfigDigest(without), ResolvedConfig.ComputeConfigDigest(with));
    }

    private static E2EConfig Parse(string json) =>
        E2EConfig.Parse(json, Directory.CreateTempSubdirectory("e2e-config-needs-").FullName, _ => null);

    private static Service Always() => Define.DefineService(_ => Once());

    private static async IAsyncEnumerable<object> Once()
    {
        await Task.Yield();
        yield return new object();
    }
}
