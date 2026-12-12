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
            Host = new DesktopHost("darwin"),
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

        // What the harness builds around the session: a screen over the session's own calls, the context's members, and the context the engine's factory makes.
        var windowEngine = new LocatorEngine(
            new LocatorEngineOptions
            {
                Observe = session.ObserveAsync,
                Locate = async (expression, timeout, token) =>
                    (await session.LocateAsync(expression, timeout, token)).ToArray(),
                Perform = (node, action, _, token) => session.PerformAsync(node, action, token),
                Cancellation = () => CancellationToken.None,
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        var screen = new WindowScreen(windowEngine, () => { }, null, windowEngine.Swipe);
        var fixture = new EngineFixtureContext(screen);
        var init = new ContextInit(
            "default",
            "macos",
            null!,
            screen,
            () => null!,
            new EngineMembers(
                "the context",
                new Func<EngineFixtureContext, object>(c => ((IEngine)engine).ContextMembers!(session, c)),
                () => fixture
            ),
            windowEngine
        );
        var context = Assert.IsType<DesktopContext>(((IEngine)engine).ContextFactory!(init));

        // What the engine adds to the context has no platform of its own (the context's is the core's) and no window calls: screens replace them, and only the deprecated alias keeps them.
        var names = typeof(DesktopContext)
            .GetMembers(
                System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.DeclaredOnly
            )
            .Select(m => m.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain("Platform", names);
        foreach (var deprecated in new[] { "WindowsAsync", "WindowAsync", "WaitForWindowAsync" })
        {
            Assert.DoesNotContain(deprecated, names);
        }

        var desktop = ((DesktopSession)session).Desktop;
        Assert.Equal("macos", desktop.Platform);
        Assert.Same(desktop, context.Desktop);
        // The metadata names the native driver's version.
        Assert.False(string.IsNullOrEmpty(context.Metadata.DriverVersion));
        Assert.Equal(new DesktopMetadata(desktop.Surface.DriverVersion), context.Metadata);
        await context.Keyboard.PressAsync("Enter");
        Assert.Equal("return", Last<PressRequest>(fake, "press")!.Combo);
        // Not checked: a call on the alias after the context closed fails with INVALID_STATE upstream; the port has no revocable handle (#3372), so this test stays Partial.
    }
}
