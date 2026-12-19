// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Errors;

/// <summary>
/// Playwright error translation at the engine contract boundary. Not ported: the two "another module copy" cases
/// (there is one copy of an assembly).
/// </summary>
public sealed class TranslatePwErrorTests
{
    [Fact]
    public void Passes_engine_errors_through_untouched()
    {
        var original = new EngineException(EngineErrorCodes.NodeStale, "gone", retryable: true);
        Assert.Same(original, WebErrors.Translate(original, "observe"));
    }

    [Fact]
    public void Passes_runner_errors_through_untouched_policy_never_becomes_infrastructure()
    {
        var denied = new ConfigurationException("POLICY_DENIED", "origin not allowed");
        Assert.Same(denied, WebErrors.Translate(denied, "navigation"));
        var invalid = new TestException("INVALID_ARGUMENT", "not JSON");
        Assert.Same(invalid, WebErrors.Translate(invalid, "evaluate"));
    }

    [Fact]
    public void Maps_a_timeout_to_a_non_retryable_OPERATION_TIMEOUT()
    {
        var error = WebErrors.Translate(new TimeoutException("waiting for locator"), "observe");
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        var engine = Assert.IsType<EngineException>(error);
        Assert.False(engine.Retryable);
    }

    [Theory]
    [InlineData("while parsing selector")]
    [InlineData("Malformed selector:")]
    public void Keeps_a_timeout_a_timeout_when_its_locator_text_reads_like_a_parse_error(string locatorText)
    {
        // .NET-only regression: upstream's translatePwError checks isPwTimeout before isSelectorParseError.
        var timeout = new TimeoutException(
            $"Timeout 5000ms exceeded.\nCall log:\n  - waiting for locator('text=\"{locatorText}\"')"
        );
        var error = Assert.IsType<EngineException>(WebErrors.Translate(timeout, "observe"));
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
    }

    [Theory]
    [InlineData(
        "locator.evaluateAll: Unexpected token \"\" while parsing css selector \"button[type=\"submit\"\". Did you mean to CSS.escape it?"
    )]
    [InlineData("Unknown engine \"nope\" while parsing selector \"nope=button\"")]
    [InlineData("Malformed selector: >>")]
    [InlineData(
        "locator.count: SyntaxError: Failed to execute 'evaluate' on 'Document': The string '//[' is not a valid XPath expression."
    )]
    [InlineData("locator.count: SyntaxError: Invalid regular expression: /(/: Unterminated group")]
    public void Maps_a_selector_Playwright_cannot_parse_to_a_test_code_INVALID_LOCATOR_not_an_engine_fault(string text)
    {
        var error = Assert.IsType<TestException>(WebErrors.Translate(new Exception(text), "locate"));
        Assert.Equal("INVALID_LOCATOR", error.Code);
        Assert.Equal($"locate failed: {text}", error.Message);
    }

    [Fact]
    public void Reads_an_unparsable_selector_as_INVALID_LOCATOR_before_the_stale_words_in_its_message()
    {
        var error = Assert.IsType<TestException>(
            WebErrors.StaleOr(
                new Exception("locator.count: Unknown engine \"nope\" while parsing selector \"nope=gone\" not found"),
                "locate"
            )
        );
        Assert.Equal("INVALID_LOCATOR", error.Code);
    }

    [Theory]
    [InlineData(
        "SyntaxError: Failed to execute 'evaluate' on 'Document': The string '//[' is not a valid XPath expression."
    )]
    [InlineData("SyntaxError: Invalid regular expression: /(/: Unterminated group")]
    public void Keeps_a_generic_XPath_or_regex_failure_outside_a_locator_call_an_engine_fault(string text)
    {
        var error = Assert.IsType<EngineException>(WebErrors.Translate(new Exception(text), "evaluate"));
        Assert.Equal("ENGINE_FAILURE", error.Code);
    }
}
