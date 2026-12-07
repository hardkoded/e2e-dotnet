// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CiInfo = E2E.Reports.CiInfo;

namespace E2E.Internal;

/// <summary>
/// The CI run the tests ran in, for the report and <c>run-started</c>, read from the variables each provider sets (upstream's
/// <c>internal/ci.ts</c>). The jobs of one CI run share <c>RunId</c>, so a reader can group a matrix's jobs. A rerun of only the failed jobs
/// raises <c>Attempt</c> on those alone, so a reader takes the newest attempt of each. Best-effort: on a provider this does not know, or one
/// missing its run id, the run is in CI with nothing more to say, never an error.
/// </summary>
internal static partial class CiDetection
{
    /// <summary>
    /// The CI run of this process: what its provider says, an empty <see cref="CiInfo"/> on a CI this does not know, null outside CI
    /// (upstream's <c>detectCi</c>).
    /// </summary>
    public static async Task<CiInfo?> DetectAsync(
        Func<string, string?> env,
        CancellationToken cancellationToken = default
    ) =>
        await ProviderRunAsync(env, cancellationToken).ConfigureAwait(false)
        ?? (E2EConfig.IsCi(env) ? new CiInfo() : null);

    /// <summary><paramref name="ci"/> with <paramref name="redact"/> applied to the text the pipeline's author writes: a secret in a job name stays out of the report (upstream's <c>redactCi</c>).</summary>
    public static CiInfo? Redact(CiInfo? ci, Func<string, string> redact) =>
        ci is null
            ? null
            : ci with
            {
                Job = ci.Job is null ? null : redact(ci.Job),
                Url = ci.Url is null ? null : redact(ci.Url),
            };

    private static async Task<CiInfo?> ProviderRunAsync(Func<string, string?> env, CancellationToken cancellationToken)
    {
        string? Value(string name) => env(name)?.Trim() is { Length: > 0 } raw ? raw : null;
        if (Value("GITHUB_ACTIONS") == "true")
        {
            return await GithubActionsAsync(env, cancellationToken).ConfigureAwait(false);
        }

        if (Value("GITLAB_CI") == "true")
        {
            return ProviderInfo(
                "gitlab",
                Value("CI_PIPELINE_ID"),
                job: Value("CI_JOB_NAME"),
                url: Value("CI_PIPELINE_URL"),
                pullRequest: PositiveInt(Value("CI_MERGE_REQUEST_IID"))
            );
        }

        if (Value("CIRCLECI") == "true")
        {
            var workflow = Value("CIRCLE_WORKFLOW_ID");
            return ProviderInfo(
                "circleci",
                workflow,
                job: Value("CIRCLE_JOB"),
                url: workflow is null ? null : $"https://app.circleci.com/pipelines/workflows/{workflow}",
                pullRequest: PullFromUrl(Value("CIRCLE_PULL_REQUEST"))
            );
        }

        if (Value("BUILDKITE") == "true")
        {
            return ProviderInfo(
                "buildkite",
                Value("BUILDKITE_BUILD_ID"),
                job: Value("BUILDKITE_LABEL") ?? Value("BUILDKITE_STEP_KEY"),
                url: Value("BUILDKITE_BUILD_URL"),
                pullRequest: PositiveInt(Value("BUILDKITE_PULL_REQUEST"))
            );
        }

        return null;
    }

    private static async Task<CiInfo?> GithubActionsAsync(
        Func<string, string?> env,
        CancellationToken cancellationToken
    )
    {
        string? Value(string name) => env(name)?.Trim() is { Length: > 0 } raw ? raw : null;
        var runId = Value("GITHUB_RUN_ID");
        var repository = Value("GITHUB_REPOSITORY");
        var server = (Value("GITHUB_SERVER_URL") ?? "https://github.com").TrimEnd('/');
        var payload = await GithubEvent.PullRequestPayloadAsync(env, cancellationToken).ConfigureAwait(false);
        return ProviderInfo(
            "github-actions",
            runId,
            attempt: PositiveInt(Value("GITHUB_RUN_ATTEMPT")),
            job: Value("GITHUB_JOB"),
            url: runId is null || repository is null ? null : $"{server}/{repository}/actions/runs/{runId}",
            pullRequest: PullNumber(payload?["number"]) ?? PullFromRef(Value("GITHUB_REF"))
        );
    }

    private static CiInfo? ProviderInfo(
        string provider,
        string? runId,
        int? attempt = null,
        string? job = null,
        string? url = null,
        int? pullRequest = null
    ) =>
        runId is null
            ? null
            : new CiInfo
            {
                Provider = provider,
                RunId = runId,
                Attempt = attempt,
                Job = job,
                Url = url,
                PullRequest = pullRequest,
            };

    private static int? PositiveInt(string? text) =>
        text is not null && DigitsRegex().IsMatch(text) && int.TryParse(text, out var number) && number > 0
            ? number
            : null;

    private static int? PullNumber(JsonNode? value) =>
        value is JsonValue json && json.TryGetValue<long>(out var number) && number is > 0 and <= int.MaxValue
            ? (int)number
            : null;

    /// <summary>The number at the end of a pull request URL: GitHub's <c>.../pull/123</c> or Bitbucket's <c>.../pull-requests/123</c>.</summary>
    private static int? PullFromUrl(string? url) =>
        url is null
            ? null
            : PositiveInt(PullUrlRegex().Match(url) is { Success: true } match ? match.Groups[1].Value : null);

    /// <summary>The number in <c>refs/pull/N/merge</c> or <c>refs/pull/N/head</c>.</summary>
    private static int? PullFromRef(string? reference) =>
        reference is null
            ? null
            : PositiveInt(PullRefRegex().Match(reference) is { Success: true } match ? match.Groups[1].Value : null);

    [GeneratedRegex(@"\A\d+\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DigitsRegex();

    [GeneratedRegex(@"/pull(?:-requests)?/(\d+)/?\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullUrlRegex();

    [GeneratedRegex(@"\Arefs/pull/(\d+)/", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullRefRegex();
}
