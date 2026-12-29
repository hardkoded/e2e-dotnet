// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Session;

namespace E2E.NUnit.Tests.McpTestRun;

/// <summary>
/// <c>describe('the poll intervals of the config')</c> of <c>tests/integration/mcp-test-run.test.ts</c> (e2e-inc/e2e#4243). It runs
/// <see cref="SessionHost"/> in process, as upstream's <c>inProcessHost</c> does, on a real browser at the testbed and with the host config's
/// <c>expect.poll.intervals</c>; the test's opening text is the port's (<c>Test "&lt;full name&gt;" ended without failing after ...</c>), so the
/// test checks that wording and the reads the body and <c>afterEach</c> made.
/// </summary>
public sealed class ThePollIntervalsOfTheConfigTests
{
    /// <summary>The <see cref="AppContext"/> key the fixture reads for where it logs its reads.</summary>
    internal const string ReadsPathKey = "e2e.poll-intervals-of-the-config.reads";

    private static readonly string Name =
        typeof(PollIntervalsFixture).FullName + "." + nameof(PollIntervalsFixture.Polls);

    [Test]
    [NonParallelizable]
    public async Task Apply_in_the_body_and_in_afterEach()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-poll-intervals-config-").FullName;
        var reads = Path.Combine(dir, "poll-reads.txt");
        AppContext.SetData(ReadsPathKey, reads);
        var sessions = Host(dir);
        try
        {
            var opened = await sessions.OpenAsync(new OpenSessionOptions { Test = Name });
            Assert.That(opened.Text, Does.StartWith("Test \"" + Name + "\" ended without failing after "));
            await sessions.CloseAsync("done");
            Assert.That(File.ReadAllText(reads), Is.EqualTo("body 1\nafterEach 1\n"));
        }
        finally
        {
            // One throw must not skip the next disposal.
            try
            {
                await sessions.CloseAllAsync("done");
            }
            finally
            {
                sessions.Dispose();
                AppContext.SetData(ReadsPathKey, null);
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
        }
    }

    /// <summary>A host on this assembly and the testbed, as upstream's <c>inProcessHost</c> is on its project, whose config sets the poll intervals.</summary>
    private static SessionHost Host(string dir)
    {
        var config =
            """{ "testAssembly": """
            + JsonSerializer.Serialize(typeof(ThePollIntervalsOfTheConfigTests).Assembly.Location)
            + """, "targets": [{ "name": "web", "platform": "web", "app": { "url": """
            + JsonSerializer.Serialize(E2E.Playground.Testbed.Url)
            + """ } }], "expect": { "poll": { "intervals": [5000] } } }""";
        return new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = _ => Path.Combine(dir, "e2e.config.json"),
                LoadConfig = _ => Task.FromResult(E2EConfig.Parse(config, dir, _ => null)),
                Log = (_, _) => { },
            }
        );
    }

    /// <summary>The test <see cref="ThePollIntervalsOfTheConfigTests"/> runs: its own config turns the cache off, so only the host's poll intervals apply.</summary>
    [Explicit("Run by ThePollIntervalsOfTheConfigTests")]
    public sealed class PollIntervalsFixture : E2ETest
    {
        private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
            """{ "cache": { "mode": "off" } }""",
            Path.GetTempPath(),
            _ => null
        );

        protected override E2EConfig Config => FixtureConfig;

        protected override string? BaseUrl => E2E.Playground.Testbed.Url;

        [Test]
        public Task Polls() => LogReadsAsync("body");

        [TearDown]
        public Task Logs_afterEach() => LogReadsAsync("afterEach");

        [E2E.SlopwatchSuppress("SW003", "The poll is expected to time out; the read count is what the test checks")]
        private static async Task LogReadsAsync(string phase)
        {
            var reads = 0;
            try
            {
                await Expect
                    .Poll(
                        () =>
                        {
                            reads += 1;
                            return false;
                        },
                        new PollOptions { Timeout = TimeSpan.FromMilliseconds(300) }
                    )
                    .ToBeAsync(true);
            }
            catch (TestException)
            {
                // The poll is expected to time out; the read count is what the test checks.
            }

            await File.AppendAllTextAsync(
                (string)AppContext.GetData(ThePollIntervalsOfTheConfigTests.ReadsPathKey)!,
                phase + " " + reads + "\n"
            );
        }
    }
}
