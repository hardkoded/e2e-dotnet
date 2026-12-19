// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using static E2E.Electron.Tests.ConsoleText.ConsoleTextFrames;

namespace E2E.Electron.Tests.ConsoleText;

/// <summary>Ported from <c>describe('locationOf')</c> in upstream's <c>packages/electron/tests/unit/console-text.test.ts</c>.</summary>
public sealed class LocationOfTests
{
    private static JsonElement? Of(JsonObject stack) => JsonSerializer.SerializeToElement(stack);

    [Fact]
    public void Counts_the_top_frames_line_and_column_from_1()
    {
        Assert.Equal(
            new LogLocation("file:///app/index.js", 12, 5),
            ConsoleTexts.LocationOf(Of(Stack(Frame(11, 4), Frame(0, 0))))
        );
    }

    [Fact]
    public void Leaves_out_a_line_or_column_of_minus_1_and_a_frame_with_no_URL()
    {
        Assert.Equal(new LogLocation("file:///app/index.js"), ConsoleTexts.LocationOf(Of(Stack(Frame(-1, -1)))));
        Assert.Equal(new LogLocation("file:///app/index.js", 4), ConsoleTexts.LocationOf(Of(Stack(Frame(3, -1)))));
        var noUrl = Frame(3, 2);
        noUrl["url"] = "";
        Assert.Null(ConsoleTexts.LocationOf(Of(Stack(noUrl))));
        Assert.Null(ConsoleTexts.LocationOf(null));
    }
}
