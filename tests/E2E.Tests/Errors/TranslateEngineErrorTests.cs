// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.Errors;

/// <summary>Upstream's <c>describe('translateEngineError')</c> (<c>tests/unit/errors.test.ts</c>).</summary>
public sealed class TranslateEngineErrorTests
{
    [Fact]
    public void Partial_Keeps_the_code_of_a_runner_error_from_another_module_copy()
    {
        // PARTIAL: .NET loads one copy of an exception type, so upstream's swapped prototype (an error that is not an instance of this
        // runner's E2EError) has no counterpart.
        var translated = Assert.IsType<TestException>(
            ErrorSerializer.TranslateEngineError(new TestException("INVALID_LOCATOR", "bad selector"))
        );

        Assert.Equal("INVALID_LOCATOR", translated.Code);
        Assert.Equal("bad selector", translated.Message);
    }

    [Fact]
    public void Says_why_an_engine_kept_asking_to_read_again_only_for_a_wait_that_ran_out_on_that()
    {
        const string reason = "the window was read only in part";
        const string locator = ": getByRole(\"button\")";
        static TestException Stale(string message, bool waited) =>
            Assert.IsType<TestException>(
                ErrorSerializer.TranslateEngineError(
                    new EngineException(EngineErrorCodes.NodeStale, message, true, null),
                    locator,
                    waited
                )
            );

        var waited = Stale(reason, true);
        Assert.Equal("LOCATOR_NOT_FOUND", waited.Code);
        Assert.Equal($"node became stale ({reason}){locator}", waited.Message);
        Assert.Equal($"node became stale{locator}", Stale(reason, false).Message);
        Assert.Equal($"node became stale{locator}", Stale("", true).Message);
    }
}
