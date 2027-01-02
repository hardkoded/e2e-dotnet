// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>What <see cref="TracePages.WriteTracePagesAsync"/> needs to know about where the files are.</summary>
/// <param name="ProjectRoot">Where the paths it returns start.</param>
/// <param name="ResultsRoot"><c>&lt;output&gt;/results</c>: the artifact paths are relative to it, and each page goes in its test's directory there.</param>
/// <param name="CacheDir">The replay cache directory, where a step's entry file is; null when a custom store holds the cache.</param>
/// <param name="Running">Whether the run is still going, which each page's last line says.</param>
internal sealed record WriteTracePagesOptions(
    string ProjectRoot,
    string ResultsRoot,
    string? CacheDir = null,
    bool Running = false
);

/// <summary>
/// The traces a run keeps (upstream's <c>report/traces.ts</c>): one markdown page per test whose <c>trace</c> mode kept one, as
/// <c>trace.md</c> in the test's directory under <c>&lt;output&gt;/results/</c>, beside its attempts' artifacts, telling the whole
/// attempt: each step with what it did, the cache's decisions, what the app logged, the agent's turns, and the screen at failure. A
/// coding agent reads one file instead of the report.
/// </summary>
internal static class TracePages
{
    /// <summary>What a test's page is called inside its directory. Upstream's <c>TRACE_PAGE</c>.</summary>
    public const string TracePage = "trace.md";

    /// <summary>
    /// Writes the page of every result in <paramref name="traced"/> (result ids) into its test's directory,
    /// <c>&lt;results&gt;/&lt;test&gt;/trace.md</c>, and returns where each went, as a path from the project root. The text goes
    /// through <paramref name="redact"/> before it is written, and <paramref name="onPage"/> hears, before the write, each page's file and its redacted text as it reads once the run has ended.
    /// </summary>
    [SlopwatchSuppress("SW003", "A stale page that cannot be removed does not fail the run")]
    public static async Task<IReadOnlyDictionary<string, string>> WriteTracePagesAsync(
        Report1Document report,
        IReadOnlySet<string> traced,
        WriteTracePagesOptions options,
        Func<string, string>? redact = null,
        CancellationToken cancellationToken = default,
        Action<string, string>? onPage = null
    )
    {
        string Relative(string absolute)
        {
            var path = Path.GetRelativePath(options.ProjectRoot, absolute).Replace('\\', '/');
            return path.Length == 0 ? "." : path;
        }

        string? ReadArtifact(string reportPath)
        {
            try
            {
                return File.ReadAllText(Path.Combine(options.ResultsRoot, reportPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        Dictionary<string, string> pages = new(StringComparer.Ordinal);
        if (traced.Count == 0)
        {
            return pages;
        }

        // The renderer reads the public tree, as a reporter has it; the results keep their order, so each pairs with its own.
        var told = ReportSerializer.Read(ReportWire.Document(report, options.ResultsRoot));
        for (var index = 0; index < report.Run.Results.Count; index++)
        {
            var result = report.Run.Results[index];
            if (!traced.Contains(result.Id))
            {
                continue;
            }

            var dir = result.Directory ?? ArtifactPaths.ResultSegment(result.Id, result.File, result.TitlePath);
            var file = Path.Combine(options.ResultsRoot, dir, TracePage);
            var outcome = Outcome.Of(told.Run.Results[index], told);
            if (report.Run.Explore is { } explore && IsExploreVerdict(outcome, explore))
            {
                // A page an earlier run left for the same goal would pass as evidence of this one.
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A page that cannot be removed is stale, not a failure of the run.
                }

                continue;
            }

            var page = FailureText.RenderTracePage(
                told,
                told.Run.Results[index],
                outcome,
                new TracePageOptions
                {
                    ArtifactsDir = Source.ProjectRelativePath(options.ProjectRoot, options.ResultsRoot)
                        ?? options.ResultsRoot.Replace('\\', '/'),
                    PageDir = dir,
                    ReadArtifact = ReadArtifact,
                    Running = options.Running,
                    CacheDir = options.CacheDir is null
                        ? null
                        : Source.ProjectRelativePath(options.ProjectRoot, options.CacheDir)
                            ?? options.CacheDir.Replace('\\', '/'),
                }
            );
            var written = redact?.Invoke(page) ?? page;
            if (onPage is not null)
            {
                // Redacted now, while the values the page's session knows are still held. The footer is replaced first: a secret may redact it.
                var ended = FailureText.Ended(page);
                onPage(file, redact?.Invoke(ended) ?? ended);
            }

            await WriteReport.WriteTextReportAsync(file, written, cancellationToken).ConfigureAwait(false);
            pages[result.Id] = Relative(file);
        }

        return pages;
    }

    /// <summary>
    /// Whether a result's failure is the exploration's verdict, which its findings already tell; such a result gets no page.
    /// Upstream's <c>isExploreVerdict</c>.
    /// </summary>
    internal static bool IsExploreVerdict(Outcome final, ReportExplore explore) =>
        final.Final.Error?.Code == "ASSERTION_FAILED"
        && explore.Findings.Any(finding => finding.Kind == ReportExploreFindingKind.Issue);
}
