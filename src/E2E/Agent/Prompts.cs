// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Internal;

namespace E2E;

/// <summary>
/// What <see cref="Prompts.BuildPrompt(PromptInput)"/> needs for one model call (upstream's <c>PromptInput</c>).
/// </summary>
internal sealed record PromptInput
{
    /// <summary>The test's title path, outermost first; empty outside a test.</summary>
    public IReadOnlyList<string> TitlePath { get; init; } = [];

    /// <summary>The runner's request, describing what to select or judge.</summary>
    public required string Request { get; init; }

    /// <summary>Untrusted test-author instruction or condition.</summary>
    public required string Instruction { get; init; }

    /// <summary>
    /// The values the instruction refers to, projected and redacted, as the JSON text upstream's <c>JSON.stringify</c> writes;
    /// fenced with the instruction. (Upstream's <c>params</c> is the record itself; the port's <c>JudgmentParams</c> serializes it.)
    /// </summary>
    public string? Params { get; init; }

    public PreparedObservation? Observation { get; init; }

    /// <summary>
    /// Leaves the attached screenshot as the only evidence in the request, for <see cref="VisionMode.Only"/>. The observation is still
    /// captured, it just does not reach the model.
    /// </summary>
    public bool WithholdTree { get; init; }

    public PromptRepair? Repair { get; init; }
}

/// <summary>The rejection of the previous response, which the next prompt carries (upstream's <c>PromptInput['repair']</c>).</summary>
internal sealed record PromptRepair
{
    public required string Issue { get; init; }

    public string? RawText { get; init; }

    /// <summary>Top-level fields the caller's schema requires, derived from issue paths.</summary>
    public IReadOnlyList<string>? RequiredFields { get; init; }

    /// <summary>What to answer instead when no correction the evidence supports can satisfy the errors.</summary>
    public string? Outlet { get; init; }
}

/// <summary>The text the agent's prompts share. Upstream's <c>agent/prompts.ts</c>.</summary>
internal static class Prompts
{
    /// <summary>
    /// The line naming the test a step runs in, <c>Test: billing &gt; upgrades the tier</c>, or null outside one. It goes in the user
    /// message, never the system message, so the prefix a provider's prompt cache serves stays the same across tests. Upstream's
    /// <c>testTitleLine</c>. Upstream puts it after the fixed request text of the user message; the port keeps that text in the judgment's
    /// system message, so the title opens the user message.
    /// </summary>
    internal static string? TestTitleLine(IReadOnlyList<string> titlePath)
    {
        return titlePath.Count == 0 ? null : "Test: " + string.Join(" > ", titlePath);
    }

    /// <summary>
    /// Builds the user message: the request, the test's title, then clearly fenced untrusted evidence. The request is the same for every
    /// call of a kind, so it comes first and extends the prefix a provider can cache. Upstream's <c>buildPrompt</c>.
    /// </summary>
    internal static string BuildPrompt(PromptInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var sections = new List<string> { input.Request, "" };
        if (TestTitleLine(input.TitlePath) is { } title)
        {
            sections.Add(title);
            sections.Add("");
        }

        sections.Add("<instruction>");
        sections.Add(input.Instruction);
        if (input.Params is not null)
        {
            sections.Add("Parameters: " + input.Params);
        }

        sections.Add("</instruction>");
        if (input.Observation is { } observation)
        {
            if (!input.WithholdTree)
            {
                sections.Add("");
                sections.Add(
                    "<observation revision=\""
                        + observation.Revision
                        + "\""
                        + LocationAttribute(observation.JudgedLocation?.Text)
                        + " viewport=\""
                        + (observation.Viewport?.Width ?? 0).ToString(CultureInfo.InvariantCulture)
                        + "x"
                        + (observation.Viewport?.Height ?? 0).ToString(CultureInfo.InvariantCulture)
                        + "\">"
                );
                sections.Add(observation.Text);
                sections.Add("</observation>");
                if (observation.Kind == PreparedKind.Semantic && observation.Truncated)
                {
                    sections.Add(
                        "The observation above is incomplete: nodes past its cut are on screen but not listed."
                    );
                }
            }

            if (observation.Pixels is { } captured)
            {
                var pixels = Pixels.SizeForModel(captured);
                var size = Pixels.ReadPngSize(pixels.Png);
                sections.Add("");
                sections.Add(
                    DescribePixels(
                        size?.Width ?? 0,
                        size?.Height ?? 0,
                        pixels.Scale,
                        pixels.MaskedRegionCount ?? 0,
                        input.WithholdTree,
                        observation.Revision
                    )
                );
            }
        }

        if (input.Repair is { } repair)
        {
            sections.Add("");
            sections.Add(RepairSection(repair));
        }

        return string.Join('\n', sections);
    }

    /// <summary>
    /// The block that tells a model its previous response was rejected and why (upstream builds it inside <c>buildPrompt</c>). The raw
    /// text is cut at 2,000 characters, never between the halves of a surrogate pair.
    /// </summary>
    internal static string RepairSection(PromptRepair repair)
    {
        var lines = new List<string>
        {
            "<previous-attempt-rejected>",
            "Your previous response was rejected. Do not repeat it.",
        };
        if (repair.RawText is not null)
        {
            lines.Add("previous response: " + TextRules.Bound(repair.RawText, 2000));
        }

        lines.Add("validation errors: " + repair.Issue);
        lines.Add(
            repair.RequiredFields is not { Count: > 0 }
                ? "Field paths in the errors describe the exact output shape that is required."
                : "The value must be a JSON object whose top-level fields include: "
                    + string.Join(", ", repair.RequiredFields)
                    + "."
        );
        lines.Add("Return a corrected response that satisfies every error above.");
        if (repair.Outlet is not null)
        {
            lines.Add(repair.Outlet);
        }

        lines.Add("</previous-attempt-rejected>");
        return string.Join('\n', lines);
    }

    // Where the screen is, quoted as a node's text is: a device's location holds the app's own screen title.
    private static string LocationAttribute(string? location) =>
        location is null ? "" : " location=" + SnapshotText.Quote(location);

    // Describes the attached screenshot and its relation to the tree evidence.
    private static string DescribePixels(
        int width,
        int height,
        double scale,
        int maskedRegionCount,
        bool soleEvidence,
        string revision
    )
    {
        var lines = new List<string>
        {
            width > 0 && height > 0
                ? "A screenshot of the current screen is attached, "
                    + width.ToString(CultureInfo.InvariantCulture)
                    + "x"
                    + height.ToString(CultureInfo.InvariantCulture)
                    + " pixels."
                : "A screenshot of the current screen is attached.",
        };
        if (soleEvidence)
        {
            lines.Add("It is the only evidence in this request: no accessibility tree is attached, on purpose.");
            lines.Add("Answer from what the screenshot shows, and say so when it does not show enough.");
            // The tree normally carries the revision, and a target has to quote it so a stale answer is detectable.
            lines.Add("Its observation revision is \"" + revision + "\".");
        }
        else if (scale == 1)
        {
            lines.Add("It is a CSS-scale capture of the viewport, so its pixels are exactly the CSS pixels the");
            lines.Add("node geometry above uses.");
        }

        if (maskedRegionCount > 0)
        {
            lines.Add(
                maskedRegionCount.ToString(CultureInfo.InvariantCulture)
                    + " region(s) are masked for security; treat masked areas as unknown."
            );
        }

        return string.Join('\n', lines);
    }
}
