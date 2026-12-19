// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>
/// Upstream's tests outside any <c>describe</c> of <c>context-fixture.test.ts</c> (e2e-inc/e2e#3177). Partial: a .NET exception has no stack until it is
/// thrown, so the stackless <c>it</c> checks that the copy carries none and that nothing of the workspace path reaches the caller.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ContextFixtureTests
{
    [Theory]
    [InlineData("screens")]
    [InlineData("isActive")]
    [InlineData("isClosed")]
    [InlineData("title")]
    public async Task Redacts_failures_from_a_launched_contexts_read(string method)
    {
        const string token = "private-window-token";
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Screens = true });
        await using var context = await Launch.LaunchAsync(
            fake.Handle,
            new LaunchOptions { Secrets = new Dictionary<string, string?> { ["TOKEN"] = token } }
        );
        var windowed = (WindowContext)context;
        fake.Windows!.Relist(_ =>
            throw new EngineException(
                "ENGINE_FAILURE",
                $"cannot list {token}",
                false,
                new InvalidOperationException(token)
            )
        );

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            method switch
            {
                "screens" => windowed.ScreensAsync(),
                "isActive" => windowed.Screen.IsActiveAsync(),
                "isClosed" => windowed.Screen.IsClosedAsync(),
                _ => windowed.Screen.TitleAsync(),
            }
        );

        var e2e = Assert.IsAssignableFrom<E2EException>(error);
        Assert.Equal("ENGINE_FAILURE", e2e.Code);
        Assert.Equal("cannot list <secret:TOKEN>", e2e.Message);
        Assert.Null(e2e.InnerException);
        Assert.DoesNotContain(token, e2e.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_a_stackless_window_read_failure_stackless_so_no_unredacted_workspace_path_reaches_the_caller()
    {
        // Every frame a stack captured here could name sits under the repository.
        var workspace = AppContext.BaseDirectory;
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Screens = true });
        await using var context = await Launch.LaunchAsync(
            fake.Handle,
            new LaunchOptions { Secrets = new Dictionary<string, string?> { ["WORKSPACE"] = workspace } }
        );
        var windowed = (WindowContext)context;
        fake.Windows!.Relist(_ => throw new TestException("ERROR", "cannot list the windows"));

        var error = await Assert.ThrowsAnyAsync<E2EException>(() => windowed.ScreensAsync());

        Assert.Equal("ERROR", error.Code);
        Assert.Equal("cannot list the windows", error.Message);
        Assert.DoesNotContain(workspace, error.ToString(), StringComparison.Ordinal);
    }
}
