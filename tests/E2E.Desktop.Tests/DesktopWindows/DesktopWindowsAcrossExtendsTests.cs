// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Desktop.Tests.DesktopWindows;

/// <summary>Ported from <c>describe('desktop windows across extends')</c> in upstream's <c>packages/desktop/tests/unit/desktop-windows.test.ts</c>.</summary>
public sealed class DesktopWindowsAcrossExtendsTests : SurfaceTestBase
{
    /// <summary>
    /// Partial: upstream hands each <c>createDesktop</c> a step factory and reads the names of the steps the handles record. The port's
    /// <c>Desktop</c> records through an <c>EngineFixtureContext</c>, which needs a whole attempt's screen, so only the first half is checked: a window
    /// is one handle within one desktop member, and another member hands out its own.
    /// </summary>
    [Fact]
    public async Task Partial_Gives_one_window_the_same_handle_within_one_desktop_member_and_each_member_handles_that_record_its_own_steps()
    {
        JsonArray Listing(FakeDriver fake) =>
            new(
                new JsonObject
                {
                    ["pid"] = fake.Pid,
                    ["id"] = "w-mine",
                    ["title"] = "Sign In",
                    ["is_focused"] = true,
                },
                new JsonObject
                {
                    ["pid"] = fake.Pid,
                    ["id"] = "w-panel",
                    ["title"] = "Controls",
                }
            );
        var listing = Scripted.From((fake, _) => Ok(Listing(fake)));
        var (surface, _, _) = await Launched(
            new Scenario { ["listWindows"] = [listing, listing, listing, listing, listing, listing] }
        );
        var first = new Desktop(() => surface, () => null, TimeSpan.FromSeconds(5));
        var second = new Desktop(() => surface, () => null, TimeSpan.FromSeconds(5));
        var a = await first.WindowsAsync();
        Assert.Same(a[0], (await first.WindowsAsync())[0]);
        var b = await second.WindowsAsync();
        Assert.NotSame(a[0], b[0]);
    }
}
