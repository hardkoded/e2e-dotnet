// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreFacing = E2E.MobileExperimental.Core.Facing;

namespace E2E.MobileExperimental.Tests.Core.Facing;

/// <summary>Upstream's <c>facing.rs</c> tests.</summary>
public sealed class FacingTests
{
    private sealed class Framed(uint depth, Rect frame) : IFramed
    {
        public uint Depth => depth;

        public Rect Frame { get; set; } = frame;
    }

    [Fact]
    public void Upside_down_every_window_is_turned_whatever_its_shape()
    {
        var upright = new ViewportSize(1032, 1376);
        Framed[] frames =
        [
            new(0, new Rect(0, 0, 1032, 1376)),
            new(1, new Rect(0, 0, 1376, 1032)),
            new(3, new Rect(372, 573, 140, 48)),
        ];
        CoreFacing.FaceUser(frames, Orientation.PortraitUpsideDown, upright);
        Assert.Equal((new Rect(0, 0, 1032, 1376), new Rect(520, 755, 140, 48)), (frames[0].Frame, frames[2].Frame));
    }
}
