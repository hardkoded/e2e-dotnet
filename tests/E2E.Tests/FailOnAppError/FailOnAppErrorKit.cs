// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.FailOnAppError;

/// <summary>What the ported <c>failOnAppError</c> suites share: the throwing engine, the secret used, and the error lookup.</summary>
internal static class FailOnAppErrorKit
{
    public const string SecretToken = "tok-secret-4242";
    public const string LateKey = "sk-late-provider-key-0123456789";
    public const string Hint =
        ". Read them with app.errors of the context that threw them, or set failOnAppError: false on a test that expects them";

    /// <summary>
    /// An engine whose app throws on every page under <c>/boom</c>, and once as a handle closes after <c>/throws-on-close</c>; a context
    /// the test creates opens a handle of its own.
    /// </summary>
    internal sealed class ThrowingEngine
    {
        private readonly HashSet<int> _throwsOnClose = [];
        private readonly Dictionary<string, string> _errorsByPath = new(StringComparer.Ordinal)
        {
            ["/boom-secret"] = $"leaked {SecretToken}",
            ["/boom-late"] = $"leaked {LateKey}",
        };

        public ThrowingEngine(bool errors = true, IReadOnlyList<SemanticNode>? scene = null, bool counter = false)
        {
            CoreFakeEngine engine = null!;
            engine = new CoreFakeEngine(errors: errors, logs: errors, trackUrl: true, scene: scene, counter: counter)
            {
                OnOpenUrl = (index, url) =>
                {
                    var pathname = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
                    if (pathname == "/throws-on-close")
                    {
                        _throwsOnClose.Add(index);
                    }

                    if (!pathname.StartsWith("/boom", StringComparison.Ordinal))
                    {
                        return Task.CompletedTask;
                    }

                    var message = _errorsByPath.GetValueOrDefault(pathname) ?? $"failed {pathname}";
                    var count = pathname == "/boom-many" ? 600 : 1;
                    for (var each = 0; each < count; each += 1)
                    {
                        Emit(engine, index, count == 1 ? message : $"error {each}");
                    }

                    return Task.CompletedTask;
                },
                OnClose = index =>
                {
                    if (_throwsOnClose.Contains(index))
                    {
                        Emit(engine, index, "thrown as it closed");
                    }

                    return Task.CompletedTask;
                },
            };
            Engine = engine;
        }

        public CoreFakeEngine Engine { get; }

        public EngineHandle Handle => EngineHandleAdapter.ToHandle(Engine);

        private static void Emit(CoreFakeEngine engine, int index, string message) =>
            engine.Emit(
                index,
                new AppLogEntry(
                    AppLogSource.Error,
                    AppLogLevel.Error,
                    message,
                    Error: new ErrorParts("TypeError", message, $"TypeError: {message}\n    at page (app.js:1:1)")
                )
            );
    }

    public static E2E.Reports.ReportError? ErrorOf(RunOutcome outcome, string title) =>
        RunProject.ResultByTitle(outcome, title).Attempts[0].Error;

    public static E2E.Reports.ReportResult ResultOf(RunOutcome outcome, string target, string title) =>
        outcome.Report.Run.Results.FirstOrDefault(result =>
            result.TargetId == target && result.TitlePath is [.., var last] && last == title
        )
        ?? throw new InvalidOperationException(
            $"no result titled \"{title}\" on target \"{target}\"; got: {string.Join(", ", outcome.Report.Run.Results.Select(result => $"{result.TargetId}:{string.Join(' ', result.TitlePath)}"))}"
        );

    public static E2E.Reports.ReportError? ErrorOf(RunOutcome outcome, string target, string title) =>
        ResultOf(outcome, target, title).Attempts[0].Error;

    /// <summary>Each result as <c>&lt;target&gt; &lt;title&gt; &lt;error code or status&gt;</c>, sorted (upstream's <c>summary</c>).</summary>
    public static IReadOnlyList<string> Summary(RunOutcome outcome) =>
        [
            .. outcome
                .Report.Run.Results.Select(result =>
                    $"{result.TargetId} {result.TitlePath[^1]} {result.Attempts[0].Error?.Code ?? result.Status.ToString().ToLowerInvariant()}"
                )
                .OrderBy(line => line, StringComparer.Ordinal),
        ];
}
