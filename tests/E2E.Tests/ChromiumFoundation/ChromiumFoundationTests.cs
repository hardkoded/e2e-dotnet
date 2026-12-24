// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ChromiumFoundation;

/// <summary>Upstream's tests outside any <c>describe</c> in <c>packages/web/tests/unit/chromium-foundation.test.ts</c>. Not ported here: the history change during script startup.</summary>
public sealed class ChromiumFoundationTests
{
    [Fact]
    public void Formats_special_console_values_and_separates_exception_stacks_from_their_message()
    {
        var args = JsonSerializer.SerializeToElement(
            new object[]
            {
                new { type = "number", unserializableValue = "-0" },
                new { type = "undefined" },
                new { type = "object", subtype = "null" },
            }
        );
        Assert.Equal("-0 undefined null", ConsoleTexts.ConsoleText(args.EnumerateArray()));

        const string stack = "TypeError: boom\n    at fn (app.js:1:2)";
        var entry = ConsoleTexts.ExceptionEvent(
            JsonSerializer.SerializeToElement(
                new
                {
                    exceptionId = 1,
                    text = "Uncaught",
                    lineNumber = 0,
                    columnNumber = 1,
                    exception = new
                    {
                        type = "object",
                        subtype = "error",
                        description = stack,
                    },
                }
            )
        );
        Assert.Equal(AppLogSource.Error, entry.Source);
        Assert.Equal(new ErrorParts("TypeError", "boom", stack), entry.Error);
    }
}
