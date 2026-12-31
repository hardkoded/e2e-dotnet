// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using CdpErrors = E2E.Engine.Cdp.Errors;

namespace E2E.Electron.Tests.Cdp;

/// <summary>.NET-only: no upstream it. Upstream's <c>stale</c>, <c>notActionable</c>, <c>unsupported</c>, <c>lostFocus</c> and the GONE/NAVIGATION_RACE/CLOSED patterns.</summary>
public sealed class ErrorsTests
{
    [Fact]
    public void Stale_is_a_retryable_node_stale()
    {
        var cause = new Exception("cause");
        var error = CdpErrors.Stale("the node is gone", cause);
        var engineError = Assert.IsType<EngineException>(error);
        Assert.Equal(EngineErrorCodes.NodeStale, engineError.Code);
        Assert.True(engineError.Retryable);
        Assert.Same(cause, engineError.InnerException);
    }

    [Fact]
    public void Stale_without_cause_has_no_inner_exception()
    {
        var error = CdpErrors.Stale("the node is gone");
        var engineError = Assert.IsType<EngineException>(error);
        Assert.Equal(EngineErrorCodes.NodeStale, engineError.Code);
        Assert.True(engineError.Retryable);
        Assert.Null(engineError.InnerException);
    }

    [Fact]
    public void NotActionable_is_not_retryable()
    {
        var error = CdpErrors.NotActionable("the node cannot be enabled");
        var engineError = Assert.IsType<EngineException>(error);
        Assert.Equal(EngineErrorCodes.NotActionable, engineError.Code);
        Assert.False(engineError.Retryable);
    }

    [Fact]
    public void Unsupported_is_not_retryable()
    {
        var error = CdpErrors.Unsupported("no geometry");
        var engineError = Assert.IsType<EngineException>(error);
        Assert.Equal(EngineErrorCodes.UnsupportedCapability, engineError.Code);
        Assert.False(engineError.Retryable);
    }

    [Fact]
    public void LostFocus_is_not_actionable()
    {
        var error = CdpErrors.LostFocus();
        var engineError = Assert.IsType<EngineException>(error);
        Assert.Equal(EngineErrorCodes.NotActionable, engineError.Code);
        Assert.Equal(
            "the element did not keep keyboard focus (the app moved it), so the input would reach another element",
            engineError.Message
        );
        Assert.False(engineError.Retryable);
    }

    [Fact]
    public void GONE_matches_its_phrases()
    {
        Assert.Matches(CdpErrors.GONE.ToString(), "No node found");
        Assert.Matches(CdpErrors.GONE.ToString(), "Node is detached");
        Assert.DoesNotMatch(CdpErrors.GONE.ToString(), "all good");
    }

    [Fact]
    public void NAVIGATION_RACE_matches_its_phrases()
    {
        Assert.Matches(CdpErrors.NAVIGATION_RACE.ToString(), "Execution context was destroyed");
        Assert.DoesNotMatch(CdpErrors.NAVIGATION_RACE.ToString(), "all good");
    }

    [Fact]
    public void CLOSED_matches_its_phrases()
    {
        Assert.Matches(CdpErrors.CLOSED.ToString(), "session detached");
        Assert.DoesNotMatch(CdpErrors.CLOSED.ToString(), "all good");
    }
}
