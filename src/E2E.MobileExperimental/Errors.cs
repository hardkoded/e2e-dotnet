// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>A driver call's failure. Upstream's <c>DriverCallError</c>.</summary>
internal sealed class DriverCallException(DriverFailure failure) : Exception(failure.Message)
{
    public DriverFailure Failure { get; } = failure;
}

/// <summary>Upstream's <c>errors.ts</c>.</summary>
internal static partial class Errors
{
    // .NET-only: marks upstream's `CoveredError`, since `EngineException` is sealed.
    private const string CoveredKey = "E2E.MobileExperimental.Covered";

    public static EngineException Cancelled(string text) => new(EngineErrorCodes.Cancelled, text, retryable: false);

    public static T Answered<T>(Envelope<T> envelope) =>
        envelope.Ok ? envelope.Value! : throw new DriverCallException(envelope.Error!);

    public static string Message(Exception cause) => cause.Message;

    public static DriverFailure? DriverFailureOf(Exception error) =>
        error is DriverCallException call ? call.Failure : (error.InnerException as DriverCallException)?.Failure;

    public static Exception TranslateError(Exception cause, string operation, string? where = null)
    {
        if (IsClassified(cause))
        {
            return cause;
        }

        if (cause is OperationCanceledException)
        {
            return Cancelled($"{operation} cancelled");
        }

        var failure = DriverFailureOf(cause);
        if (failure is null)
        {
            return EngineError(EngineErrorCodes.EngineFailure, $"{operation} failed: {Message(cause)}", cause);
        }

        var text = Described(operation, where, failure);
        if (failure.Delivered)
        {
            return EngineError(EngineErrorCodes.ActionMayHaveCommitted, text, cause);
        }

        return failure.Code switch
        {
            DriverErrorCode.Timeout => EngineError(EngineErrorCodes.OperationTimeout, text, cause),
            DriverErrorCode.Cancelled => EngineError(EngineErrorCodes.Cancelled, text, cause),
            DriverErrorCode.InvalidConfig => new ConfigurationException("INVALID_CONFIG", text, cause),
            DriverErrorCode.InvalidArgument => new TestException("INVALID_ARGUMENT", text, cause),
            DriverErrorCode.AppNotOpen => EngineError(EngineErrorCodes.InvalidState, text, cause),
            DriverErrorCode.AppNotInstalled => new ConfigurationException("TEST_SETUP_FAILED", text, cause),
            DriverErrorCode.ElementNotFound or DriverErrorCode.ElementNotActionable => EngineError(
                EngineErrorCodes.NotActionable,
                text,
                cause
            ),
            DriverErrorCode.UnsupportedCapability => EngineError(EngineErrorCodes.UnsupportedCapability, text, cause),
            _ => EngineError(EngineErrorCodes.EngineFailure, text, cause),
        };
    }

    public static Exception StaleOr(Exception cause, string operation, string? where = null)
    {
        if (IsClassified(cause))
        {
            return cause;
        }

        return DriverFailureOf(cause) is { Code: DriverErrorCode.ElementNotFound, Delivered: false } failure
            ? new EngineException(EngineErrorCodes.NodeStale, $"{operation}: {failure.Message}", retryable: true, cause)
            : TranslateError(cause, operation, where);
    }

    public static bool IsHeldElsewhere(Exception error) => DriverFailureOf(error)?.Code == DriverErrorCode.DeviceBusy;

    public static bool IsUnreadableScreen(Exception error) =>
        DriverFailureOf(error) is { Delivered: false, Retryable: true };

    public static bool IsAppNotOpen(Exception error) => DriverFailureOf(error)?.Code == DriverErrorCode.AppNotOpen;

    public static EngineException Covered(string text)
    {
        var error = new EngineException(EngineErrorCodes.NotActionable, text, retryable: false);
        error.Data[CoveredKey] = true;
        return error;
    }

    public static bool IsCoveredRefusal(Exception cause) => cause.Data.Contains(CoveredKey);

    public static Exception AfterCover(Exception failure, Exception cover) =>
        failure is EngineException engine
            ? new EngineException(
                engine.Code,
                $"{Sentence(engine.Message)} Earlier tries were refused: {cover.Message}",
                engine.Retryable,
                engine
            )
            : failure;

    public static bool IsAppNotInstalled(Exception error) =>
        DriverFailureOf(error)?.Code == DriverErrorCode.AppNotInstalled;

    public static Exception AppNotInstalled(Exception error, string app, string? where, string operation = "open")
    {
        if (!IsAppNotInstalled(error))
        {
            return error;
        }

        var location = where is null ? "" : $" ({where})";
        return new ConfigurationException(
            "TEST_SETUP_FAILED",
            $"{operation} {app} failed: {app} is not installed on the device{location}. Check the bundle id or package name. Install the build with app.install(path), or set the engine's app.appPath and call app.install().",
            error is DriverCallException ? error : error.InnerException!
        );
    }

    public static async Task<T> RunCommand<T>(
        string label,
        Func<Task<T>> work,
        CancellationToken signal,
        string? where = null,
        CancellationToken timeoutSignal = default
    )
    {
        try
        {
            return await Timing.RaceAbortAsync(work, signal, label, timeoutSignal).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            var translated = TranslateError(cause, label, where);
            if (ReferenceEquals(translated, cause))
            {
                throw;
            }

            throw translated;
        }
    }

    private static bool IsClassified(Exception cause) =>
        cause is EngineException or TestException or ConfigurationException or InfrastructureException;

    private static EngineException EngineError(string code, string text, Exception cause) =>
        new(code, text, retryable: false, cause);

    private static string Sentence(string text) => SentenceEnd().IsMatch(text) ? text : $"{text}.";

    private static string FailureText(DriverFailure failure)
    {
        var hint = failure.Hint?.Trim();
        return string.IsNullOrEmpty(hint) ? failure.Message : $"{Sentence(failure.Message)} Hint: {hint}";
    }

    private static string Described(string operation, string? where, DriverFailure failure)
    {
        var place = where is null || failure.Code != DriverErrorCode.EngineFailure ? "" : $" ({where})";
        return $"{operation} failed{place}: {FailureText(failure)}";
    }

    [GeneratedRegex(@"[.!?]\z")]
    private static partial Regex SentenceEnd();
}
