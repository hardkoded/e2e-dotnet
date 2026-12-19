// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.AppLogFiles.AppLogFilesKit;
using R = E2E.Reports;

namespace E2E.Tests.AppLogFiles;

/// <summary>
/// Upstream: packages/e2e/tests/integration/app-log-files.test.ts, describe('app log files'): the app log files a run keeps, end to end: each attempt that
/// keeps its trace writes what <c>app.logs</c> and <c>app.errors</c> kept as <c>logs/&lt;context&gt;.jsonl</c>, one per context, redacted with what the attempt
/// knows when it ends, and the report and the trace page name them.
/// </summary>
public sealed class AppLogFilesRun : IAsyncLifetime
{
    internal FixtureProject Project = null!;
    internal RunOutcome Outcome = null!;
    private CoreFakeEngine _engine = null!;

    // Upstream's `secrets.get('sibling')`: a handle of its own for each test, so none has resolved the value before the test fills it.
    private Secret NewSibling() =>
        E2EConfig
            .Parse("""{ "secrets": {} }""", Project.Dir, _ => null)
            .WithSecretProvider("sibling", SiblingProvider)
            .Secrets.Get("sibling");

    public async Task InitializeAsync()
    {
        E2E.Tests.SessionSecrecy.SecretsSharedBySessionsInOneProcessTests.ClearShared();
        Project = RunProject.CreateProject();
        _engine = LoggingEngine();
        var members = new InMemoryScope([], [], "members") { Serial = true };
        Outcome = await RunProject.RunExistingAsync(
            Project,
            new RunProjectOptions
            {
                Tests =
                [
                    // First: a value a context learns stays known to the worker's later attempts (`LaunchSharing`), where upstream's workers start each
                    // test with none, and this one needs the value unknown when its entry arrives.
                    new InMemoryTest("logs a value cut at the field limit before a context learns it", async session =>
                    {
                        await session.Screen.NavigateAsync("/long-echo");
                        var made = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "learner" });
                        await made.Screen.NavigateAsync("/sibling");
                        await made.Screen.GetByLabel("Field").FillAsync(NewSibling());
                    }),
                    new InMemoryTest("first member", async session => await session.Screen.NavigateAsync("/one"))
                    {
                        Scopes = [members],
                    },
                    new InMemoryTest("member with no step", _ =>
                    {
                        _engine.Emit(
                            GroupSession,
                            new AppLogEntry(AppLogSource.Console, AppLogLevel.Warning, "from a member with no step")
                        );
                        return Task.CompletedTask;
                    }) { Scopes = [members] },
                    new InMemoryTest("keeps each context apart", async session =>
                    {
                        await session.Screen.NavigateAsync("/own");
                        var made = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "made" });
                        await made.Screen.NavigateAsync("/sibling");
                        await made.Screen.GetByLabel("Field").FillAsync(NewSibling());
                        await made.CloseAsync();
                        await session.Screen.NavigateAsync("/echo");
                    }),
                    new InMemoryTest("passes under retain-on-failure", async session =>
                    {
                        await session.Screen.NavigateAsync("/own");
                        var made = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "made" });
                        await made.Screen.NavigateAsync("/two");
                    }) { Trace = RecordingMode.RetainOnFailure },
                    new InMemoryTest("fails under retain-on-failure", async session =>
                    {
                        await session.Screen.NavigateAsync("/own");
                        throw new InvalidOperationException("planted");
                    }) { Trace = RecordingMode.RetainOnFailure },
                    new InMemoryTest("logs a value before a context learns it", async session =>
                    {
                        await session.Screen.NavigateAsync("/echo");
                        var made = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "learner" });
                        await made.Screen.NavigateAsync("/sibling");
                        await made.Screen.GetByLabel("Field").FillAsync(NewSibling());
                    }),
                    new InMemoryTest("passes but never saves its session", async session =>
                        await session.Screen.NavigateAsync("/own")
                    )
                    {
                        Saves = ["seeded"],
                        Trace = RecordingMode.RetainOnFailure,
                    },
                    new InMemoryTest("needs the setup to run", async session =>
                        await session.Screen.NavigateAsync("/own")
                    )
                    {
                        Session = "seeded",
                    },
                ],
                EngineHandle = EngineHandleAdapter.ToHandle(_engine),
                NoCache = true,
                Config = JsonSerializer.Serialize(new Dictionary<string, object> { ["trace"] = "on" }),
            }
        );
    }

    public Task DisposeAsync()
    {
        Project?.Cleanup();
        E2E.Tests.SessionSecrecy.SecretsSharedBySessionsInOneProcessTests.ClearShared();
        return Task.CompletedTask;
    }
}

/// <summary>The tests of <see cref="AppLogFilesRun"/>: upstream's <c>describe('app log files')</c>.</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class AppLogFilesTests(AppLogFilesRun run) : IClassFixture<AppLogFilesRun>
{
    // The trace page of the test titled `title`. The run writes an ordinary test's result directory under no file name, so the directory is found
    // by the id hash that ends it.
    private string TracePage(string title)
    {
        var result = run.Outcome.Report.Run.Results.First(candidate => candidate.TitlePath[^1] == title);
        var segment = ArtifactPaths.ResultSegment(result.Id, result.File, result.TitlePath);
        var hash = segment[(segment.LastIndexOf('-') + 1)..];
        var directory = Directory
            .GetDirectories(Path.Combine(run.Project.Dir, ".e2e/results"))
            .First(each => each.EndsWith(hash, StringComparison.Ordinal));
        return File.ReadAllText(Path.Combine(directory, "trace.md"));
    }

    private static string Tail(string? path) => string.Join('/', (path ?? "").Split('/')[^2..]);

    [Fact]
    public void Writes_a_file_per_context_names_each_in_the_report_and_on_the_trace_page_and_redacts_a_closed_contexts_secret_in_both()
    {
        var result = RunProject.ResultByTitle(run.Outcome, "keeps each context apart");
        Assert.Equal(R.ResultStatus.Passed, result.Status);
        var files = result.Attempts[0].Artifacts.Where(artifact => artifact.Kind == ArtifactKind.Log).ToList();
        Assert.Equal(
            [("made", "logs/made.jsonl"), (null, "logs/default.jsonl")],
            files.Select(file => (file.Actor, Tail(file.Path)))
        );
        foreach (var file in files)
        {
            Assert.Equal("application/x-ndjson", file.MediaType);
            Assert.Equal(ArtifactRedaction.Complete, file.Redaction);
            Assert.Equal(ArtifactProducerKind.Attempt, file.Producer.Kind);
            Assert.Matches("^[0-9a-f]{64}$", file.Sha256 ?? "");
        }

        var made = Assert.Single(ReadLines(run.Project, files[0].Path));
        Assert.Equal("log", made.GetProperty("kind").GetString());
        Assert.Equal("info", made.GetProperty("level").GetString());
        Assert.Equal("context has <secret:sibling>", made.GetProperty("text").GetString());
        var own = ReadLines(run.Project, files[1].Path);
        Assert.Equal(
            [("log", "warning", "opened /own"), ("log", "warning", "echo <secret:sibling>")],
            own.Select(line =>
                (
                    line.GetProperty("kind").GetString()!,
                    line.GetProperty("level").GetString()!,
                    line.GetProperty("text").GetString()!
                )
            )
        );
        var page = TracePage("keeps each context apart");
        Assert.Contains("[made app log](attempt-1/logs/made.jsonl)", page, StringComparison.Ordinal);
        Assert.Contains("[app log](attempt-1/logs/default.jsonl)", page, StringComparison.Ordinal);
        ReportSchema.AssertValidReport(run.Outcome.Document!);
    }

    [Fact]
    public void Writes_each_serial_group_member_a_file_of_its_own_one_with_no_step_included_and_links_each_members_page_to_its_own_alone()
    {
        var attempt = run.Outcome.Report.Run.SerialGroups[0].Attempts[0];
        Assert.Equal([1, 0], attempt.Members.Select(member => member.Steps.Count));
        var files = attempt.Artifacts.Where(artifact => artifact.Kind == ArtifactKind.Log).ToList();

        // Each member's artifact ids are minted from its id in the report, which is what tells whose file is whose.
        Assert.Equal(
            [0, 1],
            files.Select(artifact =>
                attempt
                    .Members.ToList()
                    .FindIndex(member => artifact.Id.StartsWith($"{member.Id}:artifact:", StringComparison.Ordinal))
            )
        );
        var lines = files.Select(artifact => Assert.Single(ReadLines(run.Project, artifact.Path))).ToList();
        Assert.Equal(
            ["opened /one", "from a member with no step"],
            lines.Select(line => line.GetProperty("text").GetString())
        );
        Assert.All(lines, line => Assert.Equal("warning", line.GetProperty("level").GetString()));
        var names = files.Select(artifact => Path.GetFileName(artifact.Path ?? "")).ToList();
        foreach (var (title, index) in new[] { ("first member", 0), ("member with no step", 1) })
        {
            var page = TracePage(title);
            Assert.Contains($"logs/{names[index]}", page, StringComparison.Ordinal);
            Assert.DoesNotContain($"logs/{names[1 - index]}", page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Redacts_a_value_the_test_logged_before_a_context_learned_it_in_the_file_the_trace_page_and_the_report()
    {
        var result = RunProject.ResultByTitle(run.Outcome, "logs a value before a context learns it");
        Assert.Equal(R.ResultStatus.Passed, result.Status);
        var attempt = result.Attempts[0];
        var own = attempt.Artifacts.First(artifact => artifact.Kind == ArtifactKind.Log && artifact.Actor is null);
        var line = Assert.Single(ReadLines(run.Project, own.Path));
        Assert.Equal("warning", line.GetProperty("level").GetString());
        Assert.Equal("echo <secret:sibling>", line.GetProperty("text").GetString());
        Assert.Equal(["echo <secret:sibling>"], attempt.AppLog?.Select(record => record.Text));
        Assert.Contains(
            "echo <secret:sibling>",
            TracePage("logs a value before a context learns it"),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Redacts_the_part_of_a_value_a_fields_cut_kept_when_a_context_learned_the_value_after_the_entry_arrived()
    {
        var attempt = RunProject
            .ResultByTitle(run.Outcome, "logs a value cut at the field limit before a context learns it")
            .Attempts[0];
        var own = attempt.Artifacts.First(artifact => artifact.Kind == ArtifactKind.Log && artifact.Actor is null);
        Assert.Equal(ArtifactRedaction.Complete, own.Redaction);
        var line = Assert.Single(ReadLines(run.Project, own.Path));
        Assert.Matches(@"x<secret:sibling>…\[cut: 134494 more characters\]$", line.GetProperty("text").GetString());
        Assert.DoesNotContain(Sibling[..8], line.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_no_file_for_an_attempt_that_keeps_no_trace_and_one_for_an_attempt_that_does()
    {
        IReadOnlyList<string> Logs(string title) =>
            [
                .. RunProject
                    .ResultByTitle(run.Outcome, title)
                    .Attempts[0]
                    .Artifacts.Where(artifact => artifact.MediaType == "application/x-ndjson")
                    .Select(artifact => Path.GetFileName(artifact.Path ?? "")),
            ];
        Assert.Empty(Logs("passes under retain-on-failure"));
        Assert.Equal(["default.jsonl"], Logs("fails under retain-on-failure"));
        Assert.Equal(
            "SESSION_CONTRACT",
            RunProject.ResultByTitle(run.Outcome, "passes but never saves its session").Attempts[0].Error?.Code
        );
        Assert.Equal(["default.jsonl"], Logs("passes but never saves its session"));
    }

    [Fact]
    public void Leaves_no_secret_value_in_any_file_the_run_wrote_nor_in_the_report()
    {
        foreach (var (file, text) in RunProject.ContentsUnder(Path.Combine(run.Project.Dir, ".e2e")))
        {
            Assert.False(text.Contains(Sibling, StringComparison.Ordinal), file);
        }

        Assert.DoesNotContain(Sibling, JsonSerializer.Serialize(run.Outcome.Report), StringComparison.Ordinal);
    }
}
