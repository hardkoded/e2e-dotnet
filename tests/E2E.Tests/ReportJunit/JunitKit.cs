// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportJunit;

/// <summary>
/// The helpers upstream's <c>unit/report-junit.test.ts</c> declares at the top and the bottom of the file (<c>assertWellFormed</c>, <c>render</c>,
/// <c>rootAttributes</c>, <c>shotArtifact</c>, <c>failedWithShot</c>), over the report builders the CTRF tests share (<see cref="E2E.Tests.ReportCtrf.CtrfKit"/>,
/// upstream's <c>tests/helpers/report.ts</c>).
/// </summary>
internal static partial class JunitKit
{
    /// <summary>The file declaration every document starts with.</summary>
    public const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n";

    [GeneratedRegex("&(?!(?:amp|lt|gt|quot|apos|#\\d+|#x[0-9a-fA-F]+);)", RegexOptions.ECMAScript)]
    private static partial Regex EntityOnly();

    [GeneratedRegex(
        "^<([A-Za-z_][\\w.-]*)((?:\\s+[A-Za-z_][\\w.-]*=\"[^\"<]*\")*)\\s*(\\/?)>$",
        RegexOptions.ECMAScript
    )]
    private static partial Regex StartTag();

    [GeneratedRegex("<[^>]*>|[^<]+", RegexOptions.ECMAScript)]
    private static partial Regex Tokens();

    [GeneratedRegex("<testsuites ([^>]*)>", RegexOptions.ECMAScript)]
    private static partial Regex RootTag();

    [GeneratedRegex("(\\w+)=\"([^\"]*)\"", RegexOptions.ECMAScript)]
    private static partial Regex Attribute();

    /// <summary>XML 1.0 <c>Char</c>, over code points: a lone surrogate is a code point of its own and falls outside every range.</summary>
    private static bool OnlyXmlChars(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                index++;
            }
            else if (!(c is '\t' or '\n' or '\r' || (c >= 0x20 && c <= 0xD7FF) || (c >= 0xE000 && c <= 0xFFFD)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Strict well-formedness check standing in for a parser: every code unit is an XML 1.0 character, tags nest and close by name, attributes are
    /// double-quoted without raw <c>&lt;</c>, and every <c>&amp;</c> is an entity (upstream's <c>assertWellFormed</c>).
    /// </summary>
    public static void AssertWellFormed(string xml)
    {
        if (!OnlyXmlChars(xml))
        {
            throw new InvalidOperationException($"XML contains a forbidden character:\n{xml}");
        }

        if (!xml.StartsWith(Declaration, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("missing XML declaration");
        }

        var body = xml[Declaration.Length..];
        Stack<string> stack = [];
        var roots = 0;
        foreach (var token in Tokens().Matches(body).Select(match => match.Value))
        {
            if (token.StartsWith("</", StringComparison.Ordinal))
            {
                var name = token[2..^1].Trim();
                if (!stack.TryPop(out var open) || open != name)
                {
                    throw new InvalidOperationException($"unbalanced close tag {token}");
                }

                continue;
            }

            if (token.StartsWith('<'))
            {
                var match = StartTag().Match(token);
                if (!match.Success)
                {
                    throw new InvalidOperationException($"malformed tag {token}");
                }

                if (EntityOnly().IsMatch(match.Groups[2].Value))
                {
                    throw new InvalidOperationException($"raw ampersand in {token}");
                }

                if (stack.Count == 0)
                {
                    roots++;
                }

                if (match.Groups[3].Value != "/")
                {
                    stack.Push(match.Groups[1].Value);
                }

                continue;
            }

            if (EntityOnly().IsMatch(token))
            {
                throw new InvalidOperationException($"raw ampersand in text \"{token}\"");
            }

            if (stack.Count == 0 && token.Trim() != "")
            {
                throw new InvalidOperationException($"text outside the root: \"{token}\"");
            }
        }

        if (stack.Count != 0)
        {
            throw new InvalidOperationException($"unclosed elements: {string.Join(", ", stack)}");
        }

        if (roots != 1)
        {
            throw new InvalidOperationException($"expected one root element, found {roots}");
        }
    }

    /// <summary>Renders and asserts well-formedness, so every case below also parses (upstream's <c>render</c>, named apart from the CTRF one).</summary>
    public static string RenderXml(P.Report document, P.JunitReportOptions? options = null)
    {
        var xml = P.JunitReport.RenderJunitReport(document, options);
        AssertWellFormed(xml);
        return xml;
    }

    /// <summary>The attributes of the <c>&lt;testsuites&gt;</c> root (upstream's <c>rootAttributes</c>).</summary>
    public static Dictionary<string, string> RootAttributes(string xml)
    {
        var match = RootTag().Match(xml);
        Assert.True(match.Success, $"no <testsuites> root in:\n{xml}");
        return Attribute().Matches(match.Groups[1].Value).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    }

    /// <summary>Asserts the root carries each given attribute (Vitest's <c>toMatchObject</c> on <c>rootAttributes</c>).</summary>
    public static void AssertRoot(string xml, params (string Key, string Value)[] expected)
    {
        var actual = RootAttributes(xml);
        foreach (var (key, value) in expected)
        {
            Assert.True(
                actual.TryGetValue(key, out var have) && have == value,
                $"{key}: expected {value} but was {have} in {xml}"
            );
        }
    }

    /// <summary>A screenshot artifact; <paramref name="path"/> and <paramref name="url"/> are set only when given (upstream's <c>shotArtifact</c>).</summary>
    public static P.ArtifactRecord ShotArtifact(string id, string? path = null, string? url = null) =>
        Artifact(id, path: path, url: url, producerStepId: "step-0");

    /// <summary>
    /// A report with one failed test whose attempt recorded <c>checkout/001-failure.png</c> as its failure screenshot. The error, failure, artifacts, and
    /// status arguments override that attempt's; <paramref name="extraAttempts"/> follow it, and <paramref name="status"/> sets the result's
    /// (upstream's <c>failedWithShot</c>).
    /// </summary>
    public static P.Report FailedWithShot(
        P.ReportError? error = null,
        P.AttemptStatus attemptStatus = P.AttemptStatus.Failed,
        P.FailureEvidence? failure = null,
        IReadOnlyList<P.ArtifactRecord>? artifacts = null,
        P.ResultStatus status = P.ResultStatus.Failed,
        IReadOnlyList<P.ReportAttempt>? extraAttempts = null
    ) =>
        Doc(
            Result(
                titlePath: ["checkout"],
                status: status,
                attempts:
                [
                    Attempt(
                        index: 0,
                        status: attemptStatus,
                        error: error ?? Error(message: "heading not visible"),
                        failure: failure ?? new P.FailureEvidence { Screenshot = "shot-1" },
                        artifacts: artifacts ?? [ShotArtifact("shot-1", "checkout/001-failure.png")]
                    ),
                    .. extraAttempts ?? [],
                ]
            )
        );

    /// <summary>A serial group of <c>checkout</c> over the given members (the group literal each serial test of upstream's file writes out).</summary>
    public static P.ReportSerialGroup Group(
        IReadOnlyList<string> memberTestIds,
        IReadOnlyList<P.ReportSerialAttempt> attempts
    ) =>
        new()
        {
            Id = "group-1",
            SerialId = "checkout",
            DeclarationIndex = 0,
            File = "tests/checkout.e2e.ts",
            Source = new P.ReportSource
            {
                File = "tests/checkout.e2e.ts",
                Line = 1,
                Column = 1,
            },
            TitlePath = ["checkout"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = memberTestIds,
            Status = P.ResultStatus.Failed,
            Attempts = attempts,
        };

    /// <summary>One member record of a group attempt.</summary>
    public static P.ReportSerialMember Member(
        string id,
        int index,
        string testId,
        P.AttemptStatus status,
        long durationMs,
        P.ReportError? error = null,
        P.FailureEvidence? failure = null
    ) =>
        new()
        {
            Id = id,
            Index = index,
            TestId = testId,
            Status = status,
            StartedAt = At,
            DurationMs = durationMs,
            Steps = [],
            Error = error,
            Failure = failure,
            SecondaryErrors = [],
        };

    /// <summary>One attempt of a group.</summary>
    public static P.ReportSerialAttempt GroupAttempt(
        string id,
        int index,
        P.AttemptStatus status,
        long durationMs,
        IReadOnlyList<P.ReportSerialMember> members,
        bool cutRetry = false,
        IReadOnlyList<P.ArtifactRecord>? artifacts = null
    ) =>
        new()
        {
            Id = id,
            Index = index,
            Status = status,
            CutRetry = cutRetry,
            StartedAt = At,
            DurationMs = durationMs,
            Members = members,
            Artifacts = artifacts ?? [],
            Cleanup = P.AttemptCleanup.Complete,
        };

    /// <summary>A document of the given serial groups and results.</summary>
    public static P.Report DocWithGroups(IReadOnlyList<P.ReportSerialGroup> groups, params P.ReportResult[] results) =>
        Doc(run => run with { SerialGroups = groups, Results = results });
}
