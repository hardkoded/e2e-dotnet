// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Tests.Realm;
using static E2E.Tests.ReportStatus.ReportStatusBuilders;

namespace E2E.Tests.SerialRecord;

/// <summary>
/// Upstream: packages/e2e/tests/unit/serial-record.test.ts, describe('serial attempt record provenance'): what a serial group attempt
/// records about its retry. The decision to cut it is on the record before it streams, and the report reads it back. The module is declared
/// through <see cref="CollectedModule"/> in place of <c>collectModule</c>, and the test's stub target has the engine of <c>stubEngine('web')</c>.
/// </summary>
public sealed class SerialAttemptRecordProvenanceTests
{
    private static readonly ResolvedTestOptions Options = new(null, null, [], null, ["default"], null, false);

    private static ReportAttempt FailedAttempt(int index, long durationMs) =>
        new()
        {
            Id = $"attempt-{index}",
            StartedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Status = AttemptStatus.Failed,
            DurationMs = durationMs,
            Error = ReportError.Of(ErrorSerializer.Serialize(new Exception("first attempt fails"))),
        };

    private static ResolvedTarget MakeTarget(string name) => new(name, "web", new AppConfig());

    /// <summary>Two members of one serial group in <c>tests/a.e2e.ts</c>.</summary>
    private static List<TestTargetPair> SerialPairs(ResolvedTarget target) =>
        [
            .. new[] { "step 1", "step 2" }.Select(
                (title, declarationIndex) =>
                {
                    const string file = "tests/a.e2e.ts";
                    var test = new CollectedTest
                    {
                        Kind = TestKind.Test,
                        Title = title,
                        TitlePath = [title],
                        ScreenshotTitleShared = false,
                        DeclarationIndex = declarationIndex,
                        File = file,
                        Id = $"{file}::{title}",
                        SerialId = $"{file}::wizard",
                        Options = Options,
                    };
                    return new TestTargetPair
                    {
                        Test = test,
                        Target = target,
                        Agent = "default",
                        Repeat = 0,
                        Options = Options,
                        Disposition = Disposition.Run,
                    };
                }
            ),
        ];

    [Theory]
    [InlineData("collection")]
    [InlineData("launch")]
    [InlineData("interrupted")]
    [InlineData("reached")]
    public async Task Streams_the_cut_decision_before_extraction_for_retries(string mode)
    {
        var target = MakeTarget("web");
        var pairs = SerialPairs(target)
            .Take(1)
            .Select(pair => pair with { Options = pair.Options with { Retries = 1 } })
            .ToList();
        var file = new FileRef(pairs[0].Test.File, $"/project/{pairs[0].Test.File}");
        using var controller = new CancellationTokenSource();
        var created = 0;
        var realms = new RealmManager(
            new WorkerFixturePool(BuiltInTarget.Of(target)),
            BuiltInTarget.Of(target),
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1),
            runErrors: [],
            load: _ =>
            {
                created++;
                if (created == 2 && mode == "collection")
                {
                    throw new InvalidOperationException("retry collection failed");
                }

                return Task.FromResult(
                    CollectedModule.Collect(module =>
                    {
                        foreach (var pair in pairs)
                        {
                            module.Test(pair.Test.Title);
                        }
                    })
                );
            }
        );
        List<ReportSerialAttempt> streamed = [];
        List<ReportSerialGroup> groups = [];
        List<ReportResult> results = [];
        var dir = Directory.CreateTempSubdirectory("e2e-serial-record-").FullName;
        var runId = "018f0f5c-7b2a-7abc-8abc-0123456789ab";
        var host = new SerialTestHost(target, dir, runId, controller.Token, realms)
        {
            OnLaunch = () =>
            {
                if (created == 2 && mode == "launch")
                {
                    throw new InvalidOperationException("retry launch failed");
                }
            },
            OnRunAttempt = (_, _, _, index) =>
            {
                if (index == 1 && mode == "interrupted")
                {
                    controller.Cancel();
                }

                return Task.FromResult(FailedAttempt(index, index == 0 ? 1250 : 0));
            },
            OnEmit = results.Add,
            OnEmitSerialGroup = groups.Add,
            OnSerialAttemptFinished = (_, attempt) =>
            {
                Assert.Equal(attempt.CutRetry, IndexOf(streamed) > 0 && mode != "reached");
                streamed.Add(attempt);
            },
        };
        try
        {
            await Serial.RunSerialUnitAsync(host, pairs, file);
            Assert.Equal([false, mode != "reached"], streamed.Select(attempt => attempt.CutRetry));
            var report = Build(results, serialGroups: groups);
            var serialized = ReportWire.Document(report, "results");
            Assert.Equal(
                [false, mode != "reached"],
                serialized["run"]!["serialGroups"]![0]!["attempts"]!
                    .AsArray()
                    .Select(attempt => attempt!["cutRetry"]!.GetValue<bool>())
            );
            // The outcome reads the report as a consumer has it, from its wire form.
            var read = ReportSerializer.Read(serialized);
            var result = E2E.Reports.Outcome.Of(read.Run.Results[0], read);
            Assert.Equal(mode == "reached" ? 0 : 1250, result.DurationMs);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>The index of the attempt about to be streamed: how many came before it.</summary>
    private static int IndexOf(List<ReportSerialAttempt> streamed) => streamed.Count;
}
