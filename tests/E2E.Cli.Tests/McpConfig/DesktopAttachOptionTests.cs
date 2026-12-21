// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Mcp;
using E2E.Cli.Session;

namespace E2E.Cli.Tests.McpConfig;

/// <summary>
/// .NET-only: upstream passes <c>desktop({ attach: true })</c> to <c>open_session {engine}</c> by loading the engine package, which the port has no
/// loader for. These check how the port reads <c>options.attach</c> of a built-in desktop engine.
/// </summary>
public sealed class DesktopAttachOptionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-attach-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static EngineRef Desktop(string options) =>
        new("@e2e-dev/desktop", Options: JsonDocument.Parse(options).RootElement.Clone());

    [Fact]
    public void Takes_attach_of_the_desktop_engine_as_a_boolean()
    {
        var engine = Desktop("""{ "platform": "macos", "attach": true }""");
        E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, new EngineSession(engine, null));
        Assert.True(E2E.Cli.Session.Config.DesktopAttachOf(engine));
        Assert.False(E2E.Cli.Session.Config.DesktopAttachOf(Desktop("""{ "platform": "macos", "attach": false }""")));
        Assert.False(E2E.Cli.Session.Config.DesktopAttachOf(Desktop("""{ "platform": "macos" }""")));
    }

    [Fact]
    public void Refuses_attach_that_is_not_a_boolean()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            E2E.Cli.Session.Config.LoadEngineConfig(
                _dir,
                null,
                new EngineSession(Desktop("""{ "platform": "macos", "attach": "yes" }"""), null)
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public void Refuses_attach_of_an_engine_that_is_not_the_desktop_engine()
    {
        var web = new EngineRef(
            "@e2e-dev/web",
            Options: JsonDocument.Parse("""{ "attach": true }""").RootElement.Clone()
        );
        var error = Assert.Throws<ConfigurationException>(() =>
            E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, new EngineSession(web, null))
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.False(E2E.Cli.Session.Config.DesktopAttachOf(web));
    }
}
