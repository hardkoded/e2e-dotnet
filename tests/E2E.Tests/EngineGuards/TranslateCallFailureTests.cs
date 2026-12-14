// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineGuards;

/// <summary>
/// <c>describe('translateCallFailure')</c> of upstream <c>engine-guards.test.ts</c>. Upstream builds the errors as copies of the contract
/// from another package; the port has one <see cref="EngineException"/>, so these use it.
/// </summary>
public sealed class TranslateCallFailureTests
{
    [Fact]
    public void Partial_Keeps_an_engine_error_from_another_copy_of_the_contract_as_it_is_retryable_included()
    {
        var stale = new EngineException(EngineErrorCodes.NodeStale, "NODE_STALE elsewhere", retryable: true);

        Assert.Same(stale, Timing.TranslateCallFailure(stale, "tap", committed: false));
    }

    [Fact]
    public void Partial_Reports_one_after_input_went_out_as_ACTION_MAY_HAVE_COMMITTED_as_its_own_copys()
    {
        var stale = new EngineException(EngineErrorCodes.NodeStale, "NODE_STALE elsewhere", retryable: true);
        var committed = Assert.IsType<EngineException>(Timing.TranslateCallFailure(stale, "tap", committed: true));
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, committed.Code);
        Assert.False(committed.Retryable);

        var timeout = new EngineException(EngineErrorCodes.OperationTimeout, "timed out elsewhere", retryable: false);
        Assert.Equal(
            EngineErrorCodes.ActionMayHaveCommitted,
            Assert.IsType<EngineException>(Timing.TranslateCallFailure(timeout, "tap", committed: true)).Code
        );

        var refused = new EngineException(EngineErrorCodes.NotActionable, "NOT_ACTIONABLE elsewhere", retryable: false);
        Assert.Same(refused, Timing.TranslateCallFailure(refused, "tap", committed: true));
    }
}
