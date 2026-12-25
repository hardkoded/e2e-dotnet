// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;
using E2E.Mobile.DevFlow;
using Targets = E2E.Cli.DeviceTargets;

namespace E2E.Cli.Tests.HostedProviderChoice;

/// <summary>.NET-only: upstream's config holds the provider itself, so it has no code that makes one from an environment variable.</summary>
public sealed class DeviceTargetsTests
{
    private static readonly TargetConfig Target = new()
    {
        Name = "shop",
        Platform = "ios",
        App = new AppConfig { BundleId = "com.example.shop" },
    };

    private static Func<string, string?> Environment(params (string Name, string Value)[] variables) =>
        name => variables.Where(variable => variable.Name == name).Select(variable => variable.Value).FirstOrDefault();

    private static MobileOptions OptionsOf(E2E.Engine.Engine<MobileWorkerData> engine) =>
        MobileEngine.RuntimeOf(engine)!.Options;

    [Fact]
    public void Drives_a_local_device_without_E2E_MOBILE_PROVIDER()
    {
        var engine = Targets.Create(Target, Environment());
        Assert.Null(OptionsOf(engine).Provider);
    }

    [Theory]
    [InlineData("limrun", "limrun")]
    [InlineData("LimRun", "limrun")]
    [InlineData("devflow", "devflow")]
    public void Makes_the_hosted_provider_the_variable_names(string value, string expected)
    {
        var engine = Targets.Create(Target, Environment(("E2E_MOBILE_PROVIDER", value)));
        Assert.Equal(expected, OptionsOf(engine).Provider?.Name);
        Assert.Null(OptionsOf(engine).Device);
    }

    [Theory]
    [InlineData("limrun", """{"region":"us-west"}""")]
    [InlineData("devflow", """{"port":4321}""")]
    public void Reads_only_the_options_of_the_provider_the_call_names(string name, string options)
    {
        var call = new E2E.Cli.ProviderCall(name, System.Text.Json.JsonDocument.Parse(options).RootElement.Clone());
        var provider = OptionsOf(Targets.Create(Target, call)).Provider;
        Assert.Equal(name, provider?.Name);
        if (provider is DevFlowAgents devflow)
        {
            Assert.Equal(4321, devflow.Options.Port);
        }
    }

    [Fact]
    public void Fills_the_devflow_app_and_port_from_the_environment_where_the_options_leave_them_unset()
    {
        var environment = Environment(("E2E_DEVFLOW_APP", "shop"), ("E2E_DEVFLOW_PORT", "4321"));
        var filled = (DevFlowAgents)
            HostedDeviceProviders.Create(
                "devflow",
                environment,
                devflow: new DevFlowAgentsOptions { BrokerPort = 1234 }
            )!;
        Assert.Equal("shop", filled.Options.AppName);
        Assert.Equal(4321, filled.Options.Port);
        Assert.Equal(1234, filled.Options.BrokerPort);

        var explicitOptions = (DevFlowAgents)
            HostedDeviceProviders.Create(
                "devflow",
                environment,
                devflow: new DevFlowAgentsOptions { AppName = "bank", Port = 5555 }
            )!;
        Assert.Equal("bank", explicitOptions.Options.AppName);
        Assert.Equal(5555, explicitOptions.Options.Port);
    }

    [Fact]
    public void Tells_a_devflow_provider_to_attach_and_a_limrun_one_to_relaunch()
    {
        Assert.True(
            OptionsOf(
                Targets.Create(Target, Environment(("E2E_MOBILE_PROVIDER", "devflow")))
            ).Provider!.AttachesToRunningApp
        );
        Assert.False(
            OptionsOf(
                Targets.Create(Target, Environment(("E2E_MOBILE_PROVIDER", "limrun")))
            ).Provider!.AttachesToRunningApp
        );
        Assert.IsType<DevFlowAgents>(
            OptionsOf(Targets.Create(Target, Environment(("E2E_MOBILE_PROVIDER", "devflow")))).Provider
        );
    }

    [Fact]
    public void Refuses_a_provider_it_does_not_ship_and_names_the_ones_it_does()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            Targets.Create(Target, Environment(("E2E_MOBILE_PROVIDER", "eas")))
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("E2E_MOBILE_PROVIDER must be local, limrun or devflow, not eas", error.Message);
    }

    [Fact]
    public void Refuses_a_devflow_port_that_is_not_a_port_as_a_config_error()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            Targets.Create(Target, Environment(("E2E_MOBILE_PROVIDER", "devflow"), ("E2E_DEVFLOW_PORT", "99999")))
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("E2E_DEVFLOW_PORT must be a port number", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Treats_the_limrun_key_as_a_secret_and_skips_a_value_too_short_to_redact()
    {
        var secrets = Targets.Credentials(Environment(("LIMRUN_API_KEY", "limrun-key-12345")));
        var secret = Assert.Single(secrets);
        Assert.Equal("LIMRUN_API_KEY", secret.Name);
        Assert.Empty(Targets.Credentials(Environment(("LIMRUN_API_KEY", "abc"))));
        Assert.Empty(Targets.Credentials(Environment()));
    }

    [Fact]
    public void Treats_the_revyl_key_of_a_revyl_browser_as_a_secret()
    {
        var secret = Assert.Single(Targets.Credentials(Environment(("REVYL_API_KEY", "revyl-key-12345"))));
        Assert.Equal("REVYL_API_KEY", secret.Name);
    }
}
