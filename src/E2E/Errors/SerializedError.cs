// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Runtime.CompilerServices;
using E2E.Internal;

namespace E2E;

/// <summary>
/// A failure as a report keeps it (upstream's <c>SerializedError</c>): classified, redacted, and bounded. The stack text is not
/// carried: no report reads a stack yet.
/// </summary>
/// <param name="Category"><c>test</c>, <c>configuration</c>, <c>infrastructure</c>, or <c>interrupted</c>.</param>
/// <param name="Code">The stable code of the failure.</param>
/// <param name="Message">The message, redacted, sanitized, and cut to 8 KiB.</param>
/// <param name="Retryable">Whether the caller may observe again and repeat the operation.</param>
/// <param name="Source">The line in the test file the failure unwound through, when the stack named one.</param>
/// <param name="Details">The structured facts of the failure, redacted, sanitized, and bounded; null when there are none.</param>
internal sealed record SerializedError(
    string Category,
    string Code,
    string Message,
    bool Retryable,
    SourceLocation? Source,
    ErrorDetails? Details = null
);

/// <summary>
/// Upstream's <c>classifyError</c> and <c>serializeError</c> (<c>internal/errors.ts</c>): what a thrown value is, in the
/// runner's taxonomy, and the bounded shape a report keeps of it.
/// </summary>
internal static class ErrorSerializer
{
    private const int MaxMessageBytes = 8192;

    /// <summary>
    /// Maximum retries after the engine reports a node as stale. The first retry covers a re-render between reading and acting, and the second
    /// covers another render tick right before the retry lands. A node that disappears faster than that is reported as gone. Upstream's
    /// <c>MAX_STALE_RELOCATIONS</c>.
    /// </summary>
    public const int MaxStaleRelocations = 2;

    private const int MaxCauseDepth = 3;

    /// <summary>Bytes one detail text keeps.</summary>
    private const int MaxDetailBytes = 2048;

    /// <summary>The code a cancelled step carries.</summary>
    public const string Cancelled = "CANCELLED";

    /// <summary>The error of <paramref name="category"/> with <paramref name="code"/> and <paramref name="message"/>, and no cause. Upstream's <c>new E2EError(category, code, message, { retryable })</c>.</summary>
    public static E2EException Rebuild(string category, string code, string message, bool retryable) =>
        category switch
        {
            "configuration" => new ConfigurationException(code, message),
            "infrastructure" when retryable => new EngineException(code, message) { Mapped = true, Retryable = true },
            "infrastructure" => new InfrastructureException(code, message),
            "test" => new TestException(code, message),
            _ => new E2EException(code, message),
        };

    /// <summary>The code, category, and message of a thrown value. A value the runner does not know is a test failure with code <c>ERROR</c>.</summary>
    public static (string Category, string Code, string Message, bool Retryable) Classify(Exception cause)
    {
        return cause switch
        {
            AgentException agent => (
                AgentError.CategoryByCode.GetValueOrDefault(agent.Code, "test"),
                agent.Code,
                agent.Message,
                false
            ),
            TestException test => ("test", test.Code, test.Message, false),
            ConfigurationException configuration => ("configuration", configuration.Code, configuration.Message, false),
            InfrastructureException infrastructure => (
                "infrastructure",
                infrastructure.Code,
                infrastructure.Message,
                false
            ),
            FixtureUseException fixtureUse => ("configuration", fixtureUse.Code, fixtureUse.Message, false),
            EngineException { Mapped: false } engine when IsEngineErrorCode(engine.Code) => ClassifyEngineError(engine),
            EngineException engine => ("infrastructure", engine.Code, engine.Message, engine.Retryable),
            E2EException other => ("test", other.Code, other.Message, false),
            OperationCanceledException => ("interrupted", Cancelled, cause.Message, false),
            _ => ("test", "ERROR", MessageWithCauses(cause), false),
        };
    }

    // Upstream's classifyError runs translateEngineError for any EngineError, so the canonical mapping applies from any surface.
    // The translated error carries no retry claim. Like upstream's asEngineError, only the closed engine code set counts: any other
    // code (APP_UNREACHABLE, WORKER_PROTOCOL) is a runner InfrastructureError upstream, and a Mapped error is one the runner already named.
    private static bool IsEngineErrorCode(string code) =>
        code
            is EngineErrorCodes.NodeStale
                or EngineErrorCodes.FrameNotFound
                or EngineErrorCodes.FrameAmbiguous
                or EngineErrorCodes.NotActionable
                or EngineErrorCodes.ActionMayHaveCommitted
                or EngineErrorCodes.OperationTimeout
                or EngineErrorCodes.Cancelled
                or EngineErrorCodes.UnsupportedCapability
                or EngineErrorCodes.InvalidState
                or EngineErrorCodes.EngineFailure;

    private static (string Category, string Code, string Message, bool Retryable) ClassifyEngineError(
        EngineException engine
    )
    {
        var translated = TranslateEngineError(engine);
        return translated is EngineException infrastructure
            ? ("infrastructure", infrastructure.Code, infrastructure.Message, false)
            : Classify(translated);
    }

    /// <summary>
    /// Upstream's <c>translateEngineError</c> (<c>internal/errors.ts</c>): an engine failure as the test sees it, the engine error kept as the
    /// cause. A stale node is <c>LOCATOR_NOT_FOUND</c>, a missing frame the same, an ambiguous frame is
    /// <c>LOCATOR_AMBIGUOUS</c>, a node that cannot take the action, an action that may have committed, and an operation
    /// that timed out are <c>ACTION_FAILED</c>, and no open app is <c>APP_NOT_OPEN</c>. <c>CANCELLED</c> is an infrastructure failure,
    /// <c>UNSUPPORTED_CAPABILITY</c> a configuration failure, <c>APP_UNREACHABLE</c> an infrastructure failure the runner adds its hint to, and <c>ENGINE_FAILURE</c>, any other engine code, and any error that is no
    /// e2e error are an infrastructure <c>ENGINE_FAILURE</c>. An e2e error that is no engine error is returned as it is.
    /// </summary>
    /// <param name="cause">What the engine threw.</param>
    /// <param name="suffix">Text appended to the message, such as <c>: getByRole("button")</c>.</param>
    /// <param name="waited">True when the wait ran out on the engine's last retry, so a stale node's message says why.</param>
    public static Exception TranslateEngineError(Exception cause, string suffix = "", bool waited = false)
    {
        // A caller's cancel must surface as cancellation, not as an engine failure (.NET-only).
        if (
            cause
            is OperationCanceledException
                or (E2EException and not EngineException)
                or EngineException { Mapped: true }
        )
        {
            return cause;
        }

        if (cause is not EngineException engine)
        {
            return new EngineException(EngineErrorCodes.EngineFailure, cause.Message, cause);
        }

        return engine.Code switch
        {
            EngineErrorCodes.NodeStale => new TestException(
                "LOCATOR_NOT_FOUND",
                "node became stale" + StaleReason(engine, waited) + suffix,
                engine
            ),
            EngineErrorCodes.FrameNotFound => new TestException("LOCATOR_NOT_FOUND", engine.Message + suffix, engine),
            EngineErrorCodes.FrameAmbiguous => new TestException("LOCATOR_AMBIGUOUS", engine.Message + suffix, engine),
            EngineErrorCodes.NotActionable or EngineErrorCodes.ActionMayHaveCommitted => new TestException(
                "ACTION_FAILED",
                engine.Message + suffix,
                engine
            ),
            EngineErrorCodes.OperationTimeout => new TestException(
                "ACTION_FAILED",
                "operation timed out" + suffix,
                engine
            ),
            EngineErrorCodes.Cancelled => new EngineException(
                EngineErrorCodes.Cancelled,
                "operation cancelled",
                engine
            ),
            EngineErrorCodes.UnsupportedCapability => new ConfigurationException(
                EngineErrorCodes.UnsupportedCapability,
                engine.Message,
                engine
            ),
            EngineErrorCodes.InvalidState => new TestException("APP_NOT_OPEN", engine.Message, engine),
            EngineErrorCodes.AppUnreachable => new EngineException(
                EngineErrorCodes.AppUnreachable,
                engine.Message,
                engine
            )
            {
                Mapped = true,
            },
            _ => new EngineException(EngineErrorCodes.EngineFailure, engine.Message, engine),
        };
    }

    // Upstream's waited && engineError.message !== '': a wait that ran out on a retryable stale node says why the read was waiting for.
    private static string StaleReason(EngineException engine, bool waited) =>
        waited && engine.Message != "" ? $" ({engine.Message})" : string.Empty;

    /// <summary>Maps a category to its process exit code (upstream's <c>exitCodeForCategory</c>).</summary>
    public static int ExitCodeForCategory(string category) =>
        category switch
        {
            "configuration" => 2,
            "infrastructure" => 3,
            "internal" => 4,
            "interrupted" => 130,
            _ => 1,
        };

    /// <summary>Combines exit codes for mixed outcomes using precedence 130, 4, 3, 2, 1, 0 (upstream's <c>combineExitCodes</c>).</summary>
    public static int CombineExitCodes(IEnumerable<int> codes)
    {
        var all = codes.ToList();
        return new[] { 130, 4, 3, 2, 1 }.FirstOrDefault(all.Contains);
    }

    /// <summary>
    /// The shape a report keeps of <paramref name="cause"/>. The message is redacted by <paramref name="redact"/> (the process
    /// redactor without one), sanitized, and bounded: an assertion that observed a secret on screen, or a message that quoted one,
    /// must not carry it into the report. <paramref name="source"/> names the line when the caller knows it better than the stack does.
    /// </summary>
    public static SerializedError Serialize(
        Exception cause,
        string? projectRoot = null,
        Func<string, string>? redact = null,
        SourceLocation? source = null
    )
    {
        var (category, code, message, retryable) = Classify(cause);
        redact ??= ErrorRedaction.Redact;
        return new SerializedError(
            category,
            code,
            TextRules.RecordedText(message, redact, MaxMessageBytes),
            retryable,
            source ?? LocateIn(cause, projectRoot),
            cause is E2EException { Details: { } details } ? BoundedDetails(details, redact) : null
        );
    }

    /// <summary>
    /// <paramref name="details"/> with each text field passed through <paramref name="rewrite"/>, an empty result dropped; the counts as they were.
    /// Upstream's <c>mapDetailText</c>.
    /// </summary>
    private static ErrorDetails MapDetailText(ErrorDetails details, Func<string, string> rewrite)
    {
        string? Text(string? text)
        {
            var mapped = text is null ? "" : rewrite(text);
            return mapped.Length == 0 ? null : mapped;
        }

        return new ErrorDetails
        {
            Locator = Text(details.Locator),
            Expected = Text(details.Expected),
            Observed = Text(details.Observed),
            Matches = details.Matches,
            Role = Text(details.Role),
            Name = Text(details.Name),
            TestId = Text(details.TestId),
            WaitedMs = details.WaitedMs,
        };
    }

    /// <summary>
    /// The details of an error a program catches itself with their text fields redacted. Upstream's <c>redactErrorDetails</c>, which rewrites
    /// the error's <c>details</c> in place: a .NET error's <c>Details</c> is read-only, so the redacted details are returned for the caller to
    /// rebuild the error with, as <see cref="ErrorRedaction.Cause"/> does.
    /// </summary>
    public static ErrorDetails? RedactErrorDetails(ErrorDetails? details, Func<string, string> redact) =>
        details is null ? null : MapDetailText(details, redact);

    // Details as the report carries them: text redacted, sanitized, and bounded, empty text dropped, nothing when nothing is left.
    private static ErrorDetails? BoundedDetails(ErrorDetails details, Func<string, string> redact)
    {
        var bounded = MapDetailText(details, text => TextRules.RecordedText(text, redact, MaxDetailBytes));
        return bounded == new ErrorDetails() ? null : bounded;
    }

    // The failure's own frames first, then those of the causes it wraps, innermost last.
    private static SourceLocation? LocateIn(Exception cause, string? projectRoot)
    {
        for (var current = cause; current is not null; current = ReportedCause(current))
        {
            var stack = AbandonedWork.RelocatedStack(current) ?? new StackTrace(current, fNeedFileInfo: true);
            if (Source.Locate(stack, projectRoot) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// What a provisioning hook's failure is reported as: an e2e error stays itself, a caller's cancel is a cancel (an engine may call a
    /// lease that was cancelled a failed one), an engine error of a closed engine code is an infrastructure <c>ENGINE_FAILURE</c> with the
    /// suffix, and anything else, such as an installer's plain exception, is an engine failure. Upstream's <c>translateProvisioningError</c>
    /// (<c>internal/errors.ts</c>). The engine-code split is the one <see cref="Classify"/> uses: an error the runner already named
    /// (<see cref="EngineException.Mapped"/>, or a code outside the closed set) stays as it is.
    /// </summary>
    internal static Exception TranslateProvisioningError(
        Exception cause,
        string suffix,
        CancellationToken cancellationToken
    )
    {
        if (cause is EngineException { Mapped: false, Code: EngineErrorCodes.Cancelled } cancelled)
        {
            // Its message, not TranslateEngineError's generic one: an interrupted prepare names there the leases its rollback could not release.
            return new EngineException(
                EngineErrorCodes.Cancelled,
                string.IsNullOrEmpty(cancelled.Message) ? "operation cancelled" : cancelled.Message,
                cancelled
            )
            {
                Mapped = true,
            };
        }

        // An e2e error the harness named keeps its category, even during a caller's cancel, as upstream's isE2EError does.
        var engineError = cause is EngineException { Mapped: false } engine && IsEngineErrorCode(engine.Code);
        if (cause is E2EException && !engineError)
        {
            return cause;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new EngineException(EngineErrorCodes.Cancelled, "preparing the engine was cancelled", cause);
        }

        if (cause is EngineException { Mapped: false } closed && engineError)
        {
            return new EngineException(EngineErrorCodes.EngineFailure, closed.Message + suffix, closed);
        }

        // An abort that is not the caller's cancel, such as an installer's own timeout, is an engine failure, as upstream makes it.
        return new EngineException(EngineErrorCodes.EngineFailure, cause.Message + suffix, cause);
    }

    /// <summary>
    /// An error's message followed by its causes, innermost last: <c>fetch failed: connect ECONNREFUSED</c>, and for an aggregate its members
    /// joined by <c>; </c>. The detail an operator acts on is often in the inner exception, which a bare message hides. An aggregate lists each
    /// member once, a cause with an empty message contributes its <c>code</c>, and a detail already present in the message is not repeated.
    /// Upstream's <c>messageWithCauses</c>.
    /// </summary>
    internal static string MessageWithCauses(Exception error) => FormatMessage(error, 0);

    private static string FormatMessage(Exception error, int depth)
    {
        var parts = new List<string> { OwnMessage(error) };
        void Append(string text)
        {
            if (text.Length > 0 && !parts.Any(part => ContainsDetail(part, text)))
            {
                parts.Add(text);
            }
        }

        if (error is AggregateException aggregate && depth < MaxCauseDepth)
        {
            var members = aggregate
                .InnerExceptions.Select(member => DescribeCause(member, depth + 1, withCauses: true))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var unreported = members
                .Where(text => text.Length > 0 && !ContainsDetail(OwnMessage(error), text))
                .ToList();
            if (unreported.Count > 0)
            {
                parts.Add(string.Join("; ", unreported));
            }
        }

        // An AggregateException's InnerException is only its first member, which the aggregate already listed; an AggregateError upstream
        // has no cause of its own.
        var current = error is AggregateException ? null : ReportedCause(error);
        for (var currentDepth = depth; current is not null && currentDepth < MaxCauseDepth; currentDepth++)
        {
            Append(DescribeCause(current, currentDepth + 1));
            current = current is AggregateException ? null : ReportedCause(current);
        }

        return string.Join(": ", parts.Where(text => text.Length > 0));
    }

    // What separates details in a cause chain: the causes are joined by ": " and an aggregate's members by "; ".
    private static readonly string[] DetailSeparators = [": ", "; "];

    // Whether the message already carries the detail, bounded by a separator on both sides (upstream's containsDetail).
    private static bool ContainsDetail(string message, string detail)
    {
        if (detail.Length > message.Length)
        {
            return false;
        }

        var padded = $"; {message}; ";
        return DetailSeparators.Any(before =>
            DetailSeparators.Any(after => padded.Contains($"{before}{detail}{after}", StringComparison.Ordinal))
        );
    }

    // .NET's AggregateException.Message appends each member's message in parentheses; upstream's AggregateError carries its own message only.
    private static string OwnMessage(Exception error)
    {
        if (error is not AggregateException aggregate || aggregate.InnerExceptions.Count == 0)
        {
            return error.Message;
        }

        var suffix = " " + string.Join(" ", aggregate.InnerExceptions.Select(member => "(" + member.Message + ")"));
        return aggregate.Message.EndsWith(suffix, StringComparison.Ordinal)
            ? aggregate.Message[..^suffix.Length]
            : aggregate.Message;
    }

    // Errors whose InnerException is the caller's own reason, kept off reports and assertion text (upstream's e2e.caller-cause symbol).
    private static readonly ConditionalWeakTable<Exception, object> CallerCauses = new();
    private static readonly object CallerCauseMark = new();

    /// <summary>
    /// Records that <paramref name="error"/>'s <see cref="Exception.InnerException"/> belongs to the caller alone: assertion matchers may
    /// compare it, but reports and failure text leave it out (upstream's <c>withCallerCause</c>, <c>internal/errors.ts</c>). .NET sets the
    /// inner exception when the error is created, so <paramref name="reason"/> must already be its <see cref="Exception.InnerException"/>.
    /// </summary>
    internal static T WithCallerCause<T>(T error, Exception reason)
        where T : Exception
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(reason);
        if (!ReferenceEquals(error.InnerException, reason))
        {
            throw new InvalidOperationException("The caller cause must be the error's inner exception.");
        }

        CallerCauses.AddOrUpdate(error, CallerCauseMark);
        return error;
    }

    /// <summary>Whether the error's cause belongs to the caller alone, even when a matcher reads through it.</summary>
    internal static bool HasCallerCause(Exception? error) =>
        error is not null && CallerCauses.TryGetValue(error, out _);

    /// <summary>The cause to follow for reporting or redaction: null when the error's cause is the caller's alone.</summary>
    internal static Exception? ReportedCause(Exception error) => HasCallerCause(error) ? null : error.InnerException;

    private static string DescribeCause(Exception cause, int depth, bool withCauses = false)
    {
        if (cause is AggregateException aggregate && depth < MaxCauseDepth)
        {
            var members = aggregate
                .InnerExceptions.Select(member => DescribeCause(member, depth + 1, withCauses: true))
                .Where(text => text.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (members.Count > 0)
            {
                return string.Join("; ", members);
            }
        }

        var message = OwnMessage(cause);
        if (message.Length > 0)
        {
            return withCauses ? FormatMessage(cause, depth) : message;
        }

        // The counterpart of upstream's string `code` property, which .NET keeps in Exception.Data.
        return cause.Data["code"] as string ?? "";
    }
}
