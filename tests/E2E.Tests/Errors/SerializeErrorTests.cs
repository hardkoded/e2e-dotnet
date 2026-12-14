// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.Errors;

/// <summary>Upstream's <c>describe('serializeError')</c> (<c>tests/unit/errors.test.ts</c>).</summary>
public sealed class SerializeErrorTests
{
    [Fact]
    public void Partial_Produces_the_bounded_report_shape()
    {
        // PARTIAL: the port's SerializedError carries no phase; the rest of the shape is checked.
        var serialized = ErrorSerializer.Serialize(new TestException("ASSERTION_FAILED", "expected x"));
        Assert.Equal("test", serialized.Category);
        Assert.Equal("ASSERTION_FAILED", serialized.Code);
        Assert.Equal("expected x", serialized.Message);
        Assert.False(serialized.Retryable);
    }

    [Fact]
    public void Strips_control_characters_and_ANSI_colors_from_messages()
    {
        var serialized = ErrorSerializer.Serialize(new ConfigurationException("X", "a\u0007b\u0001c"));
        Assert.Equal("a�b�c", serialized.Message);
        var colored = ErrorSerializer.Serialize(
            new ConfigurationException("X", "\u001b[1m\u001b[31mUnauthenticated\u001b[0m request")
        );
        Assert.Equal("Unauthenticated request", colored.Message);
    }

    // Not ported: "redacts a stack the control-character strip would otherwise reassemble" (the port's SerializedError carries no stack).
    [Fact]
    public void Redacts_a_value_the_control_character_strip_would_otherwise_reassemble()
    {
        const string secret = "SECRET-value-9381";
        string Redact(string text) => text.Replace(secret, "<secret:api-key>");
        // A page can put an ANSI escape through the middle of a value; stripping it joins the halves back together.
        const string split = "SECRET-\u001b[31mvalue-9381";
        var error = new TestException("ASSERTION_FAILED", $"the page showed {split}")
        {
            Details = new ErrorDetails { Observed = split },
        };
        var serialized = ErrorSerializer.Serialize(error, redact: Redact);
        Assert.Equal("the page showed <secret:api-key>", serialized.Message);
        Assert.Equal("<secret:api-key>", serialized.Details?.Observed);
        Assert.DoesNotContain(secret, serialized.Message + serialized.Details?.Observed, StringComparison.Ordinal);
    }

    [Fact]
    public void Partial_Keeps_carriage_returns_in_the_message_and_the_details()
    {
        // PARTIAL: the port's SerializedError carries no stack; the message and the details are checked.
        var serialized = ErrorSerializer.Serialize(
            new TestException("ASSERTION_FAILED", "line one\r\nline two")
            {
                Details = new ErrorDetails { Observed = "a\r\nb" },
            }
        );
        Assert.Equal("line one\r\nline two", serialized.Message);
        Assert.Equal("a\r\nb", serialized.Details?.Observed);
    }
}
