// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Bidi.Tests.ConsoleText.ConsoleTextSupport;

namespace E2E.Bidi.Tests.ConsoleText;

/// <summary>Ported from <c>describe('the text of an uncaught error on Chromium')</c> in upstream's <c>packages/bidi/tests/unit/console-text.test.ts</c>.</summary>
public sealed class TheTextOfAnUncaughtErrorOnChromiumTests
{
    private static string TextOf(RemoteObject? exception, string message = "Uncaught") =>
        ConsoleTexts.ExceptionText(Uncaught(exception, message));

    [Fact]
    public void Writes_an_error_as_its_name_its_message_and_its_top_frame()
    {
        Assert.Equal("Error: page boom at http://localhost:56251/:13:26", TextOf(Error));
    }

    [Fact]
    public void Keeps_every_line_of_a_message_that_spans_lines_and_takes_the_first_line_that_reads_like_a_frame_as_the_top_one()
    {
        Assert.Equal(
            "Error: request failed\nretry later at http://localhost:63939/:1:20",
            TextOf(Thrown("request failed\nretry later"))
        );
        Assert.Equal(
            "Error: request failed\n  at checkout line 5 at checkout line 5",
            TextOf(Thrown("request failed\n  at checkout line 5"))
        );
    }

    [Fact]
    public void Writes_the_name_an_error_holds_as_its_own_property()
    {
        var value = Named(Thrown("nope"), "AuthError: nope\n    at http://localhost:63939/:1:20", "AuthError");
        Assert.Equal("AuthError: nope at http://localhost:63939/:1:20", TextOf(value));
    }

    [Fact]
    public void Writes_an_error_with_no_message_with_an_empty_name_as_web_does()
    {
        var value = new RemoteObject
        {
            Type = "object",
            Subtype = "error",
            ClassName = "Error",
            Description = "Error\n    at http://localhost:63939/:1:20",
            ObjectId = "1",
        };
        Assert.Equal(": Error at http://localhost:63939/:1:20", TextOf(value));
    }

    [Fact]
    public void Writes_a_thrown_value_that_is_no_error_by_its_description_with_an_empty_name_as_web_does()
    {
        Assert.Equal(": str boom", TextOf(Text("str boom")));
        Assert.Equal(": Object", TextOf(Object([Property("a", "number", "1")])));
        Assert.Equal(
            ": 123n",
            TextOf(
                new RemoteObject
                {
                    Type = "bigint",
                    UnserializableValue = "123n",
                    Description = "123n",
                }
            )
        );
    }

    [Fact]
    public void Writes_a_thrown_string_whole_so_a_secret_with_a_colon_in_it_stays_whole()
    {
        Assert.Equal(": postgres://admin:pw@db/app", TextOf(Text("postgres://admin:pw@db/app")));
        Assert.Equal(": a:b: c\n    at d", TextOf(Text("a:b: c\n    at d")));
    }

    [Fact]
    public void Splits_an_error_at_the_first_colon_and_space_so_no_character_of_its_name_or_message_is_dropped()
    {
        Assert.Equal(
            "P:Q: m at http://localhost:63939/:1:20",
            TextOf(Thrown("m") with { Description = "P:Q: m\n    at http://localhost:63939/:1:20" })
        );
        Assert.Equal(
            ": postgres://admin:pw@db/app at http://localhost:63939/:1:20",
            TextOf(Thrown("m") with { Description = "postgres://admin:pw@db/app\n    at http://localhost:63939/:1:20" })
        );
        Assert.Equal("Error: :odd at http://localhost:63939/:1:20", TextOf(Thrown(":odd")));
    }

    [Fact]
    public void Writes_an_ellipsis_for_an_own_name_V8_shortened_in_the_preview_so_no_part_of_it_is_logged()
    {
        var secret = string.Concat(Enumerable.Repeat("k7Qp2Lx9Vm4Tz8Wc1Rb6Ny3Hd5Fj0Gs", 4));
        var shortened = $"{secret[..50]}…{secret[^49..]}";
        var logged = ConsoleTexts.ExceptionText(
            Uncaught(Named(Thrown("nope"), $"{secret}: nope\n    at http://localhost:63939/:1:20", shortened))
        );
        Assert.Equal("…: nope at http://localhost:63939/:1:20", logged);
    }

    [Fact]
    public void Writes_an_own_name_that_is_an_ellipsis_itself_whole()
    {
        Assert.Equal(
            "…: nope at http://localhost:63939/:1:20",
            TextOf(Named(Thrown("nope"), "…: nope\n    at http://localhost:63939/:1:20", "…"))
        );
    }

    [Fact]
    public void Takes_the_message_from_after_an_own_name_that_holds_a_colon_and_a_space()
    {
        Assert.Equal(
            "Auth: token: nope at http://localhost:63939/:1:20",
            TextOf(Named(Thrown("nope"), "Auth: token: nope\n    at http://localhost:63939/:1:20", "Auth: token"))
        );
    }

    [Fact]
    public void Takes_the_message_from_after_an_own_name_V8_shortened_that_holds_a_colon_and_a_space()
    {
        var secret = string.Concat(Enumerable.Repeat("S3cr3t: Name", 10));
        var shortened = $"{secret[..50]}…{secret[^49..]}";
        Assert.Equal(
            "…: nope at http://localhost:63939/:1:20",
            TextOf(Named(Thrown("nope"), $"{secret}: nope\n    at http://localhost:63939/:1:20", shortened))
        );
    }

    [Fact]
    public void Writes_the_text_and_frames_DevTools_gave_when_it_sent_no_value()
    {
        Assert.Equal(": Script error.", TextOf(null, "Script error."));
    }
}
