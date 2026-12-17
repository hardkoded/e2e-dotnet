// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;

namespace E2E.NUnit.Tests.Pointer;

/// <summary>
/// The raw mouse against the playground's <c>/pointer</c> pad, ported from upstream's
/// <c>apps/testbed/tests/pointer.e2e.ts</c> ("raw pointer input"). The five tests outside the
/// <c>describe</c> are in <c>PointerTests</c>.
/// </summary>
public sealed class RawPointerInputTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task Raw_mouse_input_drags_along_the_pad()
    {
        await Screen.NavigateAsync("/pointer");
        var box = await Helpers.BoxOf(Screen.GetByRole("image", "Pointer pad"));

        await WebContext.Mouse.MoveAsync((float)(box.X + 10), (float)(box.Y + 20));
        await WebContext.Mouse.DownAsync();
        await WebContext.Mouse.MoveAsync((float)(box.X + 150), (float)(box.Y + 20));
        await WebContext.Mouse.UpAsync();
        await Expect.That(Screen.GetByLabel("Pad state")).ToHaveTextAsync("swiped from 10,20 to 150,20");
    }
}
