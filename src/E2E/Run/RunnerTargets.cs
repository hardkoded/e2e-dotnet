// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

internal static partial class Runner
{
    /// <summary>
    /// Runs a configuration that declares several targets: each target runs on its own with the tests that target selects
    /// (upstream pairs every test with each target it runs on), and the results of all targets become one report.
    /// </summary>
    private static async Task<RunOutcome> RunMultipleTargetsAsync(
        RunOptions options,
        E2EConfig config,
        CancellationToken cancellationToken
    )
    {
        var outcomes = new List<(TargetConfig Target, InMemoryTargetEngine? Runtime, RunOutcome Outcome)>();
        var failed = options.FailuresBefore;
        for (var index = 0; index < config.Targets.Count; index++)
        {
            var target = config.Targets[index];
            var runtime = RuntimeForTarget(options, target);
            var narrowed = NarrowConfig(config.RawConfig, index, target);
            var env = options.Env is null
                ? null
                : new Dictionary<string, string?>(options.Env, StringComparer.Ordinal) { ["E2E_TARGET"] = target.Name };
            var perTarget = options with
            {
                RawConfig = narrowed,
                Env = env,
                Engine = runtime?.Engine ?? (options.TargetEngines is null ? options.Engine : null),
                EngineHandle = runtime?.Handle ?? (options.TargetEngines is null ? options.EngineHandle : null),
                EngineFixtures = runtime?.Fixtures ?? (options.TargetEngines is null ? options.EngineFixtures : null),
                AllTargets = config.Targets,
                TargetScopedResults = true,
                FailuresBefore = failed,
            };
            var outcome = await RunAsync(perTarget, cancellationToken).ConfigureAwait(false);
            failed = outcome.Failures;
            outcomes.Add((target, runtime, outcome));
        }

        var models = outcomes.Select(entry => entry.Outcome.Model!).ToList();
        var interrupted = outcomes.Any(entry => entry.Outcome.Status == RunStatus.Interrupted);
        var results = outcomes.SelectMany(entry => entry.Outcome.Model!.Run.Results).ToList();
        var serialGroups = models.SelectMany(model => model.Run.SerialGroups).ToList();
        var runErrors = models.SelectMany(model => model.Run.Errors).ToList();
        var first = models[0];
        var (reportStatus, exitCode) = ReportStatusOf(results, interrupted);
        var statuses = outcomes.Select(entry => entry.Outcome.Status).ToList();
        if (interrupted || statuses.Contains(RunStatus.Interrupted))
        {
            reportStatus = ReportRunStatus.Interrupted;
        }
        else if (statuses.Contains(RunStatus.Failed) && reportStatus == ReportRunStatus.Passed)
        {
            reportStatus = ReportRunStatus.Failed;
        }
        else if (statuses.Contains(RunStatus.Blocked) && reportStatus == ReportRunStatus.Passed)
        {
            reportStatus = ReportRunStatus.Blocked;
        }

        exitCode = ErrorSerializer.CombineExitCodes([.. outcomes.Select(entry => entry.Outcome.ExitCode), exitCode]);
        if (exitCode is not (0 or 1 or 130))
        {
            reportStatus = ReportRunStatus.Error;
        }

        var runStatus =
            interrupted ? RunStatus.Interrupted
            : outcomes.Any(entry => entry.Outcome.Status == RunStatus.Failed) ? RunStatus.Failed
            : outcomes.Any(entry => entry.Outcome.Status == RunStatus.Blocked) ? RunStatus.Blocked
            : RunStatus.Passed;

        var resultsRoot = OutputLayout.Of(config.ResolveOutput(options.Output)).Results;
        var engines = new Dictionary<string, ReportEngine>(StringComparer.Ordinal);
        foreach (var entry in outcomes)
        {
            var reported = entry
                .Outcome.Model!.Run.Targets.FirstOrDefault(target => target.Id == entry.Target.Name)
                ?.Engine;
            engines[entry.Target.Name] = reported ?? EngineDescription(entry.Target, entry.Runtime);
        }

        var resolved = HostTestFilters.Resolve(config, [], options.Agents, config.Targets[0]);
        var report = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = first.Run.Id,
                ProjectRoot = config.ProjectRoot,
                StartedAt = models.Min(model => model.Run.StartedAt ?? DateTimeOffset.UtcNow),
                Config = resolved,
                Status = reportStatus,
                ExitCode = exitCode,
                Results = results,
                SerialGroups = serialGroups,
                Targets = config.Targets,
                Engines = engines,
                RunErrors = runErrors,
                Limits = first.Run.Limits,
                Redact = Redactor.For(config.AllSecrets).Redact,
                Ci = first.Run.Ci,
            }
        );
        var wire = ReportWire.Document(report, resultsRoot);
        return new RunOutcome(exitCode, runStatus, ReportSerializer.Read(wire))
        {
            Document = wire,
            Model = report,
            Failures = failed,
        };
    }

    private static (ReportRunStatus Status, int ExitCode) ReportStatusOf(
        IReadOnlyList<ReportResult> results,
        bool interrupted
    )
    {
        var exitCode = ErrorSerializer.CombineExitCodes(
            interrupted ? [.. results.SelectMany(VerdictExitCodesOf), 130] : results.SelectMany(VerdictExitCodesOf)
        );
        return (
            exitCode switch
            {
                0 => ReportRunStatus.Passed,
                1 => ReportRunStatus.Failed,
                130 => ReportRunStatus.Interrupted,
                _ => ReportRunStatus.Error,
            },
            exitCode
        );
    }

    private static IEnumerable<int> VerdictExitCodesOf(ReportResult result)
    {
        switch (result.Status)
        {
            case ResultStatus.Failed or ResultStatus.TimedOut:
                yield return 1;
                foreach (var error in result.Attempts.Select(attempt => attempt.Error).OfType<ReportError>())
                {
                    yield return ErrorSerializer.ExitCodeForCategory(error.Category);
                }

                break;
            case ResultStatus.Interrupted:
                yield return 130;
                break;
        }

        foreach (var cleanup in ReportRecords.CleanupErrorsOf(result.Attempts))
        {
            yield return ErrorSerializer.ExitCodeForCategory(cleanup.Category);
        }
    }

    private static InMemoryTargetEngine? RuntimeForTarget(RunOptions options, TargetConfig target)
    {
        if (options.TargetEngines is { } engines && engines.TryGetValue(target.Name, out var found))
        {
            if (found.Engine is not null && found.Handle is not null)
            {
                throw new ArgumentException($"Set only one of Engine and Handle for target {target.Name}.");
            }

            return found;
        }

        if (options.TargetEngines is not null)
        {
            // A target without a map entry runs on the engine its config declares, or on its platform's engine.
            return null;
        }

        return options.Engine is null && options.EngineHandle is null && options.EngineFixtures is null
            ? null
            : new InMemoryTargetEngine(options.Engine, options.EngineHandle, options.EngineFixtures);
    }

    private static string NarrowConfig(JsonElement rawConfig, int index, TargetConfig target)
    {
        var root =
            rawConfig.ValueKind == JsonValueKind.Object
                ? (JsonObject)JsonNode.Parse(rawConfig.GetRawText())!
                : new JsonObject();
        if (root["targets"] is not JsonArray targets || index >= targets.Count)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"the run cannot narrow the config to target \"{target.Name}\""
            );
        }

        var narrowed = (JsonObject)root.DeepClone();
        narrowed["targets"] = new JsonArray(targets[index]?.DeepClone());
        return narrowed.ToJsonString();
    }

    private static ReportEngine EngineDescription(TargetConfig target, InMemoryTargetEngine? runtime)
    {
        if (runtime?.Engine is { } engine)
        {
            return BuildReport.DescribeTarget(engine);
        }

        if (runtime?.Handle is { } handle)
        {
            return BuildReport.DescribeTarget(handle.Name, handle.Version);
        }

        if (target.Engine is { } definition)
        {
            return BuildReport.DescribeTarget(definition.Name, definition.Version);
        }

        return target.EngineHandle is { } declared
            ? BuildReport.DescribeTarget(declared.Name, declared.Version)
            : BuildReport.DescribeTarget(null);
    }
}
