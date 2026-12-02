// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Xunit;

namespace E2E.Cli.Tests.ProviderCall;

/// <summary>.NET-only: the port reads a factory call's options as data, where upstream passes them to the package's factory.</summary>
public sealed class ProviderCallTests
{
    private static E2E.Cli.ProviderCall Call(string name, string json) =>
        new(name, JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void Maps_kernel_options_the_create_browser_body_the_scope_and_the_replay()
    {
        var options = Call(
                "kernel",
                """{"stealth":true,"timeout_seconds":90,"region":"eu","scope":"attempt","replay":{"framerate":10}}"""
            )
            .KernelOptions();

        Assert.True(options.Stealth);
        Assert.Equal(90, options.TimeoutSeconds);
        Assert.Equal("eu", options.Extra?["region"]?.GetValue<string>());
        Assert.Equal(BrowserProviderScope.Attempt, options.Scope);
        Assert.Equal(10, options.ReplayParams?.Framerate);
        Assert.False(Call("kernel", """{"replay":false}""").KernelOptions().Replay);
    }

    [Fact]
    public void Maps_revyl_options_and_requires_app_and_url()
    {
        var options = Call("revyl", """{"app":"a1","url":"https://example.com","idleTimeoutSeconds":30}""")
            .RevylOptions();

        Assert.Equal("a1", options.App);
        Assert.Equal(30, options.IdleTimeoutSeconds);
        var missing = Assert.Throws<ConfigurationException>(() => Call("revyl", """{"app":"a1"}""").RevylOptions());
        Assert.Contains("revyl options are not valid", missing.Message);
        Assert.Throws<ConfigurationException>(() => new E2E.Cli.ProviderCall("revyl").RevylOptions());
    }

    [Fact]
    public void Maps_limrun_and_devflow_options_and_refuses_an_unknown_key()
    {
        var limrun = Call("limrun", """{"region":"us-west","ios":{"model":"ipad"}}""").LimrunOptions();
        Assert.Equal("us-west", limrun?.Region);
        Assert.Equal(E2E.Limrun.LimrunIosModel.Ipad, limrun?.Ios?.Model);
        Assert.Equal(4321, Call("devflow", """{"port":4321}""").DevFlowOptions()?.Port);
        Assert.Throws<ConfigurationException>(() => Call("limrun", """{"nope":1}""").LimrunOptions());
        Assert.Null(new E2E.Cli.ProviderCall("limrun").LimrunOptions());
    }
}
