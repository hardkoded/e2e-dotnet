// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.ScreenMembers;

/// <summary>The helpers at the top of upstream's <c>tests/unit/screen-members.test.ts</c>: <c>operation</c> and <c>members</c>, and the calls its <c>it</c>s make on <c>electronHandle</c>.</summary>
internal static class ScreenMembersSupport
{
    /// <summary>Upstream's <c>operation(screen)</c>: a test's operation that names <paramref name="screen"/>, or none.</summary>
    public static OperationContext Operation(string? screen = null) =>
        OperationContext.Test with
        {
            Timeout = TimeSpan.FromMilliseconds(1000),
            RunId = "run",
            AttemptId = "attempt",
            Screen = screen,
        };

    /// <summary>Upstream's <c>members(surface, screen)</c>: a screen's members over a context whose operations name <paramref name="screen"/>.</summary>
    public static ElectronScreenMembers Members(ElectronSurface surface, string screen) =>
        ElectronScreenMembers.Create(
            surface,
            TestSteps.Screen(),
            new TestSteps(TimeSpan.FromMilliseconds(1000), screenId: screen)
        );

    /// <summary>Upstream's <c>electronHandle(surface).screens</c>.</summary>
    public static EngineScreens HandleScreens(ElectronSurface surface) =>
        new ElectronHandle(surface, new EngineOpenOptions(), released: _ => { }).Build().Screens!;

    /// <summary>Upstream's <c>call(timeoutMs, undefined, screen)</c> (<c>helpers/surface.ts</c>).</summary>
    public static EngineCall Call(string screen, int timeoutMs = 1000) =>
        new(default, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Test) { ScreenId = screen };
}
