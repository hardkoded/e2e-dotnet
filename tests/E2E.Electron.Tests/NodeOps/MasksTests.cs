// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.InPage;
using static E2E.Electron.Tests.NodeOps.NodeOpsWindow;

namespace E2E.Electron.Tests.NodeOps;

/// <summary>Ported from <c>describe('masks')</c> in upstream's <c>packages/electron/tests/integration/node-ops.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class MasksTests(NodeOpsWindow fixture) : IClassFixture<NodeOpsWindow>
{
    [Fact]
    public async Task Leaves_an_animation_the_app_paused_paused_and_plays_an_endless_one_again_after_the_capture()
    {
        var window = fixture.Window;
        await window.SetContentAsync(
            """
            <div id="paused"></div><div id="running"></div><script>
                  for (const id of ['paused', 'running']) document.getElementById(id).animate([{ opacity: 0 }, { opacity: 1 }], { duration: 1000, iterations: Infinity });
                  document.getElementById('paused').getAnimations()[0].pause();
                </script>
            """
        );
        await window.Page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        await window.Page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
        AssertSequence(
            ["paused", "running"],
            await window.InPageAsync<string?[]>(
                "() => ['paused', 'running'].map((id) => document.getElementById(id).getAnimations()[0]?.playState)"
            )
        );
    }
}
