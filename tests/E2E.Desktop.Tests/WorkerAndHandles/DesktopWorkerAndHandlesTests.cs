// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop.Tests.WorkerAndHandles;

/// <summary>
/// Ported from <c>describe('desktop(): worker and handles')</c> in upstream's <c>packages/desktop/tests/unit/engine.test.ts</c>. Only the <c>it</c> of
/// tester-army/e2e#2830 (commit ec08886) is here; the others need the worker's <c>open()</c> and handles, which the port reaches as <c>StartAsync</c>.
/// </summary>
public sealed class DesktopWorkerAndHandlesTests : SurfaceTestBase
{
    [Fact]
    public async Task Partial_adds_the_desktop_members_to_context_flat_whose_calls_run_on_the_open_handle_and_keeps_desktop_as_the_deprecated_alias()
    {
        var fake = NewFake();
        var engine = new DesktopEngineAdapter(new DesktopOptions { Settle = false }, () => fake)
        {
            Host = new DesktopHost(true, "macOS"),
        };
        var session = await engine.StartAsync(
            new EngineStartOptions
            {
                BundleId = "dev.e2e.spike.form",
                ArtifactsDir = Artifacts(),
                ProjectRoot = Directory.GetCurrentDirectory(),
            },
            CancellationToken.None
        );
        await using var _ = session;
        await session.OpenAsync("", CancellationToken.None);

        var members = ((IEngine)engine).ContextMembers!;
        var desktop = Assert.IsType<Desktop>(members(session, new EngineFixtureContext(null!)));
        // The context's members and the deprecated `desktop` fixture are one object, and its platform is the context's.
        Assert.Same(desktop, ((DesktopSession)session).Desktop);
        Assert.Equal("macos", desktop.Platform);
        Assert.NotNull(((IEngine)engine).ContextFactory);
        // The metadata names the native driver's version.
        var metadata = new DesktopMetadata(desktop.Surface.DriverVersion);
        Assert.False(string.IsNullOrEmpty(metadata.DriverVersion));
        await desktop.Keyboard.PressAsync("Enter");
        Assert.Equal("return", Last<PressRequest>(fake, "press")!.Combo);
        await session.DisposeAsync();
        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => desktop.WindowsAsync());
        Assert.Equal("INVALID_STATE", failure.Code);
    }
}
