// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using Marks = E2E.Internal.UnservedModel;

namespace E2E.Tests.UnservedModel;

/// <summary>
/// The "unservedModelError" describe of <c>unserved-model.test.ts</c>: a marked provider failure is the run-stopping <c>MODEL_UNAVAILABLE</c>,
/// told apart from a missing model and from any other failure. The AI SDK's <c>APICallError</c> is the port's <see cref="AgentException"/>
/// and its <c>RetryError</c> is <see cref="RetryError"/>.
/// </summary>
public sealed class UnservedModelErrorTests
{
    private const string Explanation = "GitHub Copilot does not serve claude-haiku-4.5 to this account";

    /// <summary>The error one refused call raises, before any constructor looked at it. An <see cref="HttpRequestException"/>, not an <see cref="AgentException"/>: upstream's is the SDK's <c>APICallError</c>, which is no agent error.</summary>
    private static HttpRequestException Refusal() => new("The requested model is not supported.");

    [Fact]
    public void Turns_a_failure_the_constructor_marked_into_MODEL_UNAVAILABLE_carrying_its_explanation_and_hands_that_error_back_as_is()
    {
        var error = ModelHttp.UnservedModelError(Marks.MarkUnservedModel(Refusal(), Explanation));
        Assert.Equal("MODEL_UNAVAILABLE", error?.Code);
        Assert.Equal(Explanation, error?.Message);
        Assert.True(ModelHttp.IsUnservedModelError(error));
        Assert.Same(error, ModelHttp.UnservedModelError(error));
    }

    [Fact]
    public void Reads_the_attempt_that_failed_inside_a_spent_retry_chain_but_not_a_chain_the_deadline_cut_short()
    {
        var spent = new RetryError(
            "Failed after 2 attempts",
            [Refusal(), Marks.MarkUnservedModel(Refusal(), Explanation)]
        );
        Assert.Equal(Explanation, ModelHttp.UnservedModelError(spent)?.Message);
        var aborted = new RetryError("aborted", [Marks.MarkUnservedModel(Refusal(), Explanation)], "abort");
        Assert.Null(ModelHttp.UnservedModelError(aborted));
    }

    [Fact]
    public void Leaves_an_unmarked_failure_alone_the_same_body_included_the_mark_is_the_constructors_to_give()
    {
        Assert.Null(ModelHttp.UnservedModelError(Refusal()));
        Assert.Null(
            ModelHttp.UnservedModelError(new InvalidOperationException("The requested model is not supported."))
        );
        Assert.Null(Marks.UnservedModelExplanation(Refusal()));
        Assert.Null(Marks.UnservedModelExplanation("not an error"));
    }

    [Fact]
    public void Is_told_apart_from_a_model_that_was_never_configured()
    {
        Assert.False(
            ModelHttp.IsUnservedModelError(new AgentException("MODEL_UNAVAILABLE", "the agent requires a model"))
        );
        Assert.False(ModelHttp.IsUnservedModelError(new InvalidOperationException("MODEL_UNAVAILABLE")));
    }
}
