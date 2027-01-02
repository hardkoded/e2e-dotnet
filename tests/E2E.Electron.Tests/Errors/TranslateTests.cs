// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Errors;

/// <summary>Ported from <c>describe('translate')</c> in upstream's <c>packages/electron/tests/unit/errors.test.ts</c>.</summary>
public sealed class TranslateTests
{
    private static string Code(Exception cause, bool committed) =>
        ((EngineException)ElectronErrors.Translate(cause, "tap", committed)).Code;

    [Fact]
    public void Leaves_a_refusal_by_policy_or_of_the_tests_own_input_as_it_is()
    {
        var denied = new ConfigurationException("POLICY_DENIED", "withheld");
        var invalid = new TestException("INVALID_ARGUMENT", "no file");
        Assert.Same(denied, ElectronErrors.Translate(denied, "screenshot", true));
        Assert.Same(invalid, ElectronErrors.Translate(invalid, "setInputFiles", true));
        // The machine's failure, a download of ffmpeg, keeps its code.
        var download = new InfrastructureException("ELECTRON_INSTALL_FAILED", "downloading ffmpeg failed: HTTP 500");
        Assert.Same(download, ElectronErrors.Translate(download, "video start", false));
    }

    [Fact]
    public void Maps_a_protocol_failure_by_what_went_away()
    {
        Assert.Equal(
            "INVALID_STATE",
            Code(new InvalidOperationException("Accessibility.getFullAXTree: session detached"), false)
        );
        Assert.Equal(
            "NODE_STALE",
            Code(new InvalidOperationException("DOM.resolveNode: No node with given id found"), false)
        );
        Assert.Equal(
            "NODE_STALE",
            Code(new InvalidOperationException("Node is detached: it is no longer in the document"), false)
        );
        Assert.Equal(
            "NODE_STALE",
            Code(new InvalidOperationException("Runtime.callFunctionOn: Could not find object with given id"), false)
        );
        Assert.Equal(
            "NODE_STALE",
            Code(new InvalidOperationException("Runtime.evaluate: Inspected target navigated or closed"), false)
        );
        Assert.Equal(
            "NODE_STALE",
            Code(new InvalidOperationException("Runtime.evaluate: Cannot find default execution context"), false)
        );
        Assert.Equal("ENGINE_FAILURE", Code(new InvalidOperationException("something else"), false));
    }

    [Fact]
    public void Never_reports_a_failure_after_input_as_retryable()
    {
        Exception[] causes =
        [
            new InvalidOperationException("Target closed"),
            new InvalidOperationException("No node with given id found"),
            new InvalidOperationException("Runtime.callFunctionOn: Could not find object with given id"),
            new InvalidOperationException("something else"),
            new EngineException(EngineErrorCodes.OperationTimeout, "timed out", false),
            new EngineException(EngineErrorCodes.Cancelled, "cancelled", false),
            new EngineException(EngineErrorCodes.NodeStale, "gone", true),
        ];
        foreach (var cause in causes)
        {
            var translated = (EngineException)ElectronErrors.Translate(cause, "tap", true);
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", translated.Code);
            Assert.False(translated.Retryable);
        }
    }

    [Fact]
    public void Keeps_an_engine_error_that_is_no_timeout_and_not_retryable_input_sent_or_not()
    {
        var refused = new EngineException(EngineErrorCodes.NotActionable, "it is disabled", false);
        Assert.Same(refused, ElectronErrors.Translate(refused, "tap", true));
        Assert.Same(refused, ElectronErrors.Translate(refused, "tap", false));
    }
}
