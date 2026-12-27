// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.MobileExperimental.Core;
using Translation = E2E.MobileExperimental.Errors;

namespace E2E.MobileExperimental.Tests.Errors;

/// <summary>Upstream's <c>describe('error translation')</c> of <c>errors.test.ts</c>.</summary>
public sealed class ErrorTranslationTests
{
    private static DriverCallException Failed(
        DriverErrorCode code,
        string message,
        Func<DriverFailure, DriverFailure>? rest = null
    )
    {
        var failure = new DriverFailure(code, message);
        return new DriverCallException(rest?.Invoke(failure) ?? failure);
    }

    private static (string Code, bool Retryable, Exception? Cause) Shape(Exception error) =>
        (((E2EException)error).Code, error is EngineException { Retryable: true }, error.InnerException);

    [Fact]
    public void Passes_classified_errors_through_untouched()
    {
        var engine = new EngineException("NOT_ACTIONABLE", "no", retryable: false);
        Assert.Same(engine, Translation.TranslateError(engine, "perform"));
        var runner = new TestException("POLICY_DENIED", "no");
        Assert.Same(runner, Translation.StaleOr(runner, "perform"));
    }

    [Theory]
    [InlineData("Timeout", "OPERATION_TIMEOUT")]
    [InlineData("Cancelled", "CANCELLED")]
    [InlineData("InvalidConfig", "INVALID_CONFIG")]
    [InlineData("InvalidArgument", "INVALID_ARGUMENT")]
    [InlineData("AppNotOpen", "INVALID_STATE")]
    [InlineData("AppNotInstalled", "TEST_SETUP_FAILED")]
    [InlineData("ElementNotFound", "NOT_ACTIONABLE")]
    [InlineData("ElementNotActionable", "NOT_ACTIONABLE")]
    [InlineData("UnsupportedCapability", "UNSUPPORTED_CAPABILITY")]
    [InlineData("DeviceBusy", "ENGINE_FAILURE")]
    [InlineData("EngineFailure", "ENGINE_FAILURE")]
    public void Maps_to_and_to_ACTION_MAY_HAVE_COMMITTED_once_input_was_delivered(string driver, string expected)
    {
        var code = Enum.Parse<DriverErrorCode>(driver);
        var cause = Failed(code, "the device said no");
        Assert.Equal((expected, false, (Exception?)cause), Shape(Translation.TranslateError(cause, "tap")));
        // Delivered and retryable both, which no constructor makes: as upstream's object, it comes off the wire.
        var delivered = new DriverCallException(
            JsonSerializer.Deserialize<DriverFailure>(
                $$"""{"code":"{{JsonNamingPolicy.SnakeCaseUpper.ConvertName(driver)}}","message":"the device said no","delivered":true,"retryable":true}""",
                JsonSerializerOptions.Web
            )!
        );
        Assert.True(delivered.Failure is { Delivered: true, Retryable: true });
        Assert.Equal(
            ("ACTION_MAY_HAVE_COMMITTED", false, (Exception?)delivered),
            Shape(Translation.TranslateError(delivered, "tap"))
        );
    }

    [Fact]
    public void Gives_the_drivers_text_and_hint_and_names_the_session_of_an_engine_failure_alone()
    {
        const string where = "session e2e-0 on iPhone 17";
        var stopped = Failed(DriverErrorCode.EngineFailure, "the runner stopped", f => f.WithHint(" Run doctor "));
        Assert.Equal(
            "tap failed (session e2e-0 on iPhone 17): the runner stopped. Hint: Run doctor",
            Translation.TranslateError(stopped, "tap", where).Message
        );
        var slow = Failed(DriverErrorCode.Timeout, "no answer in 5 s");
        Assert.Equal("tap failed: no answer in 5 s", Translation.TranslateError(slow, "tap", where).Message);
        var hangUp = Translation.TranslateError(new InvalidOperationException("socket hang up"), "snapshot");
        Assert.Equal(
            ("ENGINE_FAILURE", "snapshot failed: socket hang up"),
            (((E2EException)hangUp).Code, hangUp.Message)
        );
    }

    [Fact]
    public void Asks_for_the_locator_again_only_when_the_element_was_gone_before_anything_was_sent()
    {
        var gone = Failed(DriverErrorCode.ElementNotFound, "no Cell \"About\" is where it was");
        var stale = Translation.StaleOr(gone, "perform tap");
        Assert.Equal(("NODE_STALE", true, (Exception?)gone), Shape(stale));
        Assert.Equal("perform tap: no Cell \"About\" is where it was", stale.Message);
        var sent = Translation.StaleOr(
            Failed(DriverErrorCode.ElementNotFound, "gone", f => f.AsDelivered()),
            "perform tap"
        );
        Assert.Equal(("ACTION_MAY_HAVE_COMMITTED", false), (Shape(sent).Code, Shape(sent).Retryable));
        var disabled = Translation.StaleOr(Failed(DriverErrorCode.ElementNotActionable, "disabled"), "perform tap");
        Assert.Equal(("NOT_ACTIONABLE", false), (Shape(disabled).Code, Shape(disabled).Retryable));
    }

    [Fact]
    public void Turns_an_AbortError_into_CANCELLED()
    {
        var error = Translation.TranslateError(new OperationCanceledException("aborted"), "snapshot");
        Assert.Equal("CANCELLED", ((E2EException)error).Code);
    }
}
