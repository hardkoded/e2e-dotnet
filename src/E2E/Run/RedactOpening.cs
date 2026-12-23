// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>The one way an error leaves a host's opening: classified, redacted, and stripped of its cause. Upstream's <c>run/redact-opening.ts</c>.</summary>
/// <remarks>.NET-only name: a C# member cannot share the name of its type, so the file's <c>redactOpening</c> lives in this class.</remarks>
internal static class OpeningRedaction
{
    /// <summary>Opening errors go straight to the caller (another test runner, an <c>E2E</c> program), never through a report writer. Upstream's <c>redactOpening</c>.</summary>
    public static async Task<T> RedactOpening<T>(Func<Task<T>> open)
    {
        try
        {
            return await open().ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw Sanitize(cause);
        }
    }

    /// <summary>
    /// The error as it may leave the host: classified, redacted of every secret the process knows, and stripped of its cause. Upstream's
    /// <c>redactOpeningError</c>.
    /// </summary>
    internal static E2EException Sanitize(Exception cause) => RedactedCopy(cause, OpenSession.Redact);

    /// <summary>
    /// Rebuilds <paramref name="cause"/> from sanitized fields, because an engine error can carry secrets in arbitrary properties: classified, its text and
    /// screenshot path redacted, a custom code that holds a secret replaced by the generic code of its category, and no inner exception. Upstream's <c>redactedCopy</c>.
    /// </summary>
    /// <remarks>
    /// Upstream also deletes the stack the new error captured, so a stackless source stays stackless. A .NET exception has no stack until it is thrown, and the
    /// runtime owns the one it gets then, so the copy carries none to delete.
    /// </remarks>
    internal static E2EException RedactedCopy(Exception cause, Func<string, string> redact)
    {
        // Arbitrary engine causes can carry non-text secret data; only the sanitized record crosses out. The stack and the inner exception stay behind.
        var safe = ErrorSerializer.Serialize(cause, null, redact);
        if (cause is AgentException agent)
        {
            return new AgentException(agent.Code, safe.Message, agent.Blocked)
            {
                Screenshot = agent.Screenshot is null ? null : redact(agent.Screenshot),
                FromActionHook = agent.FromActionHook,
                Translated = agent.Translated,
                FromPlainFailure = agent.FromPlainFailure,
                Details = safe.Details,
            };
        }

        var code = string.Equals(redact(safe.Code), safe.Code, StringComparison.Ordinal)
            ? safe.Code
            : safe.Category switch
            {
                "configuration" => "INVALID_CONFIG",
                "infrastructure" => "ENGINE_FAILURE",
                _ => "ERROR",
            };
        return safe.Category switch
        {
            "configuration" => new ConfigurationException(code, safe.Message) { Details = safe.Details },
            // Not the constructor that takes `retryable`: it is for engines, and drops the claim of a retryable ENGINE_FAILURE (a busy resource).
            "infrastructure" => new EngineException(code, safe.Message)
            {
                Mapped = true,
                Retryable = safe.Retryable,
                Details = safe.Details,
            },
            "test" => new TestException(code, safe.Message) { Details = safe.Details },
            _ => new E2EException(code, safe.Message) { Details = safe.Details },
        };
    }
}
