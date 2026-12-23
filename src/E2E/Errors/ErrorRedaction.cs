// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Redacts the text an error carries. Upstream redacts at the report boundary, <c>serializeError</c> in
/// <c>internal/errors.ts</c>, with the process redactor <c>setErrorRedactor</c> installs. The port has no report
/// boundary, so each place that builds a message from page text redacts it here. Sessions run side by side, so
/// the process redactor is every live session's redactor in turn.
/// </summary>
internal static class ErrorRedaction
{
    private static readonly Lock Gate = new();

    private static Func<string, string>[] _live = [];

    /// <summary>Adds a session's redactor to the process redactor until the result is disposed.</summary>
    public static IDisposable Install(Func<string, string> redact)
    {
        lock (Gate)
        {
            _live = [.. _live, redact];
        }

        return new Installed(redact);
    }

    /// <summary>The process redactor: <paramref name="text"/> with the secrets of every live session replaced.</summary>
    public static string Redact(string text)
    {
        Func<string, string>[] live;
        lock (Gate)
        {
            live = _live;
        }

        return live.Aggregate(text, static (current, redact) => redact(current));
    }

    /// <summary>
    /// A failure with its message and the messages of its causes redacted. A cause that carries no secret stays the
    /// exception that was thrown; one that does is rebuilt with the redacted text, and keeps its type and code when
    /// it is an engine, agent, or configuration exception. The <paramref name="details"/> text is redacted too.
    /// </summary>
    public static TestException Failure(
        string code,
        string message,
        Exception? cause,
        Func<string, string> redact,
        ErrorDetails? details = null
    )
    {
        var inner = Cause(cause, redact);
        var redacted = ErrorSerializer.RedactErrorDetails(details, redact);
        return inner is null
            ? new TestException(code, redact(message)) { Details = redacted }
            : new TestException(code, redact(message), inner) { Details = redacted };
    }

    /// <summary>A serialized error with <paramref name="redact"/> run over its message and details: what a record taken from another session's is put through. Upstream's <c>redactSerializedError</c>.</summary>
    public static SerializedError RedactSerializedError(SerializedError error, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(redact);
        return error with
        {
            Message = redact(error.Message),
            Details = ErrorSerializer.RedactErrorDetails(error.Details, redact),
        };
    }

    internal static Exception? Cause(Exception? cause, Func<string, string> redact)
    {
        if (cause is null)
        {
            return null;
        }

        // The caller's own reason is kept as it is and stays private when the outer error is rebuilt.
        var hidden = ErrorSerializer.HasCallerCause(cause);
        var inner = hidden ? cause.InnerException : Cause(cause.InnerException, redact);
        var message = redact(cause.Message);
        // A value in the details alone is a secret that stays: the cause is rebuilt for it too.
        var redactedDetails = cause is E2EException e2eCause ? Detail(e2eCause, redact) : null;
        if (
            inner == cause.InnerException
            && string.Equals(message, cause.Message, StringComparison.Ordinal)
            && (cause is not E2EException { Details: var details } || redactedDetails == details)
        )
        {
            return cause;
        }

        Exception rebuilt = cause switch
        {
            // Not the constructor that takes `retryable`: it is for engines, and drops the claim of a retryable ENGINE_FAILURE (a busy resource).
            EngineException engine when inner is null => new EngineException(engine.Code, message)
            {
                Mapped = engine.Mapped,
                Retryable = engine.Retryable,
                Details = redactedDetails,
            },
            EngineException engine => new EngineException(engine.Code, message, inner)
            {
                Mapped = engine.Mapped,
                Retryable = engine.Retryable,
                Details = redactedDetails,
            },
            AgentException agent when inner is null => new AgentException(agent.Code, message, agent.Blocked)
            {
                Screenshot = agent.Screenshot,
                FromActionHook = agent.FromActionHook,
                Translated = agent.Translated,
                FromPlainFailure = agent.FromPlainFailure,
                Details = redactedDetails,
            },
            AgentException agent => new AgentException(agent.Code, message, agent.Blocked, inner)
            {
                Screenshot = agent.Screenshot,
                FromActionHook = agent.FromActionHook,
                Translated = agent.Translated,
                FromPlainFailure = agent.FromPlainFailure,
                Details = redactedDetails,
            },
            ConfigurationException config when inner is null => new ConfigurationException(config.Code, message)
            {
                Details = redactedDetails,
            },
            ConfigurationException config => new ConfigurationException(config.Code, message, inner)
            {
                Details = redactedDetails,
            },
            APIRequestError request when inner is null => new APIRequestError(request.Kind, message)
            {
                Details = redactedDetails,
            },
            APIRequestError request => new APIRequestError(request.Kind, message, inner) { Details = redactedDetails },
            E2EException e2e when inner is null => new TestException(e2e.Code, message) { Details = redactedDetails },
            E2EException e2e => new TestException(e2e.Code, message, inner) { Details = redactedDetails },
            _ when inner is null => new TestException("ERROR", message),
            _ => new TestException("ERROR", message, inner),
        };
        return hidden && inner is not null ? ErrorSerializer.WithCallerCause(rebuilt, inner) : rebuilt;
    }

    private static ErrorDetails? Detail(E2EException error, Func<string, string> redact) =>
        ErrorSerializer.RedactErrorDetails(error.Details, redact);

    private sealed class Installed(Func<string, string> redact) : IDisposable
    {
        public void Dispose()
        {
            lock (Gate)
            {
                var index = Array.IndexOf(_live, redact);
                if (index >= 0)
                {
                    _live = [.. _live[..index], .. _live[(index + 1)..]];
                }
            }
        }
    }
}
