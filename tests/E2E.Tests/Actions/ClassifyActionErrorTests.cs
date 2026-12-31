// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Actions;

/// <summary>Every Playwright failure of a locator action lands on the right contract code.</summary>
public sealed class ClassifyActionErrorTests
{
    private static readonly string[] PreDispatchLog =
    [
        "waiting for getByRole('button')",
        "locator resolved to <button>Go</button>",
        "attempting click action",
        "waiting for element to be visible, enabled and stable",
        "element is not stable",
        "retrying click action",
    ];

    private static readonly string[] PostDispatchLog =
    [
        .. PreDispatchLog[..4],
        "element is visible, enabled and stable",
        "scrolling into view if needed",
        "done scrolling",
        "performing click action",
        "click action done",
        "waiting for scheduled navigations to finish",
    ];

    private static readonly LocatorAction Tap = new LocatorAction.Tap();

    [Fact]
    public void Passes_classified_errors_through_untouched_whatever_their_class()
    {
        var engine = new EngineException(EngineErrorCodes.NodeStale, "gone", retryable: true);
        Assert.Same(engine, WebErrors.ClassifyAction(engine, Tap));
        var runner = new TestException("INVALID_ARGUMENT", "bad");
        Assert.Same(runner, WebErrors.ClassifyAction(runner, Tap));
    }

    [Fact]
    public void Decides_an_unparsable_selector_before_the_message_shaped_branches_that_would_call_it_stale()
    {
        var raw = new PlaywrightException(
            "locator.click: Unknown engine \"nope\" while parsing selector \"nope=not found\""
        );
        var error = Assert.IsType<TestException>(WebErrors.ClassifyAction(raw, Tap));
        Assert.Equal("INVALID_LOCATOR", error.Code);
        Assert.Same(raw, error.InnerException);
    }

    [Theory]
    [InlineData("strict mode violation: 2 elements", "NODE_STALE", true)]
    [InlineData(
        "strict mode violation: 2 elements\nCall log:\n  - move and down action done",
        "ACTION_MAY_HAVE_COMMITTED",
        false
    )]
    [InlineData(
        "strict mode violation: getByText('performing click action') resolved to 2 elements:\n    1) <p>click action done</p>\nCall log:\n  - waiting for getByText('performing click action')",
        "NODE_STALE",
        true
    )]
    [InlineData("element is detached from the DOM", "NODE_STALE", true)]
    [InlineData("Element is not an <input>, <textarea> or [contenteditable] element", "NOT_ACTIONABLE", false)]
    [InlineData("Target page, context or browser has been closed", "ENGINE_FAILURE", false)]
    public void Maps_text_to_code(string text, string code, bool retryable)
    {
        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(new PlaywrightException(text), Tap));

        Assert.Equal(code, error.Code);
        Assert.Equal(retryable, error.Retryable);
    }

    [Theory]
    [InlineData("fill", "locator.fill: Error: Input of type \"checkbox\" cannot be filled")]
    [InlineData("fill", "locator.fill: Error: Cannot type text into input[type=number]")]
    [InlineData("clear", "locator.fill: Error: Input of type \"checkbox\" cannot be filled")]
    public void Rejects_an_incompatible_action(string kind, string text)
    {
        LocatorAction action = kind == "clear" ? new LocatorAction.Clear() : new LocatorAction.Fill("abc");
        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(new PlaywrightException(text), action));

        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.False(error.Retryable);
    }

    [Fact]
    public void Rejects_multiple_files_for_a_single_file_input()
    {
        var cause = new PlaywrightException(
            "elementHandle.setInputFiles: Error: Non-multiple file input can only accept single file"
        );
        var error = Assert.IsType<TestException>(
            WebErrors.ClassifyAction(cause, new LocatorAction.SetInputFiles(["a", "b"]))
        );

        Assert.Equal("INVALID_ARGUMENT", error.Code);
    }

    [Fact]
    public void Maps_a_timeout_whose_log_ends_before_the_dispatch_to_NOT_ACTIONABLE()
    {
        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(PwTimeout(PreDispatchLog), Tap));

        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.False(error.Retryable);
        Assert.Contains("tap did not become actionable", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Target page, context or browser has been closed")]
    [InlineData("Unable to adopt element handle from a different document")]
    [InlineData("Frame has been detached.")]
    public void Maps_a_closed_target_failure_whose_log_names_a_blocker_to_NOT_ACTIONABLE(string headline)
    {
        var raw = new PlaywrightException(
            $"{headline}\nCall log:\n  - attempting click action (trial run)\n"
                + "    2 × waiting for element to be visible, enabled and stable\n"
                + "      - element is not enabled\n"
                + "    - retrying click action (trial run)\n"
        );

        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(raw, new LocatorAction.Check()));

        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.False(error.Retryable);
        Assert.Contains("check did not become actionable in time: ", error.Message, StringComparison.Ordinal);
        Assert.Contains("element is not enabled", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_a_closed_target_failure_without_a_blocker_an_ENGINE_FAILURE()
    {
        var raw = new PlaywrightException(
            "Frame has been detached.\nCall log:\n  - attempting click action\n"
                + "    - waiting for element to be visible, enabled and stable\n"
        );

        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(raw, Tap));

        Assert.Equal("ENGINE_FAILURE", error.Code);
    }

    [Fact]
    public void Cuts_a_not_actionable_timeout_to_its_headline_and_the_last_blocker_the_log_names()
    {
        string[] covered =
        [
            .. PreDispatchLog[..4],
            "element is visible, enabled and stable",
            "<div class=\"toast\">…</div> intercepts pointer events",
            "retrying click action",
            "waiting 100ms",
            "<div data-popover=\"true\">…</div> intercepts pointer events",
            "retrying click action",
        ];
        Assert.Equal(
            "tap did not become actionable in time: locator.click: Timeout 5000ms exceeded. <div data-popover=\"true\">…</div> intercepts pointer events",
            WebErrors.ClassifyAction(PwTimeout(covered), Tap).Message
        );
        Assert.Equal(
            "tap did not become actionable in time: locator.click: Timeout 5000ms exceeded. element is not stable",
            WebErrors.ClassifyAction(PwTimeout(PreDispatchLog), Tap).Message
        );
        var compressed = new System.TimeoutException(
            "locator.click: Timeout 5000ms exceeded.\nCall log:\n  - attempting click action\n    2 × waiting for element to be visible, enabled and stable\n      - element is not enabled\n    - retrying click action\n"
        );
        Assert.Equal(
            "tap did not become actionable in time: locator.click: Timeout 5000ms exceeded. element is not enabled",
            WebErrors.ClassifyAction(compressed, Tap).Message
        );
    }

    [Fact]
    public void Rounds_a_fractional_Playwright_timeout_up_to_whole_milliseconds()
    {
        // Playwright dims each call-log line when the terminal takes color.
        var scroll = new System.TimeoutException(
            "locator.scrollIntoViewIfNeeded: Timeout 1622.4099999999999ms exceeded.\nCall log:\n"
                + "\u001b[2m  - attempting scroll into view action\u001b[22m\n"
                + "\u001b[2m    - waiting for element to be stable\u001b[22m\n"
                + "\u001b[2m      - element is not stable\u001b[22m\n"
        );

        Assert.Equal(
            "scrollIntoView did not become actionable in time: locator.scrollIntoViewIfNeeded: Timeout 1623ms exceeded. element is not stable",
            WebErrors.ClassifyAction(scroll, new LocatorAction.ScrollIntoView()).Message
        );
    }

    // .NET-only: Playwright for .NET writes its timeout headline bare, without the `<call>:` prefix upstream's headline carries, so the
    // rounding matches that shape too. No upstream `it` covers it.
    [Fact]
    public void Rounds_a_bare_fractional_Playwright_timeout_up_to_whole_milliseconds()
    {
        var scroll = new System.TimeoutException(
            "Timeout 1622.4099999999999ms exceeded.\nCall log:\n  - element is not stable\n"
        );

        Assert.Equal(
            "tap did not become actionable in time: Timeout 1623ms exceeded. element is not stable",
            WebErrors.ClassifyAction(scroll, Tap).Message
        );
    }

    [Fact]
    public void Redacts_a_sensitive_fill_value_that_reads_like_a_timeout_headline_whatever_the_rounding_matches()
    {
        const string secret = "cart.total: Timeout 1.5ms exceeded";
        var raw = new System.TimeoutException(
            $"locator.fill: Timeout 800ms exceeded.\nCall log:\n  - fill(\"{secret}\")\n"
        );

        var error = WebErrors.ClassifyAction(raw, new LocatorAction.Fill(secret, Sensitive: true));

        Assert.Contains("fill(\"[redacted]\")", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("1.5ms", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Leaves_a_fractional_timeout_in_the_call_log_or_in_an_error_that_only_reads_like_a_timeout_as_written()
    {
        var quoted = PwTimeout(["waiting for getByText('cart.total: Timeout 1.5ms exceeded')"]);
        Assert.Equal(
            "tap did not become actionable in time: " + quoted.Message,
            WebErrors.ClassifyAction(quoted, Tap).Message
        );
        var thrown = new Exception("elementHandle.evaluate: Timeout 1.5ms exceeded");
        Assert.Equal(
            "blur did not become actionable in time: elementHandle.evaluate: Timeout 1.5ms exceeded",
            WebErrors.ClassifyAction(thrown, new LocatorAction.Blur()).Message
        );
    }

    [Fact]
    public void Keeps_a_not_actionable_timeout_whole_when_its_log_names_no_blocker()
    {
        foreach (
            var log in new[]
            {
                new[] { "waiting for getByRole('button')" },
                new[] { "waiting for getByText('element is not visible')" },
            }
        )
        {
            var waiting = PwTimeout(log);
            Assert.Equal(
                "tap did not become actionable in time: " + waiting.Message,
                WebErrors.ClassifyAction(waiting, Tap).Message
            );
        }
    }

    [Fact]
    public void Maps_a_timeout_whose_log_reached_the_dispatch_to_ACTION_MAY_HAVE_COMMITTED()
    {
        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(PwTimeout(PostDispatchLog), Tap));

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        Assert.False(error.Retryable);
        Assert.Contains("after its input was dispatched", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Treats_a_log_that_stopped_at_performing_as_uncertain_the_input_may_be_in_flight()
    {
        var inFlight = PostDispatchLog[..(Array.IndexOf(PostDispatchLog, "performing click action") + 1)];

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", WebErrors.ClassifyAction(PwTimeout(inFlight), Tap).Code);
    }

    [Fact]
    public void Keeps_an_action_the_operation_deadline_cut_off_before_any_input_as_the_engine_reported_it()
    {
        var cut = new EngineException(EngineErrorCodes.OperationTimeout, "tap timed out", retryable: false);

        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(cut, Tap));

        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.Same(cut, error);
    }

    [Fact]
    public void Cuts_an_action_the_operation_deadline_cut_off_after_input_to_uncertain_may_have_committed()
    {
        var cut = new EngineException(EngineErrorCodes.OperationTimeout, "tap timed out", retryable: false);

        var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(cut, Tap, sent: true));

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        Assert.False(error.Retryable);
        Assert.Same(cut, error.InnerException);
    }

    [Fact]
    public void Keeps_a_bare_timeout_without_a_call_log_a_plain_actionability_miss()
    {
        var error = new System.TimeoutException("Timeout 5000ms exceeded");

        Assert.Equal("NOT_ACTIONABLE", WebErrors.ClassifyAction(error, new LocatorAction.Press("Enter")).Code);
    }

    [Fact]
    public void Never_echoes_a_sensitive_fill_value_in_the_message_or_through_the_cause()
    {
        const string secret = "hunter2-plaintext";
        var raw = new PlaywrightException(
            $"locator.fill(\"{secret}\"): Element is not an <input>, <textarea> or [contenteditable] element"
        );

        var error = Assert.IsType<EngineException>(
            WebErrors.ClassifyAction(raw, new LocatorAction.Fill(secret, Sensitive: true))
        );

        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.DoesNotContain(secret, error.Message, StringComparison.Ordinal);
        Assert.Contains("[redacted]", error.Message, StringComparison.Ordinal);
        Assert.Null(error.InnerException);
    }

    [Fact]
    public void Keeps_the_raw_cause_for_an_ordinary_fill()
    {
        var raw = new PlaywrightException("Element is not an <input>");

        var error = Assert.IsType<EngineException>(
            WebErrors.ClassifyAction(raw, new LocatorAction.Fill("gamma", Sensitive: false))
        );

        Assert.Same(raw, error.InnerException);
    }

    [Fact]
    public void Says_a_select_has_no_such_option_when_that_is_why_selectOption_timed_out()
    {
        var missing = SelectTimeout([
            "attempting select option action",
            "did not find some options",
            "retrying select option action",
        ]);
        (LocatorAction Action, string Wanted)[] cases =
        [
            (new LocatorAction.Select("Poland"), "labeled \"Poland\""),
            (new LocatorAction.Select(new SelectOption { Label = "Poland" }), "labeled \"Poland\""),
            (new LocatorAction.Select(new SelectOption { Value = "pl" }), "with value \"pl\""),
            (new LocatorAction.Select(new SelectOption { Index = 190 }), "at index 190"),
        ];
        foreach (var (action, wanted) in cases)
        {
            var error = Assert.IsType<EngineException>(WebErrors.ClassifyAction(missing, action));
            Assert.Equal("NOT_ACTIONABLE", error.Code);
            Assert.False(error.Retryable);
            Assert.Equal($"selectOption found no option {wanted}: {missing.Message}", error.Message);
        }

        // A select that was disabled while its options loaded, then enabled without the option.
        var loaded = SelectTimeout([
            "element is not enabled",
            "retrying select option action",
            "did not find some options",
        ]);
        Assert.StartsWith(
            "selectOption found no option labeled \"Poland\": ",
            WebErrors.ClassifyAction(loaded, new LocatorAction.Select("Poland")).Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Reports_a_select_that_became_disabled_after_an_earlier_attempt_found_no_option()
    {
        var disabled = SelectTimeout([
            "did not find some options",
            "retrying select option action",
            "element is not enabled",
            "retrying select option action",
            "waiting 500ms",
        ]);
        Assert.Equal(
            "selectOption did not become actionable in time: Timeout 5000ms exceeded. element is not enabled",
            WebErrors.ClassifyAction(disabled, new LocatorAction.Select("Poland")).Message
        );
    }

    [Fact]
    public void Reports_any_later_Playwright_blocker_over_an_earlier_missing_option()
    {
        foreach (var blocker in new[] { "option being selected is not enabled", "element is inert" })
        {
            var later = SelectTimeout([
                "did not find some options",
                "retrying select option action",
                blocker,
                "retrying select option action",
            ]);
            Assert.Equal(
                $"selectOption did not become actionable in time: Timeout 5000ms exceeded. {blocker}",
                WebErrors.ClassifyAction(later, new LocatorAction.Select("Poland")).Message
            );
        }
    }

    [Fact]
    public void Rounds_only_the_timeout_headline_when_reporting_a_missing_option()
    {
        var missing = SelectTimeout(
            ["waiting for getByText('cart.total: Timeout 1.5ms exceeded')", "did not find some options"],
            "1100.25"
        );
        Assert.Equal(
            $"selectOption found no option labeled \"Poland\": {missing.Message.Replace("1100.25ms", "1101ms", StringComparison.Ordinal)}",
            WebErrors.ClassifyAction(missing, new LocatorAction.Select("Poland")).Message
        );
    }

    [Fact]
    public void Keeps_the_old_headline_when_a_missing_option_is_not_why_selectOption_timed_out()
    {
        const string Unchanged = "selectOption did not become actionable in time: ";
        var select = new LocatorAction.Select("Poland");
        // The select itself never appeared: the log says nothing about options.
        Assert.StartsWith(
            Unchanged,
            WebErrors.ClassifyAction(SelectTimeout(["waiting for locator('#country')"]), select).Message,
            StringComparison.Ordinal
        );
        // A select that never became enabled is not a missing option.
        Assert.StartsWith(
            Unchanged,
            WebErrors
                .ClassifyAction(SelectTimeout(["element is not enabled", "retrying select option action"]), select)
                .Message,
            StringComparison.Ordinal
        );
        // Only a whole call-log line counts: a locator that quotes the words is not the cause.
        Assert.StartsWith(
            Unchanged,
            WebErrors
                .ClassifyAction(SelectTimeout(["waiting for getByText(\"did not find some options\")"]), select)
                .Message,
            StringComparison.Ordinal
        );
        // Another action never gets the select headline.
        Assert.StartsWith(
            "tap did not become actionable in time: ",
            WebErrors.ClassifyAction(SelectTimeout(["did not find some options"]), Tap).Message,
            StringComparison.Ordinal
        );
    }

    // A `selectOption` timeout whose call log holds these lines, as Playwright prints them. Playwright for .NET writes the headline
    // bare, without the `<call>:` prefix.
    private static System.TimeoutException SelectTimeout(IEnumerable<string> log, string timeout = "5000")
    {
        return new System.TimeoutException(
            $"Timeout {timeout}ms exceeded.\nCall log:\n" + string.Join('\n', log.Select(line => "  - " + line)) + "\n"
        );
    }

    // Playwright for .NET reports a timeout as a TimeoutException.
    private static System.TimeoutException PwTimeout(IEnumerable<string> callLog)
    {
        return new System.TimeoutException(
            "locator.click: Timeout 5000ms exceeded.\nCall log:\n"
                + string.Join('\n', callLog.Select(line => "  - " + line))
                + "\n"
        );
    }
}
