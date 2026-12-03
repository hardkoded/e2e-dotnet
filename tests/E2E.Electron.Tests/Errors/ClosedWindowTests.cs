// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Errors;

/// <summary>Ported from <c>describe('closedWindow')</c> in upstream's <c>packages/electron/tests/unit/errors.test.ts</c>.</summary>
public sealed class ClosedWindowTests
{
    [Fact]
    public void Tells_a_closed_window_or_app_from_any_other_failure()
    {
        Assert.True(
            ElectronErrors.ClosedWindow(new InvalidOperationException("Accessibility.getFullAXTree: session detached"))
        );
        Assert.True(ElectronErrors.ClosedWindow(new InvalidOperationException("Runtime.evaluate: connection closed")));
        Assert.False(ElectronErrors.ClosedWindow(new InvalidOperationException("No node with given id found")));
    }
}
