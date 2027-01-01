// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppDeclaration;

/// <summary><c>describe('target app fields')</c> in upstream's <c>app-declaration.test.ts</c>.</summary>
public sealed class TargetAppFieldsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-config-root");

    [Theory]
    [InlineData("command", """{ "executable": "node" }""")]
    [InlineData("readyUrl", "\"http://localhost:3000\"")]
    public void Refuses_the_removed_command_and_readyUrl_keys_and_points_at_a_server_service(string key, string value)
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            E2EConfig.Parse($$"""{ "targets": [{ "{{key}}": {{value}} }] }""", Root, Env())
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.StartsWith(
            $"target \"web\" sets {key}, which targets no longer accept. Serve it from a Define.Server service with AutoStart = false",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Takes_a_non_empty_appIdentity_and_asks_the_engine_for_one_only_when_the_target_sets_none()
    {
        var asked = 0;
        var engine = new Engine<object?>
        {
            Name = "web",
            Version = "1.0.0",
            Platform = "web",
            AppIdentity = (_, projectRoot) =>
            {
                asked++;
                return projectRoot + "/app";
            },
        };
        TargetConfig Declare(string json) =>
            E2EConfig.Parse($$"""{ "targets": [{{json}}] }""", Root, Env()).WithTarget("web", engine).Target;

        var declared = ResolvedConfig.ResolveTarget(Declare("""{ "appIdentity": "shop" }"""), Root);
        Assert.Equal("shop", declared.AppIdentity);
        Assert.Equal(0, asked);
        Assert.Equal(Root + "/app", ResolvedConfig.ResolveTarget(Declare("{}"), Root).AppIdentity);
        foreach (var invalid in new[] { "\"\"", "\"  \"", "42" })
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                E2EConfig.Parse($$"""{ "targets": [{ "appIdentity": {{invalid}} }] }""", Root, Env())
            );
            Assert.Equal("target \"web\" appIdentity must be a non-empty string", error.Message);
        }
    }

    private static Func<string, string?> Env() => _ => null;
}
