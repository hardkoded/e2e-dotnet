// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Electron.Tests.ConsoleText.ConsoleTextFrames;

namespace E2E.Electron.Tests.ConsoleText;

/// <summary>Ported from <c>describe('exceptionEvent')</c> in upstream's <c>packages/electron/tests/unit/console-text.test.ts</c>.</summary>
public sealed class ExceptionEventTests
{
    private const string Load = "    at load (file:///app/index.js:3:1)";

    private static ErrorParts? Described(System.Text.Json.JsonElement details) =>
        ConsoleTexts.ExceptionEvent(details).Error;

    [Fact]
    public void Reads_an_errors_name_message_and_stack_from_its_description_with_no_location()
    {
        var entry = ConsoleTexts.ExceptionEvent(
            Thrown(
                exception: Error("TypeError", $"TypeError: x is undefined\n{Load}"),
                stackTrace: Stack(Frame(2, 0)),
                withUrl: true
            )
        );
        Assert.Equal(AppLogSource.Error, entry.Source);
        Assert.Null(entry.Location);
        Assert.Equal(new ErrorParts("TypeError", "x is undefined", $"TypeError: x is undefined\n{Load}"), entry.Error);
    }

    [Fact]
    public void Names_an_error_thrown_with_no_message()
    {
        Assert.Equal(
            new ErrorParts("TypeError", "", $"TypeError\n{Load}"),
            Described(Thrown(exception: Error("TypeError", $"TypeError\n{Load}")))
        );
        Assert.Equal(
            new ErrorParts("Refused", "", $"Refused\n{Load}"),
            Described(Thrown(exception: Error("Refused", $"Refused\n{Load}")))
        );
        Assert.Equal(
            new ErrorParts("TypeError", "", $"TypeError\n{Load}"),
            Described(Thrown("Uncaught TypeError", stackTrace: Stack(Frame(2, 0))))
        );
    }

    [Fact]
    public void Names_an_error_whose_own_name_is_no_identifier_by_that_whole_name()
    {
        static ErrorParts? Of(string name, string description) =>
            Described(Thrown(exception: Error("Error", description, ("name", name))));
        Assert.Equal(
            new ErrorParts("HTTP Error", "blocked: by policy", $"HTTP Error: blocked: by policy\n{Load}"),
            Of("HTTP Error", $"HTTP Error: blocked: by policy\n{Load}")
        );
        Assert.Equal(new ErrorParts("Not-Found", "", $"Not-Found\n{Load}"), Of("Not-Found", $"Not-Found\n{Load}"));
        Assert.Equal(new ErrorParts("Error", "a: b", $"Error: a: b\n{Load}"), Of("", $"Error: a: b\n{Load}"));
    }

    [Fact]
    public void Keeps_a_line_of_an_errors_message_that_reads_like_a_frame_in_the_message()
    {
        static ErrorParts? Of(string message, string description) =>
            Described(Thrown(exception: Error("Error", description, ("message", message))));
        Assert.Equal(
            new ErrorParts(
                "Error",
                "private-prefix\n    at private-suffix",
                $"Error: private-prefix\n    at private-suffix\n{Load}"
            ),
            Of("private-prefix\n    at private-suffix", $"Error: private-prefix\n    at private-suffix\n{Load}")
        );
        var @long = $"{new string('a', 60)}\n    at {new string('b', 60)}";
        Assert.Equal(
            new ErrorParts("Error", @long, $"Error: {@long}\n{Load}"),
            Of($"{@long[..50]}…{@long[^49..]}", $"Error: {@long}\n{Load}")
        );
        Assert.Equal(
            new ErrorParts(
                "Error",
                "private-prefix\n    at private-suffix",
                $"Error: private-prefix\n    at private-suffix\n{Load}"
            ),
            Described(Thrown("Uncaught Error: private-prefix\n    at private-suffix", stackTrace: Stack(Frame(2, 0))))
        );
    }

    [Fact]
    public void Keeps_a_thrown_value_that_is_no_error_as_the_message()
    {
        Assert.Equal(
            new ErrorParts("", "TypeError", ""),
            Described(
                Thrown(
                    "Uncaught (in promise)",
                    exception: new JsonObject { ["type"] = "string", ["value"] = "TypeError" }
                )
            )
        );
        Assert.Equal(
            new ErrorParts("", "7", ""),
            Described(
                Thrown(
                    "Uncaught",
                    exception: new JsonObject
                    {
                        ["type"] = "number",
                        ["value"] = 7,
                        ["description"] = "7",
                    }
                )
            )
        );
    }

    [Fact]
    public void Prints_a_frame_with_no_position_without_one()
    {
        var entry = ConsoleTexts.ExceptionEvent(
            Thrown("Uncaught Error: boom", stackTrace: Stack(Frame(-1, -1), Frame(4, -1, "")))
        );
        Assert.Equal(
            "Error: boom\n    at load (file:///app/index.js)\n    at file:///app/index.js:5",
            entry.Error?.Stack
        );
    }
}
