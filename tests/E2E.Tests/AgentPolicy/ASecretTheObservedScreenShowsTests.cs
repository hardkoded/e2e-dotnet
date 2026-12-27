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
    [Fact]
    public async Task Reaches_no_observation_text_executor_tree_cache_entry_or_report_whole_or_as_the_part_a_cut_field_keeps()
    {
        var directory = TempCache();
        const string probe = "probeKqZrTmWxpLdsNvbHcjFgyQaeUoiRktYwzXnu";
        const string lead = "leadqzrtmwxplkdsnvbhcjfg";
        const string tail = "tailyqaeuoirktywzxnumbvcxzlkjhgfdsapoiuytrewqmnbvcxzlkj";
        const string multiline = lead + "\r\n\t" + tail;
        const string collapsed = lead + " " + tail;
        var cutName = new string('x', ObservationLimits.Name - collapsed.Length + 20) + " " + collapsed;
        cutName = cutName[..ObservationLimits.Name];
        var cutText = "Output revealed".PadRight(ObservationLimits.Text - collapsed.Length + 30, 'y') + " " + collapsed;
        cutText = cutText[..ObservationLimits.Text];
        static DocumentWorld World(string cutName, string cutText, string probe) =>
            new DocumentWorld().Map("/reveal", page =>
            {
                page.Roots.Add(
                    new DocumentElement
                    {
                        Role = "button",
                        Name = cutName,
                        TestId = probe,
                        OnTap = () =>
                        {
                            page.Roots.Add(
                                new DocumentElement
                                {
                                    Role = "status",
                                    Name = cutName,
                                    Text = cutText,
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

        var secrets = new[] { Secret.Create("probe", probe), Secret.Create("multiline", multiline) };
        using var recordedReport = new ReportDirectory();
        using var replayedReport = new ReportDirectory();
        var recorded = await RunAsync(
            Body,
            World(cutName, cutText, probe),
            cacheDirectory: directory,
            report: recordedReport,
            executor: executor,
            secrets: secrets
        );
        Assert.Null(recorded.Error);

        // The redacted checks still match the redacted screen, so the replay finishes on its own.
        var replayed = await RunAsync(
            Body,
            World(cutName, cutText, probe),
            cacheDirectory: directory,
            report: replayedReport,
            executor: executor,
            secrets: secrets
        );
        Assert.Null(replayed.Error);
        Assert.Equal("self-finalized", results[1].Cache?.Mode);
        Assert.Equal(1, results[1].Actions);

        // Read JSON unescaped, since the cache writes a marker's angle brackets as \u003C and \u003E.
        var relaxed = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var entries = Directory
            .GetFiles(directory, "*", SearchOption.AllDirectories)
            .Select(file => JsonNode.Parse(File.ReadAllText(file))!.ToJsonString(relaxed))
            .ToList();
        Assert.Single(entries);
        Assert.Contains("reveal the {field} for <secret:probe>", entries[0], StringComparison.Ordinal);
        Assert.DoesNotContain("private-output-name", entries[0], StringComparison.Ordinal);
        Assert.Contains("<secret:multiline>", entries[0], StringComparison.Ordinal);

        // The observation text is every screen the executor read, in its text and tree.
        Assert.Contains("<secret:probe>", string.Join('\n', seen), StringComparison.Ordinal);

        // The documents the two sessions wrote are valid, and so are the act results and run outcomes the port returns.
        recordedReport.Read();
        replayedReport.Read();
        var written = seen.Concat(entries)
            .Append(File.ReadAllText(Path.Combine(recordedReport.Output, "report.json")))
            .Append(File.ReadAllText(Path.Combine(replayedReport.Output, "report.json")))
            .Append(JsonSerializer.Serialize(results, relaxed))
            .Append(JsonSerializer.Serialize(new[] { recorded, replayed }, relaxed));
        foreach (var fragment in new[] { probe, multiline, collapsed, lead[..12], tail[..8] })
        {
            foreach (var text in written)
            {
                Assert.DoesNotContain(fragment, text, StringComparison.Ordinal);
            }
        }
    }
}
