// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebDriverBiDi;

namespace E2E.Bidi.Tests.Errors;

/// <summary>Ported from <c>describe('translate')</c> in upstream's <c>packages/bidi/tests/unit/errors.test.ts</c>.</summary>
public sealed class TranslateTests
{
    private const string FirefoxNull = "TypeError: right-hand side of 'in' should be an object, got null";

    private static WebDriverBiDiCommandException Failure(string method, string error, string message) =>
        new(method, ErrorResult.FromErrorInformation(error, message, ""));

    private static WebDriverBiDiCommandException Unknown(string message) =>
        Failure("script.callFunction", "unknown error", message);

    private static string Code(Exception cause, string label, bool committed) =>
        ((EngineException)BidiErrors.Translate(cause, label, committed)).Code;

    [Fact]
    public void Reads_Firefoxs_failure_on_a_call_whose_document_was_replaced_as_a_stale_node()
    {
        var error = Assert.IsType<EngineException>(BidiErrors.Translate(Unknown(FirefoxNull), "locate", false));
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
    }

    [Fact]
    public void Says_input_may_have_reached_the_app_when_the_document_went_while_it_was_sent()
    {
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", Code(Unknown(FirefoxNull), "tap", true));
    }

    [Fact]
    public void Keeps_any_other_unknown_error_an_engine_failure()
    {
        Assert.Equal("ENGINE_FAILURE", Code(Unknown("TypeError: x is not a function"), "locate", false));
    }

    [Fact]
    public void Reads_a_protocol_code_before_any_text()
    {
        Assert.Equal("NODE_STALE", Code(Failure("script.callFunction", "no such node", ""), "locate", false));
        Assert.Equal(
            "INVALID_STATE",
            Code(Failure("browsingContext.activate", "no such frame", ""), "switch tab", false)
        );
        // Firefox gives a closed tab's code to a document a navigation replaced: that text makes it a stale node.
        const string discarded =
            "DiscardedBrowsingContextError: Actor 'MessageHandlerFrame' destroyed before query 'MessageHandlerFrameParent:sendCommand' was resolved";
        Assert.Equal("NODE_STALE", Code(Failure("script.callFunction", "no such frame", discarded), "tap", false));
        Assert.Equal(
            "INVALID_STATE",
            Code(
                Failure("browsingContext.activate", "no such frame", "Browsing Context with id 12 not found"),
                "switch tab",
                false
            )
        );
        // Another code is an engine failure whatever its text names.
        Assert.Equal(
            "ENGINE_FAILURE",
            Code(Failure("script.callFunction", "invalid argument", "Execution context was destroyed"), "locate", false)
        );
        // A code the library does not know is still a code: its text does not decide.
        Assert.Equal(
            "ENGINE_FAILURE",
            Code(Failure("script.callFunction", "vendor failure", "Execution context was destroyed"), "locate", false)
        );
    }

    [Fact]
    public void Reads_the_DevTools_text_the_chromium_bidi_mapper_passes_on_in_an_unknown_error()
    {
        Assert.Equal("NODE_STALE", Code(Unknown("Execution context was destroyed."), "locate", false));
    }

    [Fact]
    public void Keeps_an_abort_that_names_no_gone_document_an_engine_failure_not_a_stale_node()
    {
        Assert.Equal("ENGINE_FAILURE", Code(Unknown("AbortError: The operation was aborted."), "locate", false));
    }

    [Fact]
    public void Still_reads_Firefoxs_actor_teardown_as_a_gone_document()
    {
        Assert.Equal(
            "NODE_STALE",
            Code(
                Unknown(
                    "AbortError: Actor 'MessageHandlerFrame' destroyed before query 'MessageHandlerFrameParent:sendCommand' was resolved"
                ),
                "locate",
                false
            )
        );
    }
}
