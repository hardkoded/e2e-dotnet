// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.ReportJson;
using static E2E.Tests.AgentAct.ExecutorKit;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.AgentPolicy;

public sealed class ASecretTheObservedScreenShowsTests
{
    // JSON unescaped, so a marker's angle brackets read as written.
    private static readonly JsonSerializerOptions Relaxed = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public async Task Reaches_no_observation_text_executor_tree_cache_entry_or_report_as_written_or_with_its_whitespace_widened()
    {
        var directory = TempCache();
        const string probe = "probeKqZrTmWxpLdsNvbHcjFgyQaeUoiRktYwzXnu";
        const string lead = "leadqzrtmwxplkdsnvbhcjfg";
        const string tail = "tailyqaeuoirktywzxnumbvcxzlkjhgfdsapoiuytrewqmnbvcxzlkj";
        const string phrase = lead + " " + tail;
        const string shownName = "Reveal " + phrase;
        const string shownText = "Output revealed " + lead + "\n\t" + tail;
        static DocumentWorld World(string shownName, string shownText, string probe) =>
            new DocumentWorld().Map("/reveal", page =>
            {
                page.Roots.Add(
                    new DocumentElement
                    {
                        Role = "button",
                        Name = shownName,
                        TestId = probe,
                        OnTap = () =>
                        {
                            page.Roots.Add(
                                new DocumentElement
                                {
                                    Role = "status",
                                    Name = shownName,
                                    Text = shownText,
                                    TestId = probe,
                                }
                            );
                            page.Roots.Add(
                                new DocumentElement
                                {
                                    Role = "heading",
                                    Name = "Revealed",
                                    Text = "Revealed",
                                }
                            );
                        },
                    }
                );
            });
        var seen = new List<string>();
        var executor = new TestExecutor("screen-reader", async (context, token) =>
        {
            var before = await context.ObserveAsync(new ExecutorObserveOptions { Tree = true }, token);
            var button = Regex.Match(before.Text, "#(\\S+) button ");
            Assert.True(button.Success, before.Text);
            await context.Actions.TapAsync(new ExecutorTarget(button.Groups[1].Value), token);
            var after = await context.ObserveAsync(new ExecutorObserveOptions { Tree = true }, token);
            seen.Add(before.Text);
            seen.Add(JsonSerializer.Serialize(before.Tree));
            seen.Add(after.Text);
            seen.Add(JsonSerializer.Serialize(after.Tree));
            return Passed(
                "revealed",
                new ReplayCheck
                {
                    Role = "status",
                    Check = "contains",
                    Expected = "Output revealed",
                },
                new ReplayCheck { Text = "Revealed", Check = "visible" }
            );
        }) { Version = "1" };

        var results = new List<ActResult>();
        async Task Body(TestContext ctx)
        {
            await ctx.Screen.NavigateAsync("/reveal");
            results.Add(
                await ctx.Agent.ActAsync(
                    "reveal the {field} for " + probe + " and wait for Revealed",
                    new ActOptions { Params = new Dictionary<string, object?> { ["field"] = "private-output-name" } }
                )
            );
            await Expect.That(ctx.Screen.GetByRole("status")).ToBeVisibleAsync();
        }

        var secrets = new[] { Secret.Create("probe", probe), Secret.Create("phrase", phrase) };
        using var recordedReport = new ReportDirectory();
        using var replayedReport = new ReportDirectory();
        var recorded = await RunAsync(
            Body,
            World(shownName, shownText, probe),
            cacheDirectory: directory,
            report: recordedReport,
            executor: executor,
            secrets: secrets
        );
        Assert.Null(recorded.Error);

        // The redacted checks still match the redacted screen, so the replay finishes on its own.
        var replayed = await RunAsync(
            Body,
            World(shownName, shownText, probe),
            cacheDirectory: directory,
            report: replayedReport,
            executor: executor,
            secrets: secrets
        );
        Assert.Null(replayed.Error);
        Assert.Equal("self-finalized", results[1].Cache?.Mode);
        Assert.Equal(1, results[1].Actions);

        var entries = Directory
            .GetFiles(directory, RecordingFiles.Pattern, SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .ToList();
        Assert.Single(entries);
        Assert.Contains("reveal the {field} for <secret:probe>", entries[0], StringComparison.Ordinal);
        Assert.DoesNotContain("private-output-name", entries[0], StringComparison.Ordinal);
        Assert.Contains("<secret:phrase>", entries[0], StringComparison.Ordinal);

        // The observation text is every screen the executor read, in its text and tree.
        Assert.Contains("<secret:probe>", string.Join('\n', seen), StringComparison.Ordinal);

        // The documents the two sessions wrote are valid, and so are the act results and run outcomes the port returns.
        recordedReport.Read();
        replayedReport.Read();
        var written = seen.Concat(entries)
            .Append(File.ReadAllText(Path.Combine(recordedReport.Output, "report.json")))
            .Append(File.ReadAllText(Path.Combine(replayedReport.Output, "report.json")))
            .Append(JsonSerializer.Serialize(results, Relaxed))
            .Append(JsonSerializer.Serialize(new[] { recorded, replayed }, Relaxed));
        foreach (var fragment in new[] { probe, lead, tail })
        {
            foreach (var text in written)
            {
                Assert.DoesNotContain(fragment, text, StringComparison.Ordinal);
            }
        }
    }
}
