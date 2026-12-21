// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Mcp;
using E2E.Cli.Session;

namespace E2E.Cli.Tests.McpConfig;

/// <summary>
/// .NET-only: upstream passes <c>desktop({ physicalInput: true })</c> to <c>open_session {engine}</c> by loading the engine package, which the port has no
/// loader for. These check how the port reads <c>options.physicalInput</c> of a built-in desktop engine, as
/// <see cref="DesktopAttachOptionTests"/> does for <c>options.attach</c> (e2e-inc/e2e#2797).
/// </summary>
public sealed class DesktopPhysicalInputOptionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-physical-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static EngineRef Desktop(string options) =>
        new("@e2e-dev/desktop", Options: JsonDocument.Parse(options).RootElement.Clone());

    [Fact]
    public void Takes_physicalInput_of_the_macOS_desktop_engine_as_a_boolean()
    {
        var engine = Desktop("""{ "platform": "macos", "physicalInput": true }""");
        E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, new EngineSession(engine, null));
        Assert.True(E2E.Cli.Session.Config.DesktopOptionsOf(engine)?.PhysicalInput == true);
        Assert.Null(
            E2E.Cli.Session.Config.DesktopOptionsOf(Desktop("""{ "platform": "macos", "physicalInput": false }"""))
        );
        Assert.Null(E2E.Cli.Session.Config.DesktopOptionsOf(Desktop("""{ "platform": "macos" }""")));
    }

    [Fact]
    public void Takes_attach_and_physicalInput_together()
    {
        var engine = Desktop("""{ "platform": "macos", "attach": true, "physicalInput": true }""");
        E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, new EngineSession(engine, null));
        var options = E2E.Cli.Session.Config.DesktopOptionsOf(engine);
        Assert.True(options?.Attach == true);
        Assert.True(options?.PhysicalInput == true);
    }

    [Fact]
    public void Refuses_physicalInput_that_is_not_a_boolean()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            E2E.Cli.Session.Config.LoadEngineConfig(
                _dir,
                null,
                new EngineSession(Desktop("""{ "platform": "macos", "physicalInput": "yes" }"""), null)
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public void Takes_physicalInput_of_the_windows_desktop_engine_as_a_boolean()
    {
        var engine = Desktop("""{ "platform": "windows", "physicalInput": true }""");
        E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, new EngineSession(engine, null));
        Assert.True(E2E.Cli.Session.Config.WindowsPhysicalInputOf(engine));
        Assert.False(
            E2E.Cli.Session.Config.WindowsPhysicalInputOf(
                Desktop("""{ "platform": "windows", "physicalInput": false }""")
            )
        );
        Assert.False(
            E2E.Cli.Session.Config.WindowsPhysicalInputOf(Desktop("""{ "platform": "macos", "physicalInput": true }"""))
        );
    }

    [Fact]
    public void Refuses_physicalInput_of_an_engine_that_is_not_the_desktop_engine()
    {
        var web = new EngineRef(
            "@e2e-dev/web",
            Options: JsonDocument.Parse("""{ "physicalInput": true }""").RootElement.Clone()
        );
        var error = Assert.Throws<ConfigurationException>(() =>
            E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, new EngineSession(web, null))
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Null(E2E.Cli.Session.Config.DesktopOptionsOf(web));
    }
}
