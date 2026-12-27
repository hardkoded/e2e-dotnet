// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.WebEngineHandle;

/// <summary>
/// .NET-only: upstream's <c>web()</c> is the engine itself, so no upstream <c>it</c> covers the port's contract-v2 engine over
/// <see cref="WebEngineAdapter"/>; the type test of upstream's <c>web/tests/types/engine.ts</c> has no C# counterpart.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebEngineHandleTests
{
    [Fact]
    public async Task Create_returns_the_v2_engine_over_the_public_worker_data_and_runs_an_attempt()
    {
        Engine<WebResource> engine = WebEngine.Create(new WebEngineOptions { Headless = true });

        Assert.Equal("web", engine.Name);
        Assert.Equal("web", engine.Platform);
        Assert.NotNull(engine.AppIdentity);
        Assert.NotNull(engine.Validate);
        Assert.NotNull(engine.Prepare);
        Assert.NotNull(engine.Start);

        await using var context = await Launch.LaunchAsync(
            engine,
            new LaunchOptions { App = new LaunchApp { Url = "http://127.0.0.1:1" } }
        );
        await context.Screen.NavigateAsync("about:blank");
        await Expect.That(context.Screen.GetByRole("button")).ToHaveCountAsync(0);
        Assert.NotNull(context.Screen.Members<WebScreenMembers>());
    }
}
