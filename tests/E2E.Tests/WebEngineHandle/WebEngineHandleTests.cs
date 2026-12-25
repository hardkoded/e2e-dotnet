// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.WebEngineHandle;

/// <summary>
/// .NET-only: upstream's <c>web()</c> is the engine itself, so no upstream <c>it</c> covers the port's handle over
/// <see cref="WebEngineAdapter"/>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebEngineHandleTests
{
    [Fact]
    public async Task The_handle_keeps_what_the_web_engine_declares_and_runs_an_attempt()
    {
        var engine = WebEngine.Create(new WebEngineOptions { Headless = true });

        Assert.Equal("web", engine.Name);
        Assert.Equal(WebEngineAdapter.WebActionKinds, engine.Actions);
        Assert.Equal(EngineActionKinds.Pointer, engine.PointerActions);
        Assert.True(engine.Logs);
        Assert.True(engine.Errors);

        await using var context = await Launch.LaunchAsync(
            engine,
            new LaunchOptions { App = new LaunchApp { Url = "http://127.0.0.1:1" } }
        );
        await context.Screen.NavigateAsync("about:blank");
        await Expect.That(context.Screen.GetByRole("button")).ToHaveCountAsync(0);
        Assert.NotNull(context.Screen.Members<WebScreenMembers>());
    }
}
