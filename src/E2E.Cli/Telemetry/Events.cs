// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>How the invocation ended, known only once the command has returned or thrown (upstream's <c>SessionEnd</c>).</summary>
/// <param name="ExitCode">The code the process leaves with.</param>
/// <param name="ErrorCode">The runner code of the failure that ended the command before it could run; null when nothing did.</param>
/// <param name="ElapsedMs">How long the invocation ran.</param>
internal sealed record SessionEnd(int ExitCode, string? ErrorCode, double ElapsedMs);

/// <summary>
/// How <c>e2e upgrade</c> ended (upstream's <c>UpgradeResult</c>). <c>upgraded</c> installed, <c>up-to-date</c> had nothing to install,
/// <c>dry-run</c> printed the plan; the rest stopped it.
/// </summary>
internal enum UpgradeResult
{
    Upgraded,
    UpToDate,
    DryRun,
    NoProject,
    InvalidProject,
    Linked,
    UnknownTarget,
    Incompatible,
    RegistryFailed,
    InstallFailed,
}

/// <summary>What <c>e2e upgrade</c> was asked for and did; each fact is null until the command learned it (upstream's <c>UpgradeOutcome</c>).</summary>
internal sealed record UpgradeOutcome
{
    public required UpgradeResult Result { get; init; }

    /// <summary>A named version (null <see cref="Tag"/>), or the dist-tag as typed.</summary>
    public string? Tag { get; init; }

    /// <summary>The e2e installed before, and the one the target resolved to.</summary>
    public string? FromVersion { get; init; }

    public string? ToVersion { get; init; }

    public string? Manager { get; init; }

    /// <summary>The registry <c>@e2e-dev/*</c> packages the project lists, and how many of them and e2e the install moved.</summary>
    public IReadOnlyList<string> Siblings { get; init; } = [];

    public int Moved { get; init; }

    /// <summary>Packages left alone because a workspace, a path, or git provides them.</summary>
    public int Linked { get; init; }
}

/// <summary>What the CLI knows of a run beyond its report (upstream's <c>RunContext</c>). <c>Config</c> is the config the run loaded; null when it failed to load.</summary>
/// <param name="Command"><c>run</c> or <c>explore</c>.</param>
/// <param name="Flags">The flag names given, never their values.</param>
/// <param name="Config">The config the run loaded; null when it failed to load.</param>
internal sealed record RunContext(string Command, IReadOnlyList<string> Flags, E2EConfig? Config = null);

/// <summary>
/// The events e2e sends, built from facts the CLI already holds (upstream's <c>telemetry/events.ts</c>). Every property is a count, a
/// duration, a version, or a short token. The builders copy no title, file, URL, instruction, message, or stack out of the report, the
/// config, or an MCP session; the one look at a message, in <see cref="FailureKind"/>, yields a token from a closed list. The names a
/// project declares for its engines, platforms, and model, and the name an MCP client gives itself, pass through when they are plain tokens;
/// a name shaped like a path, a URL, or a sentence folds to <c>other</c>, and an error code that is not an upper-case token folds to
/// <c>OTHER</c>.
/// </summary>
internal static partial class Events
{
    /// <summary>One per CLI invocation: which command, with which flags.</summary>
    public const string EventCliSession = "e2e_cli_session";

    /// <summary>One per <c>e2e explore</c>, from the report the run wrote.</summary>
    public const string EventRunCompleted = "e2e_run_completed";

    /// <summary>One per <c>e2e init</c>, however it ended: what was chosen and whether anything was written.</summary>
    public const string EventInitCompleted = "e2e_init_completed";

    /// <summary>One per <c>e2e upgrade</c>, however it ended: the versions it moved between and what stopped it.</summary>
    public const string EventUpgradeCompleted = "e2e_upgrade_completed";

    /// <summary>One per <c>open_session</c> an <c>e2e mcp</c> server served, sent when the session closes or its open fails.</summary>
    public const string EventMcpSession = "e2e_mcp_session";

    /// <summary>The session's error code for a flag or argument the CLI rejected; no runner code exists for it.</summary>
    public const string UsageErrorCode = "CLI_USAGE";

    /// <summary>Distinct error codes, and distinct failure kinds, a run event lists.</summary>
    private const int MaxErrorCodes = 20;

    private const string SiblingScope = "@e2e-dev/";

    /// <summary>The dist-tags e2e publishes under; any other tag a user typed is <c>other</c>.</summary>
    private static readonly HashSet<string> UpgradeTags = new(StringComparer.Ordinal)
    {
        "latest",
        "nightly",
        "canary",
        "beta",
    };

    /// <summary>The agent's public entry points, as each step names its <c>api</c>.</summary>
    private static readonly string[] AgentApis = ["agent.act", "agent.assert", "agent.extract", "agent.waitFor"];

    private static readonly string[] ExploreStepStatuses = ["passed", "failed", "blocked", "exhausted"];

    private static readonly HashSet<string> GrammarActions = new(
        ActionNames.GrammarActionNames,
        StringComparer.Ordinal
    );

    /// <summary>
    /// The catalog tools an MCP session serves itself, by name: the grammar and the session's own, read off the reserved names so a new
    /// session tool is counted under its name. A project's tools arrive counted together; any name outside this set folds to <c>other</c>.
    /// </summary>
    private static readonly HashSet<string> SessionTools = new(
        [
            .. ActionNames.GrammarToolNames,
            .. AgentTools
                .HarnessToolNames.Where(entry => entry.Value == ActionNames.McpSessionSurface)
                .Select(entry => entry.Key),
        ],
        StringComparer.Ordinal
    );

    /// <summary>The session: the command and its flag names, and how it ended once that is known (upstream's <c>cliSessionEvent</c>).</summary>
    public static TelemetryEvent CliSessionEvent(string command, IReadOnlyList<string> flags, SessionEnd? ended = null)
    {
        var properties = new JsonObject { ["command"] = command, ["flags"] = Strings(flags) };
        if (ended is not null)
        {
            properties["exit_code"] = ended.ExitCode;
            properties["error_code"] = ended.ErrorCode is null ? null : Token.ErrorCodeToken(ended.ErrorCode);
            properties["duration_ms"] = (long)Math.Max(0, Math.Round(ended.ElapsedMs, MidpointRounding.AwayFromZero));
        }

        return new TelemetryEvent(EventCliSession, properties);
    }

    /// <summary>The init event: each choice as its option id (upstream's <c>initCompletedEvent</c>).</summary>
    public static TelemetryEvent InitCompletedEvent(InitRunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return new TelemetryEvent(
            EventInitCompleted,
            new JsonObject
            {
                ["result"] = Wire(outcome.Result),
                ["yes"] = outcome.Yes,
                ["example"] = outcome.Example,
                ["existing_config"] = outcome.ExistingConfig,
                ["engine"] = outcome.Engine,
                ["gateway"] = outcome.Gateway,
                ["skill"] = outcome.Skill,
                ["mcp"] = outcome.Mcp,
                ["ci"] = outcome.Ci,
                ["install"] = outcome.Install,
            }
        );
    }

    /// <summary>
    /// The upgrade event: e2e's own versions and dist-tags, and the sibling packages by their name inside the <c>@e2e-dev</c> scope. A tag
    /// e2e does not publish, a version that is not semver, and a package outside the scope fold to <c>other</c> or null (upstream's
    /// <c>upgradeCompletedEvent</c>).
    /// </summary>
    public static TelemetryEvent UpgradeCompletedEvent(UpgradeOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var from = Version(outcome.FromVersion);
        var to = Version(outcome.ToVersion);
        return new TelemetryEvent(
            EventUpgradeCompleted,
            new JsonObject
            {
                ["result"] = Wire(outcome.Result),
                ["target"] =
                    outcome.Tag is null ? "version"
                    : UpgradeTags.Contains(outcome.Tag) ? outcome.Tag
                    : "other",
                ["from_version"] = from,
                ["to_version"] = to,
                ["prerelease"] = to is null ? null : to.Split('+')[0].Contains('-', StringComparison.Ordinal),
                ["manager"] = outcome.Manager is null ? null : Token.PlainToken(outcome.Manager),
                ["siblings"] = Strings(
                    Unique(
                        outcome.Siblings.Select(name =>
                            name.StartsWith(SiblingScope, StringComparison.Ordinal)
                                ? Token.PlainToken(name[SiblingScope.Length..])
                                : "other"
                        )
                    )
                ),
                ["packages_moved"] = outcome.Moved,
                ["packages_linked"] = outcome.Linked,
            }
        );
    }

    /// <summary>
    /// One run, from its report: the report's numbers, with project vocabulary folded (upstream's <c>runCompletedEvent</c>). The config
    /// features (<c>config_*</c>) join when the run loaded a config, except <c>config_workers</c> and <c>config_filters</c>: the port's config has
    /// no workers (the test framework owns them) and holds no filters (a run fixture does).
    /// </summary>
    public static TelemetryEvent RunCompletedEvent(Reports.Report report, RunContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);
        var run = report.Run;
        var recorded = Scopes(report).ToList();
        var steps = recorded.SelectMany(scope => scope.Steps).ToList();
        var models = steps.Where(step => step.Model is not null).Select(step => step.Model!).ToList();
        var first = models.FirstOrDefault();
        (string Provider, string Id)? firstModel = first is null ? null : SplitModel(first);

        // Run-level first, then each scope's in the order it recorded them: the first is the one that decided the status.
        var errors = run.Errors.Concat(recorded.SelectMany(ErrorsOf)).ToList();
        var primary = errors.FirstOrDefault();
        var attempts = run.Results.Select(result => result.Attempts.Count).ToList();
        var tests = TestSteps(report);

        var properties = new JsonObject
        {
            ["command"] = context.Command,
            ["status"] = Wire(run.Status),
            ["exit_code"] = run.ExitCode,
            ["duration_ms"] = run.DurationMs,
            ["flags"] = Strings(context.Flags),
            ["tests_discovered"] = run.Summary.Discovered,
            ["tests_selected"] = run.Summary.Selected,
            ["tests_executed"] = run.Summary.Executed,
            ["tests_passed"] = run.Summary.Passed,
            ["tests_failed"] = run.Summary.Failed,
            ["tests_interrupted"] = run.Summary.Interrupted,
            ["tests_flaky"] = run.Summary.Flaky,
            ["tests_skipped"] = run.Summary.Skipped,
            ["tests_failed_as_expected"] = run.Results.Count(result =>
                result.Attempts.LastOrDefault()?.ExpectedFailure?.Error is not null
            ),
            ["filters_run"] = run.Filters?.Count ?? 0,
            ["filters_timed_out"] = run.Filters?.Count(record => record.Outcome == Reports.FilterOutcome.TimedOut) ?? 0,
            ["filters_failed"] = run.Filters?.Count(record => record.Outcome == Reports.FilterOutcome.Failed) ?? 0,
            ["filters_skipped"] = run.Changes?.Skipped is not null,
            ["filters_changed_files"] = run.Changes?.Files ?? 0,
            ["tests_left_out_by_filters"] = run.Filters?.Sum(record => record.Excluded) ?? 0,
            ["attempts_total"] = attempts.Sum(),
            ["tests_retried"] = attempts.Count(count => count > 1),
            ["targets"] = run.Targets.Count,
            ["platforms"] = Strings(Unique(run.Targets.Select(target => Token.PlainToken(target.Platform)))),
            ["engines"] = Strings(
                Unique(run.Targets.Select(target => EngineLabel(target.Engine.Name, target.Engine.Version)))
            ),
            ["steps_total"] = steps.Count,
        };
        foreach (var kind in Enum.GetValues<Reports.StepKind>())
        {
            properties["steps_" + Wire(kind)] = steps.Count(step => step.Kind == kind);
        }

        Merge(properties, AgentStepsByApi(steps));
        properties["tests_with_agent_steps"] = tests.Count(test =>
            test.Any(step => step.Kind == Reports.StepKind.Agent)
        );
        properties["tests_with_act"] = tests.Count(test =>
            test.Any(step => step.Kind == Reports.StepKind.Agent && step.Api == "agent.act")
        );
        properties["agent_steps_replayed"] = steps.Count(step => step.Cache?.Mode == Reports.CacheMode.SelfFinalized);
        properties["agent_steps_partial"] = steps.Count(step => step.Cache?.Mode == Reports.CacheMode.AgentConcluded);
        properties["agent_steps_missed"] = steps.Count(step => step.Cache?.Mode == Reports.CacheMode.Missed);
        properties["agent_steps_uncached"] = steps.Count(step =>
            step.Kind == Reports.StepKind.Agent && step.Api == "agent.act" && step.Cache is null
        );
        properties["agent_miss_reasons"] = CacheReasons(steps, Reports.CacheMode.Missed);
        properties["agent_handoff_reasons"] = CacheReasons(steps, Reports.CacheMode.AgentConcluded);
        Merge(properties, TestsByCacheTier(tests));
        properties["agent_steps_vision"] = steps.Count(step => step.VisionInput == true);
        properties["agent_actions"] = AgentActions(steps);
        properties["model_gateway"] = first?.Provider;
        properties["model_provider"] = firstModel?.Provider;
        properties["model_id"] = firstModel is null ? null : Token.PlainToken(firstModel.Value.Id);
        properties["model_calls"] = models.Sum(model => model.Calls);
        Merge(properties, ModelCallsByApi(steps));
        properties["model_tokens"] = run.Usage.ModelTokens;
        properties["model_cached_tokens"] = run.Usage.ModelCachedTokens;
        properties["estimated_cost_usd"] = run.Usage.EstimatedCostUsd;
        properties["cost_source"] =
            run.Usage.EstimatedCostUsd is not null ? "provider"
            : models.Count > 0 ? "none"
            : null;
        properties["artifact_bytes"] = run.Usage.ArtifactBytes;
        properties["errors"] = run.Errors.Count;
        properties["primary_error_code"] = primary is null ? null : Token.ErrorCodeToken(primary.Code);
        properties["error_codes"] = Strings(
            Unique(errors.Select(error => Token.ErrorCodeToken(error.Code))).Take(MaxErrorCodes)
        );
        properties["error_kinds"] = Strings(Unique(errors.SelectMany(FailureKind.Of)).Take(MaxErrorCodes));
        if (context.Config is { } config)
        {
            Merge(properties, ConfigFeatures(config));
        }

        if (run.Explore is { } explore)
        {
            Merge(properties, ExploreProperties(explore));
        }

        return new TelemetryEvent(
            EventRunCompleted,
            properties,
            run.FinishedAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)
        );
    }

    /// <summary>One MCP session: the client, the target's platform and engine, how it ended, and its calls by the runner's tool names (upstream's <c>mcpSessionEvent</c>).</summary>
    public static TelemetryEvent McpSessionEvent(McpSessionSummary summary, McpClient? client)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var calls = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, count) in summary.ToolCalls)
        {
            var key = SessionTools.Contains(name) ? name : "other";
            calls[key] = calls.GetValueOrDefault(key) + count;
        }

        if (summary.ProjectToolCalls > 0)
        {
            calls["tool"] = summary.ProjectToolCalls;
        }

        var codes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (code, count) in summary.ErrorCodes)
        {
            var key = Token.ErrorCodeToken(code);
            codes[key] = codes.GetValueOrDefault(key) + count;
        }

        return new TelemetryEvent(
            EventMcpSession,
            new JsonObject
            {
                ["client"] = client is null ? null : Token.PlainToken(client.Name),
                ["client_version"] = client is null ? null : Token.PlainToken(client.Version),
                ["outcome"] = summary.Outcome,
                ["ended_by"] = summary.EndedBy is { } endedBy ? Wire(endedBy) : null,
                ["error_code"] = summary.OpenErrorCode is null ? null : Token.ErrorCodeToken(summary.OpenErrorCode),
                ["platform"] = summary.Platform is null ? null : Token.PlainToken(summary.Platform),
                ["engine"] = summary.Engine is null ? null : EngineLabel(summary.Engine.Name, summary.Engine.Version),
                ["headed"] = summary.Headed,
                ["attached"] = summary.Attached,
                ["duration_ms"] = (long)Math.Max(0, Math.Round(summary.DurationMs, MidpointRounding.AwayFromZero)),
                ["sessions_open"] = summary.Concurrent,
                ["calls_total"] = calls.Values.Sum(),
                ["calls_failed"] = summary.FailedCalls,
                ["calls"] = SortedCounts(calls),
                ["error_codes"] = SortedCounts(
                    codes.OrderBy(entry => entry.Key, StringComparer.Ordinal).Take(MaxErrorCodes)
                ),
            }
        );
    }

    /// <summary>The wire name of an enum value: kebab case, as the report writes it.</summary>
    private static string Wire<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.KebabCaseLower.ConvertName(value.ToString());

    private static string? Version(string? value) => value is not null && Semver().IsMatch(value) ? value : null;

    [GeneratedRegex(@"\A\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?\z", RegexOptions.None, 1000)]
    private static partial Regex Semver();

    /// <summary>
    /// The vendor and public id of a step's model. A gateway serves ids in the <c>vendor/model</c> form and the report names the gateway as
    /// the provider, so the vendor is the id's first segment; an AI SDK instance's provider is the vendor already and its id has no such prefix.
    /// </summary>
    private static (string Provider, string Id) SplitModel(Reports.StepModelInfo model)
    {
        var separator = model.Model.IndexOf('/', StringComparison.Ordinal);
        return separator <= 0
            ? (model.Provider, model.Model)
            : (Token.PlainToken(model.Model[..separator]), model.Model[(separator + 1)..]);
    }

    /// <summary><c>web@0.6.1</c>, and a project's own engine the same way; a name that is not a plain token is <c>other</c> alone.</summary>
    private static string EngineLabel(string name, string version)
    {
        var token = Token.PlainToken(name);
        return token == "other" ? token : token + "@" + (Semver().IsMatch(version) ? version : "unversioned");
    }

    /// <summary>
    /// Which config features a run used: counts, booleans, and the runner's own option ids, never a name, a path, or a value the project wrote
    /// (upstream's <c>configFeatures</c>). A reporter entry counts as built in only when it is the id <c>ctrf</c>.
    /// </summary>
    private static JsonObject ConfigFeatures(E2EConfig config)
    {
        var agents = config.Agents.Values.ToList();
        var targets = config.Targets;
        return new JsonObject
        {
            ["config_retries"] = config.Retries,
            ["config_agents"] = agents.Count,
            ["config_custom_executor"] = agents.Any(agent => agent.Executor is not null),
            ["config_separate_judge"] = agents.Any(agent => agent.HasSeparateJudge),
            ["config_project_tools"] = agents
                .SelectMany(agent => agent.Tools?.Keys ?? Enumerable.Empty<string>())
                .Distinct(StringComparer.Ordinal)
                .Count(),
            ["config_credentials"] = config.Credentials.Count,
            ["config_secrets"] = config.Secrets.Names.Count(),
            ["config_cache_mode"] = Wire(config.Cache.Mode),
            ["config_cache_store"] = config.Cache.Store is null ? "file" : "custom",
            ["config_cache_strict"] = config.Cache.Strict,
            ["config_reporters"] = Strings(
                Unique(config.Reporters.Where(entry => entry.Name == "ctrf").Select(entry => entry.Name))
            ),
            ["config_custom_reporters"] =
                config.Reporters.Count(entry => entry.Name != "ctrf") + config.CustomReporters.Count,
            ["config_artifact_store"] = config.ArtifactStore is not null,
            ["config_trace_modes"] = Strings(Unique(targets.Select(target => RecordingModes.Name(target.Trace.Mode)))),
            ["config_video_modes"] = Strings(Unique(targets.Select(target => RecordingModes.Name(target.Video.Mode)))),
            ["config_app_commands"] = targets.Count(target => target.App.Command is not null),
            ["config_environments"] = Strings(
                Unique(
                    targets.Select(target =>
                        TargetApps.ResolveTargetApp(target.Name, target.App, config.ProjectRoot).Environment
                    )
                )
            ),
        };
    }

    private static List<string> Unique(IEnumerable<string> values) =>
        [.. values.Distinct().Order(StringComparer.Ordinal)];

    private static JsonArray Strings(IEnumerable<string> values) => new([.. values.Select(value => (JsonNode?)value)]);

    /// <summary>Counts keyed in sorted order, so equal counts serialize equally.</summary>
    private static JsonObject SortedCounts(IEnumerable<KeyValuePair<string, int>> counts)
    {
        var result = new JsonObject();
        foreach (var (key, count) in counts.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            result[key] = count;
        }

        return result;
    }

    private static void Merge(JsonObject target, JsonObject source)
    {
        foreach (var (key, value) in source.ToList())
        {
            source.Remove(key);
            target[key] = value;
        }
    }

    /// <summary>What carries steps and errors: a plain attempt.</summary>
    private sealed record ReportScope(
        IReadOnlyList<Reports.ReportStep> Steps,
        Reports.ReportError? Error,
        IReadOnlyList<Reports.ReportError> SecondaryErrors
    );

    /// <summary>Every scope the run recorded. The port has no serial groups, so these are the attempts of the plain results.</summary>
    private static IEnumerable<ReportScope> Scopes(Reports.Report report) =>
        report
            .Run.Results.SelectMany(result => result.Attempts)
            .Select(attempt => new ReportScope(attempt.Steps, attempt.Error, attempt.SecondaryErrors));

    /// <summary>The steps of each test the run executed, across its attempts: one entry per result that made an attempt.</summary>
    private static List<List<Reports.ReportStep>> TestSteps(Reports.Report report) =>
        [
            .. report
                .Run.Results.Where(result => result.Attempts.Count > 0)
                .Select(result => result.Attempts.SelectMany(attempt => attempt.Steps).ToList()),
        ];

    /// <summary>The agent step counts by api, so a run that only judges is told apart from one that acts; the key is the api's last segment, lower-cased.</summary>
    private static JsonObject AgentStepsByApi(IReadOnlyList<Reports.ReportStep> steps)
    {
        var result = new JsonObject();
        foreach (var api in AgentApis)
        {
            result["steps_agent_" + ApiKey(api)] = steps.Count(step =>
                step.Kind == Reports.StepKind.Agent && step.Api == api
            );
        }

        return result;
    }

    /// <summary>The model calls of the agent steps by api, keyed like <see cref="AgentStepsByApi"/>: where the model spend goes.</summary>
    private static JsonObject ModelCallsByApi(IReadOnlyList<Reports.ReportStep> steps)
    {
        var result = new JsonObject();
        foreach (var api in AgentApis)
        {
            result["model_calls_" + ApiKey(api)] = steps
                .Where(step => step.Kind == Reports.StepKind.Agent && step.Api == api)
                .Sum(step => step.Model?.Calls ?? 0);
        }

        return result;
    }

    private static string ApiKey(string api) => api["agent.".Length..].ToLowerInvariant();

    /// <summary>
    /// How much of a test the replay cache carried, across its attempts. <c>code-only</c> ran no agent step; <c>replayed</c> replayed every
    /// agent step from the cache, so no executor ran; <c>assisted</c> ran the executor but the cache carried at least part of a step;
    /// <c>live</c> ran every agent step on the executor.
    /// </summary>
    private static string TestCacheTier(IReadOnlyList<Reports.ReportStep> steps)
    {
        var agent = steps.Where(step => step.Kind == Reports.StepKind.Agent).ToList();
        if (agent.Count == 0)
        {
            return "code-only";
        }

        if (agent.All(step => step.Cache?.Mode == Reports.CacheMode.SelfFinalized))
        {
            return "replayed";
        }

        return agent.Any(step =>
            step.Cache?.Mode is Reports.CacheMode.SelfFinalized or Reports.CacheMode.AgentConcluded
        )
            ? "assisted"
            : "live";
    }

    /// <summary>The tests per cache tier; the four add up to the tests the run executed.</summary>
    private static JsonObject TestsByCacheTier(IReadOnlyList<List<Reports.ReportStep>> tests)
    {
        var tiers = tests.Select(test => TestCacheTier(test)).ToList();
        return new JsonObject
        {
            ["tests_code_only"] = tiers.Count(tier => tier == "code-only"),
            ["tests_replayed"] = tiers.Count(tier => tier == "replayed"),
            ["tests_assisted"] = tiers.Count(tier => tier == "assisted"),
            ["tests_live"] = tiers.Count(tier => tier == "live"),
        };
    }

    /// <summary>The cache's reason tokens for the steps of one mode, counted: why a step missed, or why a replay handed off.</summary>
    private static JsonObject CacheReasons(IReadOnlyList<Reports.ReportStep> steps, Reports.CacheMode mode)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            if (step.Cache?.Mode != mode || step.Cache.Reason is not { } reason)
            {
                continue;
            }

            var key = Token.PlainToken(Wire(reason));
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        return SortedCounts(counts);
    }

    /// <summary>The scope's verdict, then the steps that led there, then what cleanup added.</summary>
    private static IEnumerable<Reports.ReportError> ErrorsOf(ReportScope scope)
    {
        if (scope.Error is not null)
        {
            yield return scope.Error;
        }

        foreach (var step in scope.Steps)
        {
            if (step.Error is not null)
            {
                yield return step.Error;
            }
        }

        foreach (var error in scope.SecondaryErrors)
        {
            yield return error;
        }
    }

    /// <summary>
    /// How often the agent took each action, by the runner's own names. A project's tools count together under <c>tool</c> and anything else
    /// under <c>other</c>, so the keys are a closed set and never a project's vocabulary.
    /// </summary>
    private static JsonObject AgentActions(IReadOnlyList<Reports.ReportStep> steps)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var step in steps.Where(step => step.Kind == Reports.StepKind.Agent))
        {
            foreach (var item in step.Events)
            {
                if (item.Kind != Reports.StepEventKind.Engine || item.Name is null)
                {
                    continue;
                }

                var name =
                    GrammarActions.Contains(item.Name) ? item.Name
                    : item.Name.StartsWith(ActionNames.ProjectToolEventPrefix, StringComparison.Ordinal) ? "tool"
                    : "other";
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }

        return SortedCounts(counts);
    }

    /// <summary>What <c>e2e explore</c> was given and found, by count: never the goal, a step's charter, or a finding's words.</summary>
    private static JsonObject ExploreProperties(ReportExplore explore)
    {
        var properties = new JsonObject
        {
            ["explore_ended"] = Wire(explore.Ended),
            ["explore_max_steps"] = explore.Budgets.MaxSteps,
            ["explore_timeout_ms"] = (long)explore.Budgets.Timeout.TotalMilliseconds,
            ["explore_steps"] = explore.Steps.Count,
        };
        foreach (var status in ExploreStepStatuses)
        {
            properties["explore_steps_" + status] = explore.Steps.Count(step => Wire(step.Status) == status);
        }

        properties["explore_assessed"] = explore.Summary is not null;
        properties["explore_issues"] = explore.Findings.Count(finding =>
            finding.Kind == ReportExploreFindingKind.Issue
        );
        properties["explore_warnings"] = explore.Findings.Count(finding =>
            finding.Kind == ReportExploreFindingKind.Warning
        );
        var bySeverity = new JsonObject();
        for (var severity = 1; severity <= 5; severity++)
        {
            bySeverity[severity.ToString(CultureInfo.InvariantCulture)] = explore.Findings.Count(finding =>
                finding.Severity == severity
            );
        }

        properties["explore_findings_by_severity"] = bySeverity;
        return properties;
    }
}
