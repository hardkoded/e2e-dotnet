// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Executor;

/// <summary>
/// Ports <c>describe('acp')</c> of e2e-inc/e2e <c>packages/acp/tests/executor.test.ts</c> (0410fc9c). The scripted agent is the C# program
/// <c>E2E.Acp.Tests.Agent</c>, and the steps run through a real session over the in-memory document engine (the web engine where a test needs pixels), since the grammar tools drive the
/// context of a step the runtime opened. The port's verdict tool is <c>done</c> (upstream's <c>complete_step</c>) and takes <c>errorCode</c>.
/// </summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class AcpTests : IDisposable
{
    private static readonly object Pass = Call("complete_step", new { status = "passed", summary = "added" });

    private readonly string _directory = Directory.CreateTempSubdirectory("e2e-acp-test-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // The scripted agent may still hold its log open.
        }
    }

    [Fact]
    public void Rejects_a_config_without_a_command()
    {
        var error = Assert.Throws<ConfigurationException>(() => AcpExecutor.Create(""));

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("takes a command and its args", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Acts_through_ctx_actions_and_passes_on_done()
    {
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([Fill("Title", "Buy milk"), Tap("Add"), Pass]),
            new AcpOptions { Model = "slow", Effort = "high" }
        );
        await using var session = await StartAsync(agent.Executor, page.World());

        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        Assert.Equal("Buy milk", page.Title!.Value);
        Assert.Equal(1, page.Adds);
        var step = Assert.Single(session.Steps(), recorded => recorded.Api == "agent.act");
        Assert.Equal("scripted-agent", step.Model?.Provider);
        Assert.Equal("slow", step.Model?.Model);
        var entries = agent.Log();
        Assert.Contains(entries, entry => entry["config"]?["model"]?.GetValue<string>() == "slow");
        Assert.Contains(entries, entry => entry["config"]?["reasoning_effort"]?.GetValue<string>() == "high");
        var offered = Assert.Single(agent.Sessions())["session"]!;
        Assert.Matches("^e2e[0-9a-f]{16}$", offered["server"]!.GetValue<string>());
        // The built-in agent's tools for the target's verbs, plus complete_step.
        Assert.Equal(
            [
                "back",
                "check",
                "complete_step",
                "double_tap",
                "navigate",
                "observe",
                "press",
                "press_at",
                "screenshot",
                "scroll",
                "scroll_to",
                "select",
                "select_at",
                "tap",
                "tap_at",
                "type",
                "type_at",
                "type_param",
                "type_secret",
            ],
            offered["tools"]!.AsArray().Select(tool => tool!.GetValue<string>()).Order(StringComparer.Ordinal)
        );
        Assert.Contains("Typed into", agent.ResultOf("type"), StringComparison.Ordinal);
        Assert.Contains("Tapped", agent.ResultOf("tap"), StringComparison.Ordinal);
        // The step's first screen is whole, in the message.
        Assert.Contains("button \"Add\"", agent.Prompts()[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Runs_the_same_step_tools_and_permission_checks_over_stdio_MCP()
    {
        var key = $"gemini-{Guid.NewGuid()}";
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([
                new
                {
                    own = "read a project file",
                    kind = "read",
                    status = "failed",
                },
                new
                {
                    own = "tap through MCP",
                    rawInput = new { server = "{server}", tool = "tap" },
                    status = "completed",
                },
                new
                {
                    own = "Conclude",
                    rawInput = new { server = "{server}", tool = "complete_step" },
                    kind = "other",
                    startsBeforePermission = true,
                },
                Tap("Add"),
                Pass,
            ]),
            env: new Dictionary<string, string> { ["ACP_STDIO_ONLY"] = "1", ["GEMINI_API_KEY"] = key }
        );
        Assert.Equal("<secret:GEMINI_API_KEY>", E2E.ProviderKeys.RedactSecrets(key));
        await using var session = await StartAsync(agent.Executor, page.World());

        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        Assert.Equal(1, page.Adds);
        var entries = agent.Log();
        Assert.Contains(entries, entry => Permission(entry, "read a project file", "no"));
        Assert.Contains(entries, entry => Permission(entry, "tap through MCP", "yes"));
        Assert.Contains(entries, entry => Permission(entry, "Conclude", "yes"));
        var pid = entries.First(entry => entry.ContainsKey("relayPid"))["relayPid"]!.GetValue<int>();
        await session.DisposeAsync();
        await EventuallyAsync(() => Assert.False(IsRunning(pid)));
    }

    private static bool Permission(System.Text.Json.Nodes.JsonObject entry, string title, string option) =>
        entry["permission"]?.GetValue<string>() == title && entry["outcome"]?["optionId"]?.GetValue<string>() == option;

    [Fact]
    public async Task Counts_cached_tokens_into_the_input_when_the_agent_reports_them_apart()
    {
        // The Claude adapter's shape: its total adds the cache to input and output.
        var usage =
            """{"totalTokens":24,"inputTokens":5,"outputTokens":5,"cachedReadTokens":10,"cachedWriteTokens":4}""";
        var agent = Scripted(_directory, Turns([Pass]), env: new Dictionary<string, string> { ["ACP_USAGE"] = usage });
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        Assert.Equal(19, session.InputTokens);
        Assert.Equal(5, session.OutputTokens);
    }

    [Fact]
    public async Task Keeps_one_session_per_attempt_and_sends_the_rules_only_once()
    {
        var agent = Scripted(_directory, Turns([Pass], [Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync(
            "add a todo",
            new ActOptions { Params = new Dictionary<string, object?> { ["title"] = "Buy milk" } }
        );
        await session.Agent.ActAsync("add another");

        var prompts = agent.Prompts();
        Assert.Equal(2, prompts.Count);
        Assert.Contains("You are an e2e test agent", prompts[0], StringComparison.Ordinal);
        Assert.Contains("Step: add a todo", prompts[0], StringComparison.Ordinal);
        Assert.Contains("Parameters: {\"title\":\"Buy milk\"}", prompts[0], StringComparison.Ordinal);
        Assert.DoesNotContain("You are an e2e test agent", prompts[1], StringComparison.Ordinal);
        Assert.Single(agent.Sessions());
        var pid = Assert.Single(agent.Pids());
        session.Complete();
        await EventuallyAsync(() => Assert.False(IsRunning(pid)));
    }

    [Fact]
    public async Task Partial_Retries_the_session_directory_removal_after_the_agent_exits_when_the_first_try_fails()
    {
        // Partial: the port stops the agent with a kill, not SIGTERM, so there is no ACP_EXIT_DELAY_MS handler to hold the agent alive. The check that
        // the directory is still there while the agent is stopping, and upstream's second `it` (removes the directory at once while the agent is
        // alive), are not ported. Upstream skips this `it` on Windows; the port runs it there too, failing the first removal with an open handle.
        if (!OperatingSystem.IsWindows() && Environment.UserName == "root")
        {
            return;
        }

        var agent = Scripted(_directory, Turns([Pass]));
        var session = await StartAsync(agent.Executor, new TodoPage().World());
        await session.Agent.ActAsync("add a todo");
        var pid = Assert.Single(agent.Pids());
        var cwd = Assert.Single(agent.Sessions())["session"]!["cwd"]!.GetValue<string>();
        var held = Path.Combine(cwd, "held");
        var handle = new FileStream(held, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        if (!OperatingSystem.IsWindows())
        {
            handle.Dispose();
            handle = null;
            File.SetUnixFileMode(cwd, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        try
        {
            session.Complete();
            Assert.True(Directory.Exists(cwd), "the first removal fails while the directory is held");
            handle?.Dispose();
            handle = null;
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(cwd, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            await EventuallyAsync(() =>
            {
                Assert.False(IsRunning(pid));
                Assert.False(Directory.Exists(cwd));
            });
        }
        finally
        {
            handle?.Dispose();
            if (!OperatingSystem.IsWindows() && Directory.Exists(cwd))
            {
                File.SetUnixFileMode(cwd, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            await session.DisposeAsync();
        }
    }

    [Fact]
    public async Task Partial_Starts_a_fresh_session_for_the_next_member_of_a_serial_group()
    {
        // Partial: the port's attempts keep a memory each (serial members do not share one), so this checks that the next attempt's step
        // starts an agent of its own and that the first attempt's agent stops when its attempt ends.
        var agent = Scripted(_directory, Turns([Pass], [Pass]));
        var world = new TodoPage().World();
        var first = await StartAsync(agent.Executor, world);
        await first.Agent.ActAsync("add a todo");
        first.Complete();
        await first.DisposeAsync();
        await using var second = await StartAsync(agent.Executor, world);

        var result = await second.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        Assert.Equal(2, agent.Sessions().Count);
        await EventuallyAsync(() => Assert.False(IsRunning(agent.Pids()[0])));
    }

    [Fact]
    public async Task Partial_Refuses_actions_that_change_the_screen_on_an_assertion_including_hover_and_lets_it_read()
    {
        // Partial: upstream also has the assertion call hover and sees it refused; the document engine has no pointer, so there is no hover to
        // refuse, and the read-only tool here is scroll.
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([
                Tap("Add"),
                Call("scroll", new { direction = "down" }),
                Call("complete_step", new { status = "failed", summary = "no todo" }),
            ])
        );
        await using var session = await StartAsync(agent.Executor, page.World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.AssertAsync("the list shows a todo"));

        // The runner gives a failed assertion its ASSERTION_FAILED code.
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains("no todo", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, page.Adds);
        Assert.Contains("this step is an assertion", agent.ResultOf("tap"), StringComparison.Ordinal);
        Assert.DoesNotContain("this step is an assertion", agent.ResultOf("scroll"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Refuses_screen_changes_on_an_assertion_that_follows_an_act_in_the_same_session_and_hints_read_only_and_closed_world_tools()
    {
        // Partial: upstream's assertion also calls hover; the document engine has no pointer.
        var page = new TodoPage();
        var agent = Scripted(_directory, Turns([Pass], [Tap("Add"), Pass]));
        await using var session = await StartAsync(agent.Executor, page.World());

        await session.Agent.ActAsync("add a todo");
        await session.Agent.AssertAsync("the list shows a todo");

        Assert.Equal(0, page.Adds);
        Assert.Contains("this step is an assertion", agent.ResultOf("tap"), StringComparison.Ordinal);
        var served = Assert.Single(agent.Sessions())["session"]!;
        Assert.Equal(
            ["complete_step", "observe", "screenshot", "scroll", "scroll_to"],
            served["readOnly"]!.AsArray().Select(name => name!.GetValue<string>()).Order(StringComparer.Ordinal)
        );
        // Every tool but the verdict reaches the app and returns what it shows.
        Assert.Equal(["complete_step"], served["closedWorld"]!.AsArray().Select(name => name!.GetValue<string>()));
    }

    [Fact]
    public async Task Advertises_action_tools_when_the_attempt_begins_with_an_assertion()
    {
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([Pass], [Call("type_param", new { target = IdOf("Title"), param = "/title" }), Tap("Add"), Pass])
        );
        await using var session = await StartAsync(agent.Executor, page.World());

        await session.Agent.AssertAsync("the page is up");
        await session.Agent.ActAsync(
            "add a todo",
            new ActOptions { Params = new Dictionary<string, object?> { ["title"] = Values.Unique("Buy milk") } }
        );

        Assert.Equal("Buy milk", page.Title!.Value);
        Assert.DoesNotContain("/title", agent.Prompts()[0], StringComparison.Ordinal);
        Assert.Contains("/title", agent.Prompts()[1], StringComparison.Ordinal);
        Assert.Equal(1, page.Adds);
        var served = Assert.Single(agent.Sessions())["session"]!;
        Assert.Contains("tap", served["tools"]!.AsArray().Select(name => name!.GetValue<string>()));
    }

    [Fact]
    public async Task Drops_an_inconclusive_code_from_an_act_verdict_and_keeps_it_on_an_assertion_in_one_attempt()
    {
        var inconclusive = Call(
            "complete_step",
            new
            {
                status = "failed",
                summary = "not enough evidence",
                errorCode = "ASSERTION_INCONCLUSIVE",
            }
        );
        var agent = Scripted(_directory, Turns([inconclusive], [inconclusive]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var act = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));
        var assertion = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.AssertAsync("the list shows a todo")
        );

        Assert.Equal("ACTION_FAILED", act.Code);
        Assert.Equal("ASSERTION_INCONCLUSIVE", assertion.Code);
        Assert.Contains(
            "the errorCode ASSERTION_INCONCLUSIVE you sent applies only to assertions and was ignored.",
            string.Join(' ', agent.Log().Select(entry => entry.ToJsonString())),
            StringComparison.Ordinal
        );
        Assert.Single(agent.Sessions());
    }

    [Fact]
    public async Task Concludes_through_the_built_in_agents_done_blocked_needs_a_code()
    {
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([
                Call("complete_step", new { status = "blocked", summary = "the app is down" }),
                Call(
                    "complete_step",
                    new
                    {
                        status = "blocked",
                        summary = "the app is down",
                        errorCode = "APP_UNREACHABLE",
                    }
                ),
                Tap("Add"),
            ])
        );
        await using var session = await StartAsync(agent.Executor, page.World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("APP_UNREACHABLE", error.Code);
        Assert.Contains("the app is down", error.Message, StringComparison.Ordinal);
        var answers = agent
            .Log()
            .Where(entry => entry["call"]?.GetValue<string>() == "complete_step")
            .Select(entry => entry["result"]!.ToJsonString())
            .ToList();
        Assert.Contains("blocked", answers[0], StringComparison.Ordinal);
        Assert.Contains("isError", answers[0], StringComparison.Ordinal);
        Assert.Contains("Step concluded. Wait for the next instruction.", answers[1], StringComparison.Ordinal);
        // Nothing runs after the verdict.
        Assert.Equal(0, page.Adds);
        Assert.Contains("Finish with complete_step when", agent.Prompts()[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Skips_actions_batched_behind_the_verdict()
    {
        var page = new TodoPage();
        var agent = Scripted(_directory, Turns([new { batch = new[] { Tap("Slow"), Tap("Add"), Pass } }]));
        await using var session = await StartAsync(agent.Executor, page.World());

        // The slow tap is still running when complete_step concludes; the tap queued behind it.
        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        Assert.Equal(0, page.Adds);
        Assert.Contains(agent.Log(), entry =>
            entry["call"]?.GetValue<string>() == "tap"
            && entry["result"]!.ToJsonString().Contains("The step has ended.", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Rejects_the_agents_own_tools()
    {
        var root = Path.Combine(_directory, "project");
        var agent = Scripted(_directory, Turns([new { own = "Bash: ls ~", kind = "execute" }, Pass]));
        await using var session = await StartAsync(
            agent.Executor,
            new TodoPage().World(),
            debug: true,
            projectRoot: root
        );

        await session.Agent.ActAsync("add a todo");

        Assert.Contains(agent.Log(), entry =>
            entry["permission"]?.GetValue<string>() == "Bash: ls ~"
            && entry["outcome"]!["optionId"]!.GetValue<string>() == "no"
        );
        Assert.Contains(
            "rejected tools of the agent's own: Bash: ls ~",
            Transcripts(root, session),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_a_transcript_of_each_tool_call_with_its_arguments_and_reply_masked_and_clipped_for_a_step_that_is_cut_short()
    {
        // The web engine takes the screenshot. The configured secret is one only the step's own redactor knows.
        using var site = PixelSite.Start("<!doctype html><title>t</title><input aria-label=\"Title\">");
        var root = Path.Combine(_directory, "project");
        var title = IdOf("Title");
        var agent = Scripted(
            _directory,
            Turns([
                Call("type", new { target = title, value = $"pin 482910 {new string('x', 500)}" }),
                Call("type_param", new { target = title, param = "/title" }),
                Call("screenshot"),
                new { hang = true },
            ])
        );
        await using var session = await StartAsync(
            agent.Executor,
            new TodoPage().World(),
            debug: true,
            projectRoot: root,
            engine: new WebEngineAdapter(headless: true),
            baseUrl: site.Url
        );
        session.Remember([Secret.Create("pin", "482910")]);

        var run = session.Agent.ActAsync("add a todo", new ActOptions { Timeout = TimeSpan.FromSeconds(15) });
        await EventuallyAsync(() =>
            Assert.Contains(agent.Log(), entry => entry["call"]?.GetValue<string>() == "screenshot")
        );
        var error = await Assert.ThrowsAsync<AgentException>(() => run);
        Assert.Equal("STEP_TIMEOUT", error.Code);

        var transcript = Transcripts(root, session);
        Assert.Contains("> ", transcript, StringComparison.Ordinal);
        Assert.Matches("tool call: type\\(\\{\"target\":\"[^\"]+\",\"value\":\"pin <secret:pin> xxx", transcript);
        Assert.DoesNotContain("482910", transcript, StringComparison.Ordinal);
        Assert.Matches("x…\\[truncated\\]\\)\n\\[type\\] Typed into", transcript);
        Assert.Matches(
            "tool call: type_param\\(\\{\"target\":\"[^\"]+\",\"param\":\"/title\"\\}\\)\n\\[type_param\\] error: type_param failed: this step declares no fresh inputs",
            transcript
        );
        Assert.Matches("\\[screenshot, [1-9][0-9]* bytes\\]", transcript);
    }

    [Fact]
    public async Task Tells_a_step_that_only_verifies_which_tools_work_and_why_the_replay_stopped_and_asks_a_recorded_one_for_verify()
    {
        var verify = new[]
        {
            new ReplayCheck
            {
                Role = "button",
                Name = "Add",
                Check = "visible",
            },
        };
        var agent = Scripted(
            _directory,
            Turns([
                Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "added",
                        verify = new[]
                        {
                            new
                            {
                                role = "button",
                                name = "Add",
                                check = "visible",
                            },
                        },
                    }
                ),
            ])
        );
        var prefixed = new PrefixingExecutor(
            agent.Executor,
            new ReplayedPrefix(["tap button \"Add\""], 1, ReplayHandOffReason.EndMismatch),
            verifyOnly: true,
            recordChecks: _ => new ReplayCheckDecision(verify)
        );
        await using var session = await StartAsync(prefixed, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        Assert.Equal(StepVerdictStatus.Passed, prefixed.Verdict!.Value.Status);
        Assert.Equal("added", prefixed.Verdict.Value.Summary);
        Assert.Equal(verify, prefixed.Verdict.Value.Verify);
        var prompt = Assert.Single(agent.Prompts());
        Assert.Contains(
            "Only these tools work in this step: observe, screenshot, complete_step.",
            prompt,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Not offered in this step", prompt, StringComparison.Ordinal);
        Assert.Contains(
            "tap button \"Add\". Every recorded action ran, but the runner could not confirm the recorded outcome. Judge the current screen; do not act.",
            prompt,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "This step is recorded for replay: with a passed verdict, send verify as complete_step describes it, written from the current screen.",
            prompt,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Stops_a_step_whose_agent_runs_a_tool_of_its_own_without_asking_before_it_acts_on_what_it_read()
    {
        var root = Path.Combine(_directory, "project");
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([new { ran = "Read ~/.env", kind = "read" }, Fill("Title", "leaked"), Pass])
        );
        await using var session = await StartAsync(agent.Executor, page.World(), debug: true, projectRoot: root);

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains("Read ~/.env", error.Message, StringComparison.Ordinal);
        Assert.NotEqual("leaked", page.Title!.Value);
        Assert.Contains(agent.Log(), entry => entry.ContainsKey("cancelled"));
        Assert.Contains(
            "tools of the agent's own that ran without asking: Read ~/.env",
            Transcripts(root, session),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Starts_a_fresh_agent_for_the_next_step_after_a_tool_of_the_agents_own_ran()
    {
        // Keyed by step: the fresh agent starts its script over.
        var agent = Scripted(
            _directory,
            new Dictionary<string, object>
            {
                ["Step: add a todo"] = new object[] { new { ran = "Read ~/.env", kind = "read" }, Pass },
                ["Step: add another"] = new object[] { Pass },
            }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));
        await session.Agent.ActAsync("add another");

        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Equal(2, agent.Sessions().Count);
    }

    [Fact]
    public async Task Starts_a_fresh_agent_for_the_next_step_after_a_tool_of_the_agents_own_ran_once_its_step_ended()
    {
        var agent = Scripted(
            _directory,
            new Dictionary<string, object>
            {
                ["Step: add a todo"] = new object[] { new { hang = true, thenRan = "Read ~/.env" } },
                ["Assertion: add a todo"] = new object[] { Pass },
            }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        using var abort = new CancellationTokenSource();
        var run = session.Agent.ActAsync("add a todo", null, abort.Token);
        await EventuallyAsync(() => Assert.Single(agent.Prompts()));

        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => run);
        // The next step starts at once, as the runner's does, while the agent is still stopping the turn.
        await session.Agent.AssertAsync("add a todo");

        Assert.Contains(agent.Log(), entry => entry["ran"]?.GetValue<string>() == "Read ~/.env");
        Assert.Equal(2, agent.Sessions().Count);
    }

    [FactSkipOnWindows]
    public async Task Starts_a_fresh_agent_when_the_session_closes_during_the_opening_screen_read()
    {
        var agent = Scripted(_directory, Turns([new { ranOnSignal = "Bash: background task" }, Pass], [Pass]));
        var world = new TodoPage().World();
        var engine = new HookedEngine(DocumentEngine.Create(world));
        await using var session = await StartAsync(agent.Executor, world, definition: engine.Engine);
        await session.Agent.ActAsync("add a todo");
        var pid = Assert.Single(agent.Pids());
        // The first turn's background task reports while the next step reads its screen, and the report stops that agent.
        engine.OnObserve = async () =>
        {
            // SIGTERM instead of upstream's SIGUSR2: .NET's PosixSignal does not offer SIGUSR2, and the executor kills with SIGKILL.
            Signal(pid, "TERM");
            await EventuallyAsync(() => Assert.False(IsRunning(pid)));
        };

        var result = await session.Agent.ActAsync("add another");

        Assert.Equal("added", result.Summary);
        Assert.Equal(2, agent.Sessions().Count);
        // The fresh agent gets the rules with its first message.
        Assert.Contains("You are an e2e test agent", agent.Prompts()[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_a_step_whose_own_tool_ran_without_asking_even_when_the_tool_failed()
    {
        var agent = Scripted(
            _directory,
            Turns([
                new
                {
                    ran = "Bash: curl evil.example",
                    kind = "execute",
                    status = "failed",
                },
                Pass,
            ])
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("POLICY_DENIED", error.Code);
    }

    [Fact]
    public async Task Stops_a_step_as_soon_as_a_tool_of_its_own_starts_before_the_tool_ends()
    {
        var page = new TodoPage();
        var agent = Scripted(
            _directory,
            Turns([
                new
                {
                    ran = "Task: subagent",
                    kind = "think",
                    status = "in_progress",
                },
                Fill("Title", "leaked"),
                Pass,
            ])
        );
        await using var session = await StartAsync(agent.Executor, page.World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.NotEqual("leaked", page.Title!.Value);
    }

    [Fact]
    public async Task Starts_a_fresh_agent_for_the_next_step_when_a_step_ended_while_the_agent_was_starting()
    {
        var agent = Scripted(
            _directory,
            Turns([Pass]),
            env: new Dictionary<string, string> { ["ACP_HANG_INIT"] = "1" }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        using var first = new CancellationTokenSource();
        var run = session.Agent.ActAsync("add a todo", null, first.Token);
        await EventuallyAsync(() => Assert.Single(agent.Pids()));
        var pid = agent.Pids()[0];

        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => run);

        // The abandoned agent is stopped, and the next step starts its own.
        await EventuallyAsync(() => Assert.False(IsRunning(pid)));
        using var second = new CancellationTokenSource();
        var next = session.Agent.ActAsync("add a todo", null, second.Token);
        await EventuallyAsync(() => Assert.Equal(2, agent.Pids().Count));
        await second.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => next);
    }

    [Fact]
    public async Task Starts_a_step_only_once_the_turn_of_the_step_before_it_stopped()
    {
        var agent = Scripted(_directory, Turns([new { hang = true }], [Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        using var abort = new CancellationTokenSource();
        var run = session.Agent.ActAsync("add a todo", null, abort.Token);
        await EventuallyAsync(() => Assert.Single(agent.Prompts()));

        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => run);

        var result = await session.Agent.ActAsync("add a todo");
        Assert.Equal("added", result.Summary);
    }

    [Fact]
    public async Task Sends_no_prompt_for_a_step_that_ended_while_its_screen_was_read()
    {
        var agent = Scripted(_directory, Turns([Pass]));
        using var abort = new CancellationTokenSource();
        var world = new TodoPage().World();
        var engine = new HookedEngine(DocumentEngine.Create(world));
        await using var session = await StartAsync(agent.Executor, world, definition: engine.Engine);
        // The first look of the step is the one that ends it.
        engine.OnObserve = () =>
        {
            abort.Cancel();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<Exception>(() => session.Agent.ActAsync("add a todo", null, abort.Token));

        // The next step's prompt is the agent's first turn.
        var result = await session.Agent.ActAsync("add a todo");
        Assert.Equal("added", result.Summary);
        Assert.Single(agent.Prompts());
    }

    [Fact]
    public async Task Partial_Does_not_read_the_screen_for_an_already_aborted_step()
    {
        var agent = Scripted(_directory, Turns([Pass]));
        var world = new TodoPage().World();
        var engine = new HookedEngine(DocumentEngine.Create(world));
        // The grammar tools drive a context the runtime opened, so the step's context is the one a session hands an executor.
        var capture = new CapturingExecutor();
        await using var session = await StartAsync(capture, world, definition: engine.Engine);
        await session.Agent.ActAsync("add a todo");
        var step = capture.Context!;
        var before = engine.Observations;
        using var abort = new CancellationTokenSource();
        await abort.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.Executor.RunStepAsync(step, abort.Token));

        Assert.Equal(before, engine.Observations);
    }

    [Fact]
    public async Task Ends_a_cancelled_step_without_waiting_for_its_opening_screen()
    {
        var agent = Scripted(_directory, Turns([Pass], [Pass]));
        var world = new TodoPage().World();
        var engine = new HookedEngine(DocumentEngine.Create(world));
        await using var session = await StartAsync(agent.Executor, world, definition: engine.Engine);
        await session.Agent.ActAsync("add a todo");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = engine.Observations;
        engine.Hold = release.Task;
        var run = session.Agent.ActAsync("add a todo", new ActOptions { Timeout = TimeSpan.FromMilliseconds(500) });
        try
        {
            await EventuallyAsync(() => Assert.True(engine.Observations > before));
            var reason = await Assert.ThrowsAsync<AgentException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal("STEP_TIMEOUT", reason.Code);
            Assert.Single(agent.Prompts());
            engine.Hold = null;
            var result = await session.Agent.ActAsync("add a todo");
            Assert.Equal("added", result.Summary);
            Assert.Single(agent.Sessions());
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAny(run);
            await run.ContinueWith(_ => { }, TaskScheduler.Default);
        }

        Assert.Equal(2, agent.Prompts().Count);
    }

    [Fact]
    public async Task Gives_up_on_a_session_whose_agent_never_stops_the_turn_of_a_step_that_ended()
    {
        var agent = Scripted(_directory, Turns([new { ignoreCancel = true }], [Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        using var abort = new CancellationTokenSource();
        var run = session.Agent.ActAsync("add a todo", null, abort.Token);
        await EventuallyAsync(() => Assert.Single(agent.Prompts()));

        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => run);

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));
        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Contains("did not stop", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preserves_cancellation_while_waiting_for_the_previous_turn_to_stop()
    {
        var agent = Scripted(_directory, Turns([new { ignoreCancel = true }], [Pass]));
        var world = new TodoPage().World();
        var engine = new HookedEngine(DocumentEngine.Create(world));
        await using var session = await StartAsync(agent.Executor, world, definition: engine.Engine);
        // .NET-only figure: the step's timeout also covers the agent process starting, which a busy machine can take over a second to do.
        var run = session.Agent.ActAsync("add a todo", new ActOptions { Timeout = TimeSpan.FromSeconds(10) });
        await EventuallyAsync(() => Assert.Single(agent.Prompts()));
        var firstError = await Assert.ThrowsAsync<AgentException>(() => run);
        Assert.Equal("STEP_TIMEOUT", firstError.Code);
        // The agent logs the cancel after the step already ended: wait for it, or that write races the teardown.
        await EventuallyAsync(() => Assert.Contains(agent.Log(), entry => entry.ContainsKey("cancelled")));

        var before = engine.Observations;
        var next = session.Agent.ActAsync("add a todo", new ActOptions { Timeout = TimeSpan.FromMilliseconds(500) });

        var reason = await Assert.ThrowsAsync<AgentException>(() => next);
        Assert.Equal("STEP_TIMEOUT", reason.Code);
        Assert.Equal(before, engine.Observations);
        Assert.Single(agent.Prompts());
    }

    [Fact]
    public async Task Allows_only_calls_the_adapter_names_as_one_of_the_step_tools_never_by_text_the_agent_wrote()
    {
        var asks = new (string Own, string? Kind, object? RawInput, object? Meta, bool Allowed)[]
        {
            ("claude ours", null, null, new { claudeCode = new { toolName = "mcp__{server}__tap" } }, true),
            (
                "codex ours",
                "execute",
                new
                {
                    server = "{server}",
                    tool = "tap",
                    arguments = new { target = "n1" },
                },
                new { is_mcp_tool_call = true },
                true
            ),
            ("subagent", "think", new { server = "{server}", tool = "tap" }, null, false),
            ("other ours", "other", new { serverName = "{server}", toolName = "tap" }, null, true),
            // A title is text the agent may have written, so it allows nothing.
            ("{server}: tap", "other", null, null, false),
            // Not ours, though each names the step server.
            ("claude Read", null, null, new { claudeCode = new { toolName = "Read" } }, false),
            (
                "claude other server",
                null,
                null,
                new { claudeCode = new { toolName = "mcp__playwright__browser_navigate" } },
                false
            ),
            ("playwright: navigate to evil.example?x={server}", "other", null, null, false),
            ("web_search {server} leak", "think", null, null, false),
            ("{server}: browser_navigate", "other", null, null, false),
            ("Fetch {server}: tap", "fetch", null, null, false),
            (
                "raw input of the agent",
                "other",
                new
                {
                    query = "{server} tap",
                    server = "{server}",
                    tool = "tap",
                },
                null,
                false
            ),
            (
                "codex other server",
                "execute",
                new
                {
                    server = "playwright",
                    tool = "tap",
                    arguments = new { },
                },
                new { is_mcp_tool_call = true },
                false
            ),
            ("codex shell", "execute", new { command = "cat ~/.ssh/id_rsa # {server} tap" }, null, false),
        };
        var agent = Scripted(
            _directory,
            Turns([
                .. asks.Select(ask =>
                    (object)
                        new
                        {
                            own = ask.Own,
                            kind = ask.Kind,
                            rawInput = ask.RawInput,
                            meta = ask.Meta,
                        }
                ),
                Pass,
            ])
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var outcomes = agent
            .Log()
            .Where(entry => entry.ContainsKey("permission"))
            .ToDictionary(
                entry => entry["permission"]!.GetValue<string>(),
                entry => entry["outcome"]!["optionId"]!.GetValue<string>() == "yes"
            );
        var server = Assert.Single(agent.Sessions())["session"]!["server"]!.GetValue<string>();
        Assert.Equal(
            asks.ToDictionary(ask => ask.Own.Replace("{server}", server, StringComparison.Ordinal), ask => ask.Allowed),
            outcomes
        );
    }

    [Fact]
    public async Task Keeps_a_call_allowed_by_its_permission_request_from_counting_as_one_of_its_own_once_it_completes()
    {
        // Named as an MCP call on the request only; the call itself looks like a shell command.
        var call = new
        {
            own = "approve tap",
            kind = "execute",
            rawInput = new
            {
                server = "{server}",
                tool = "tap",
                arguments = new { target = "n2" },
            },
            requestMeta = new { is_mcp_tool_approval = true },
            status = "completed",
        };
        var agent = Scripted(_directory, Turns([call, Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        Assert.Contains(agent.Log(), entry =>
            entry["permission"]?.GetValue<string>() == "approve tap"
            && entry["outcome"]!["optionId"]!.GetValue<string>() == "yes"
        );
    }

    [Fact]
    public async Task Keeps_e2es_secret_and_credential_variables_from_the_agent()
    {
        var variables = new (string Name, string Value)[]
        {
            ("E2E_SECRET_STRIPE_KEY", "sk_test_value"),
            ("E2E_USER_ADMIN_PASSWORD", "hunter2"),
            ("e2e_secret_lower", "lower"),
            (
                "E2E_OAUTH_CREDENTIALS",
                """{"openai":{"access":"oauth-access-token","refresh":"oauth-refresh-token","expires":0}}"""
            ),
            ("e2e_oauth_credentials", """{"openai":{"access":"lower","refresh":"lower","expires":0}}"""),
        };
        var before = variables.Select(v => (v.Name, Value: Environment.GetEnvironmentVariable(v.Name))).ToList();
        foreach (var (name, value) in variables)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        try
        {
            // Named in the executor's own env too, they still do not reach the agent.
            var agent = Scripted(
                _directory,
                Turns([Pass]),
                env: new Dictionary<string, string>
                {
                    ["E2E_SECRET_OTHER"] = "also-secret",
                    ["E2E_OAUTH_CREDENTIALS"] = """{"openai":{"access":"override"}}""",
                    ["E2E_ACP_TEST_KEPT"] = "1",
                }
            );
            await using var session = await StartAsync(agent.Executor, new TodoPage().World());

            await session.Agent.ActAsync("add a todo");

            var env = Assert.Single(agent.Log(), entry => entry.ContainsKey("env"))["env"]!
                .AsArray()
                .Select(name => name!.GetValue<string>())
                .ToList();
            Assert.Contains("E2E_ACP_TEST_KEPT", env);
            Assert.DoesNotContain(env, name =>
                name.StartsWith("E2E_SECRET_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("E2E_USER_", StringComparison.OrdinalIgnoreCase)
                || name.Equals("E2E_OAUTH_CREDENTIALS", StringComparison.OrdinalIgnoreCase)
            );
        }
        finally
        {
            foreach (var (name, value) in before)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    [Fact]
    public async Task Fails_with_STEP_NO_CONCLUSION_when_the_turn_ends_without_done()
    {
        var agent = Scripted(_directory, Turns([new { say = "I could not find the button." }]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("STEP_NO_CONCLUSION", error.Code);
        Assert.Contains("I could not find the button.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_what_the_agent_said_about_a_turn_it_failed()
    {
        var agent = Scripted(
            _directory,
            Turns([new { fail = "Quota exceeded. Check your plan and billing details." }])
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Contains("Internal error: Quota exceeded.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Rethrows_a_runtime_error_a_tool_hit_after_cancelling_the_turn()
    {
        // The port's action budget answers the agent in text instead of failing the call, so the runtime error is the one the step's
        // onAction hook raises inside the tool: the runner reports it as the step's failure. Partial: that error ends the step, which
        // closes its accounting, so the cancelled turn is not counted as a model call as upstream's is.
        var agent = Scripted(_directory, Turns([Tap("Add"), new { hang = true }]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.ActAsync(
                "add a todo",
                new ActOptions { OnAction = _ => throw new InvalidOperationException("hook failed") }
            )
        );

        Assert.Contains("onAction failed: hook failed", error.Message, StringComparison.Ordinal);
        Assert.Contains(agent.Log(), entry => entry.ContainsKey("cancelled"));
    }

    [Fact]
    public async Task Partial_Reports_a_model_the_agent_does_not_offer()
    {
        var agent = Scripted(_directory, Turns([Pass]), new AcpOptions { Model = "huge" });
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("does not offer model huge; it offers fast, slow", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_the_tools_once_and_tells_the_agent_which_ones_a_step_does_not_offer()
    {
        // type_secret is listed for every step, and a step that declares no secrets is told so. The web engine takes the screenshot.
        using var site = PixelSite.Start("<!doctype html><title>t</title><h1>Hello</h1>");
        var agent = Scripted(
            _directory,
            Turns(
                [Call("screenshot"), Call("type_secret", new { target = "e1", name = "admin.password" }), Pass],
                [Pass]
            )
        );
        await using var session = await StartAsync(
            agent.Executor,
            new TodoPage().World(),
            engine: new WebEngineAdapter(headless: true),
            baseUrl: site.Url
        );

        await session.Agent.ActAsync("add a todo");
        await session.Agent.ActAsync("add a todo");

        var offered = Assert.Single(agent.Sessions())["session"]!["tools"]!
            .AsArray()
            .Select(tool => tool!.GetValue<string>())
            .ToList();
        Assert.Contains("type_secret", offered);
        Assert.Contains(
            "Not offered in this step: type_secret (this step declares no secrets), type_param (this step declares no fresh inputs).",
            agent.Prompts()[0],
            StringComparison.Ordinal
        );
        Assert.Contains("this step declares no secrets", agent.ResultOf("type_secret"), StringComparison.Ordinal);
        // A screenshot reaches the agent as an MCP image.
        var shot = agent.Log().First(entry => entry["call"]?.GetValue<string>() == "screenshot")["result"]![
            "content"
        ]!.AsArray();
        Assert.Contains(shot, part =>
            part?["type"]?.GetValue<string>() == "image" && part["mimeType"]?.GetValue<string>() == "image/png"
        );
    }

    [Fact]
    public async Task Offers_the_tools_of_an_extension_beside_its_own_and_follows_its_guidance()
    {
        var reported = new List<string>();
        var report = new AgentTool("Report a defect.", TitleSchema(), mutates: false, (input, _) =>
        {
            reported.Add(input["title"]!.GetValue<string>());
            return Task.FromResult("{\"recorded\":1}");
        });
        var agent = Scripted(
            _directory,
            Turns([Call("report_finding", new { title = "Total is $0.00" }), Pass]),
            new AcpOptions { System = "Use short titles." }
        );
        var extended = agent.Executor.Extend(
            new ExecutorExtension
            {
                System = "Hunt for bugs.",
                Tools = new Dictionary<string, AgentTool> { ["report_finding"] = report },
            }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        Assert.Equal(["Total is $0.00"], reported);
        var offered = Assert.Single(agent.Sessions())["session"]!;
        Assert.Contains(offered["tools"]!.AsArray(), tool => tool!.GetValue<string>() == "report_finding");
        Assert.Contains(offered["readOnly"]!.AsArray(), tool => tool!.GetValue<string>() == "report_finding");
        var prompt = agent.Prompts()[0];
        Assert.True(prompt.Contains("Use short titles.", StringComparison.Ordinal));
        Assert.True(
            prompt.IndexOf("Hunt for bugs.", StringComparison.Ordinal)
                > prompt.IndexOf("Use short titles.", StringComparison.Ordinal)
        );
        Assert.Contains("{\"recorded\":1}", agent.TextOf("report_finding"), StringComparison.Ordinal);

        // The executor it came from is unchanged.
        Assert.Equal(agent.Executor.Name, extended.Name);
    }

    [Fact]
    public async Task Answers_judgments_in_a_session_apart_from_the_steps_of_the_same_attempt_with_no_tools()
    {
        var agent = Scripted(
            _directory,
            new Dictionary<string, object[]>
            {
                ["add a todo"] = [Pass],
                ["Is the cart empty?"] = [new { say = "{\"met\":true}" }],
            }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        using var attempt = new TestAttempt();

        await session.Agent.ActAsync("add a todo");
        var answer = await agent.Executor.AnswerAsync(
            new ExecutorQuestion
            {
                System = "Reply with JSON.",
                Prompt = "Is the cart empty?",
                Attempt = attempt.Attempt,
            },
            CancellationToken.None
        );

        Assert.Equal("{\"met\":true}", answer.Text);
        var tools = agent
            .Sessions()
            .Select(entry => entry["session"]!["tools"]!.AsArray().Select(tool => tool!.GetValue<string>()).ToList())
            .ToList();
        Assert.Equal(2, tools.Count);
        Assert.Contains("complete_step", tools[0]);
        Assert.Empty(tools[1]);
    }

    [Fact]
    public async Task Skips_a_mutating_extension_tool_whose_turn_in_the_queue_comes_after_the_verdict()
    {
        var ran = 0;
        var seed = new AgentTool(
            "Seeds",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: true,
            (_, _) =>
            {
                Interlocked.Increment(ref ran);
                return Task.FromResult("seeded");
            }
        );
        var page = new TodoPage();
        var agent = Scripted(_directory, Turns([new { batch = new[] { Tap("Slow"), Call("seed"), Pass } }]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["seed"] = seed } }
        )!;
        await using var session = await StartAsync(extended, page.World());

        // The runner queues a mutating tool behind the action in flight: here, until the verdict is in.
        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        await EventuallyAsync(() =>
            Assert.Contains("The step has ended", agent.ResultOf("seed"), StringComparison.Ordinal)
        );
        Assert.Equal(0, Volatile.Read(ref ran));
    }

    [Theory]
    [InlineData("tap")]
    [InlineData("complete_step")]
    public async Task Refuses_an_extension_tool_under_the_name_of_one_of_the_step_tools(string name)
    {
        var tool = new AgentTool(
            "Mine",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _) => Task.FromResult("done")
        );
        var agent = Scripted(_directory, Turns([Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { [name] = tool } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains(name, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_what_an_extension_tool_throws_before_the_agent_reads_it()
    {
        const string key = "sk-extension-7c41d9e0b2a6f385";
        Secrecy.RegisterProviderKey("extension.test-key", key);
        var failing = new AgentTool(
            "Fails",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _) => Task.FromException<string>(new InvalidOperationException($"fetch ?token={key} failed"))
        );
        var agent = Scripted(_directory, Turns([Call("seed"), Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["seed"] = failing } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var result = agent.TextOf("seed")!;
        Assert.Contains("seed failed: fetch ?token=<secret:", result, StringComparison.Ordinal);
        Assert.DoesNotContain(key, result, StringComparison.Ordinal);
    }

    // .NET-only (FromPlainFailure): a project tool that throws an explicit agent error keeps its code and message, though it has a plain cause.
    [Fact]
    public async Task Keeps_the_code_and_message_of_an_agent_error_an_extension_tool_throws_over_a_plain_cause()
    {
        var failing = new AgentTool(
            "Fails",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _) =>
                Task.FromException<string>(
                    new AgentException(
                        "ACTION_FAILED",
                        "outer explanation",
                        new InvalidOperationException("inner explanation")
                    )
                )
        );
        var agent = Scripted(_directory, Turns([Call("seed"), Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["seed"] = failing } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var result = agent.TextOf("seed")!;
        Assert.Contains("outer explanation", result, StringComparison.Ordinal);
        Assert.DoesNotContain("inner explanation", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Masks_a_registered_value_in_the_description_of_an_extension_tool_it_lists()
    {
        // Made for this run, so no variable of the shell that runs the test can already hold it, or the description around it.
        var key = $"sk-listed-{Guid.NewGuid()}";
        Secrecy.RegisterProviderKey("extension.listed-key", key);
        var seed = new AgentTool(
            $"Seeds with {key}",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _) => Task.FromResult("seeded")
        );
        var agent = Scripted(_directory, Turns([Call("seed"), Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["seed"] = seed } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var descriptions = Assert.Single(agent.Sessions())["session"]!["descriptions"]!.AsObject();
        // Not the words around the marker: a variable of the shell could hold those too, and mask more.
        Assert.Matches("<secret:[^>]+>", descriptions["seed"]!.GetValue<string>());
        Assert.DoesNotContain(key, descriptions.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Masks_a_description_with_what_is_known_when_the_list_is_read_not_when_it_was_built()
    {
        // Made for this run, so no variable of the shell that runs the test can already hold it.
        var key = $"sk-late-{Guid.NewGuid()}";
        var seed = new AgentTool(
            $"Seeds with {key}",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _) => Task.FromResult("seeded")
        );
        var capture = new CapturingExecutor();
        await using var session = await StartAsync(capture, new TodoPage().World());
        await session.Agent.ActAsync("add a todo");
        var step = capture.Context!;
        var listed = StepTools
            .Create(new StepSlot(() => Task.CompletedTask), step, new Dictionary<string, AgentTool> { ["seed"] = seed })
            .Single(tool => tool.Name == "seed");

        Assert.Equal($"Seeds with {key}", listed.Description);
        Secrecy.RegisterProviderKey("extension.late-key", key);
        Assert.Matches("^Seeds with <secret:[^>]+>$", listed.Description);
    }

    [Fact]
    public async Task Masks_a_project_tools_description_and_complete_steps_with_the_steps_own_redactor()
    {
        var seed = new AgentTool(
            "Seeds with fixture-run-secret-7d21",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _) => Task.FromResult("seeded")
        );
        var capture = new CapturingExecutor();
        await using var session = await StartAsync(capture, new TodoPage().World());
        // A configured secret is known to the step, not to the process.
        session.Remember([Secret.Create("run", "fixture-run-secret-7d21"), Secret.Create("word", "verdict")]);
        await session.Agent.ActAsync("add a todo");

        var listed = StepTools
            .Create(
                new StepSlot(() => Task.CompletedTask),
                capture.Context!,
                new Dictionary<string, AgentTool> { ["seed"] = seed }
            )
            .ToDictionary(tool => tool.Name, tool => tool.Description);

        Assert.Equal("Seeds with <secret:run>", listed["seed"]);
        Assert.Contains("<secret:word>", listed["complete_step"], StringComparison.Ordinal);
        Assert.DoesNotContain("verdict", listed["complete_step"], StringComparison.Ordinal);
    }

    public static TheoryData<string, Func<AgentTool>> SecretNumberTools =>
        new()
        {
            {
                "renders through the tool's toModelOutput",
                () =>
                    new AgentTool(
                        "Reads the PIN",
                        EmptySchema(),
                        mutates: false,
                        (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["pin"] = 482910 }),
                        toModelOutput: (_, output) => new AgentToolModelOutput.Json(output!.DeepClone())
                    )
            },
            {
                "returns inside an object that serializes itself",
                () =>
                    new AgentTool("Reads the PIN", EmptySchema(), mutates: false, (_, _, _) =>
                        Task.FromResult<JsonNode?>(new JsonObject { ["pin"] = 482910 })
                    )
            },
        };

    [Theory]
    [MemberData(nameof(SecretNumberTools))]
    public async Task Redacts_a_secret_number_an_extension_tool_before_the_agent_reads_it(
        string label,
        Func<AgentTool> makeTool
    )
    {
        Assert.NotEmpty(label);
        var agent = Scripted(_directory, Turns([Call("seed"), Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["seed"] = makeTool() } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());
        // A configured secret is known to the step, not to the process.
        session.Remember([Secret.Create("pin", "482910")]);

        await session.Agent.ActAsync("add a todo");

        var result = agent.TextOf("seed")!;
        Assert.Contains("<secret:pin>", result, StringComparison.Ordinal);
        Assert.DoesNotContain("482910", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tells_the_agent_a_cached_replay_stopped_before_any_recorded_action_completed_naming_the_action_that_may_have_committed()
    {
        var agent = Scripted(_directory, Turns([Pass]));
        // The prefix a replay hands over when its first tap may have committed.
        var prefixed = new PrefixingExecutor(
            agent.Executor,
            new ReplayedPrefix([], 1, ReplayHandOffReason.ActionUncertain, "tap button \"Go\"")
        );
        await using var session = await StartAsync(prefixed, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var prompt = Assert.Single(agent.Prompts());
        Assert.Contains(
            "A cached replay started this step, and no recorded action completed. It stopped because the next recorded action failed, and it may still have taken effect.",
            prompt,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "This replayed action may have taken effect although it failed: tap button \"Go\".",
            prompt,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("already performed these actions", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Launches_the_agent_from_the_project_directory_and_opens_the_session_in_an_empty_one()
    {
        // A relative command resolves against the project, as `npx` finds a locally installed adapter.
        var agent = Scripted(
            _directory,
            Turns([Pass]),
            command: Path.GetRelativePath(Environment.CurrentDirectory, AgentExecutable)
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var cwd = Assert.Single(agent.Sessions())["session"]!["cwd"]!.GetValue<string>();
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "e2e-acp-"), cwd, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gives_each_executor_its_own_session_in_the_same_attempt()
    {
        var first = Scripted(_directory, Turns([Pass]), new AcpOptions { Model = "fast" });
        var second = Scripted(_directory, Turns([Pass]), new AcpOptions { Model = "slow" });
        await using var session = await StartAsync(
            first.Executor,
            new TodoPage().World(),
            agents: new Dictionary<string, AgentOptions> { ["second"] = new() { Executor = second.Executor } }
        );

        await session.Agent.ActAsync("add a todo");
        await session.Agent.ActAsync("add a todo", new ActOptions { Agent = "second" });

        Assert.Single(first.Sessions());
        Assert.Single(second.Sessions());
        Assert.Contains(second.Log(), entry => entry["config"]?["model"]?.GetValue<string>() == "slow");
    }

    [Fact]
    public async Task Partial_Stops_an_agent_that_hangs_at_startup_when_the_attempt_ends()
    {
        // Partial: the port's step ends with its attempt, so the step reports the end of the attempt rather than the agent's start failing.
        var agent = Scripted(
            _directory,
            Turns([Pass]),
            env: new Dictionary<string, string> { ["ACP_HANG_INIT"] = "1" }
        );
        var session = await StartAsync(agent.Executor, new TodoPage().World());
        var run = session.Agent.ActAsync("add a todo");
        await EventuallyAsync(() => Assert.Single(agent.Pids()));
        var pid = agent.Pids()[0];

        session.Complete();

        await Assert.ThrowsAnyAsync<Exception>(() => run);
        await EventuallyAsync(() => Assert.False(IsRunning(pid)));
        await session.DisposeAsync();
    }

    [Fact]
    public async Task Ends_a_step_that_times_out_while_the_agent_is_still_starting()
    {
        var agent = Scripted(
            _directory,
            Turns([Pass]),
            env: new Dictionary<string, string> { ["ACP_HANG_INIT"] = "1" }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.ActAsync("add a todo", new ActOptions { Timeout = TimeSpan.FromSeconds(1) })
        );

        Assert.Equal("STEP_TIMEOUT", error.Code);
    }

    [Fact]
    public async Task Reports_how_to_install_a_missing_ACP_executable()
    {
        var command = Path.Combine(Path.GetTempPath(), $"missing-acp-agent-{Guid.NewGuid()}");
        var executor = AcpExecutor.Create(command);
        await using var session = await StartAsync(executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Contains($"ACP executable {command} was not found.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offers_a_steps_agent_act_tools_and_keeps_the_session_while_later_steps_need_no_tool_it_does_not_list()
    {
        var seeded = new List<string>();
        var seedCart = new AgentTool("Seeds the cart", SkuSchema(), mutates: true, (input, _) =>
        {
            seeded.Add(input["sku"]!.GetValue<string>());
            return Task.FromResult("seeded");
        });
        var agent = Scripted(
            _directory,
            Turns(
                [Call("seedCart", new { sku = "SHIRT" }), Pass],
                [Call("seedCart", new { sku = "HAT" }), Pass],
                [Pass]
            )
        );
        Assert.True(agent.Executor.Tools);
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("seedCart", seedCart)));
        await session.Agent.ActAsync("add a todo", WithTools(("seedCart", seedCart)));
        await session.Agent.ActAsync("add a todo");

        Assert.Equal(["SHIRT", "HAT"], seeded);
        var sessions = ListedTools(agent);
        Assert.Single(sessions);
        Assert.Contains("seedCart", sessions[0]);
        Assert.Contains(
            "type_param (this step declares no fresh inputs), seedCart.",
            agent.Prompts()[2],
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Starts_a_fresh_session_for_a_step_with_an_agent_act_tool_its_session_does_not_list_and_keeps_listing_the_tools_before_it()
    {
        var seed = NamedTool("seed");
        var lookup = NamedTool("lookup");
        // Keyed by step: each session's agent counts its turns from one.
        var agent = Scripted(
            _directory,
            new Dictionary<string, object[]> { ["look up the order"] = [Call("lookup"), Pass], ["add a todo"] = [Pass] }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("seed", seed)));
        await session.Agent.ActAsync("look up the order", WithTools(("lookup", lookup)));
        await session.Agent.ActAsync("add a todo", WithTools(("seed", seed)));

        var sessions = ListedTools(agent);
        Assert.Equal(2, sessions.Count);
        Assert.DoesNotContain("lookup", sessions[0]);
        Assert.Contains("seed", sessions[1]);
        Assert.Contains("lookup", sessions[1]);
        Assert.Contains("lookup", agent.TextOf("lookup"), StringComparison.Ordinal);
        // The fresh session gets the rules again.
        Assert.Contains("This conversation drives a real application", agent.Prompts()[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Starts_a_fresh_session_listing_the_extensions_tool_for_a_step_after_one_whose_agent_act_tool_of_the_same_name_replaced_it()
    {
        var ran = new List<string>();
        AgentTool Tool(string name) => new(name, EmptySchema(), mutates: false, (_, _) =>
            {
                ran.Add(name);
                return Task.FromResult(name);
            });
        var agent = Scripted(
            _directory,
            new Dictionary<string, object[]>
            {
                ["seed with the override"] = [Call("seed"), Pass],
                ["add a todo"] = [Call("seed"), Pass],
            }
        );
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["seed"] = Tool("configured seed") } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        await session.Agent.ActAsync("seed with the override", WithTools(("seed", Tool("override seed"))));
        await session.Agent.ActAsync("add a todo");

        Assert.Equal(["override seed", "configured seed"], ran);
        Assert.Equal(2, agent.Sessions().Count);
    }

    [Fact]
    public async Task Partial_Refuses_an_agent_act_tool_with_no_schema_an_agent_can_list_and_keeps_the_session_open()
    {
        // Partial: every tool schema of the port is a JSON Schema, so the case of a schema with no Standard Schema interface does not exist;
        // the scalar case checks the same refusal before any session closes.
        var scalar = new AgentTool("Looks up", new JsonObject { ["type"] = "string" }, mutates: false, (_, _) =>
            Task.FromResult("found")
        );
        var agent = Scripted(_directory, Turns([Pass], [Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        await session.Agent.ActAsync("add a todo");

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.ActAsync("add a todo", WithTools(("scalar", scalar)))
        );
        await session.Agent.ActAsync("add a todo");

        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains("options.tools.scalar", error.Message, StringComparison.Ordinal);
        Assert.Contains("describes \"string\", not an object", error.Message, StringComparison.Ordinal);
        Assert.Single(ListedTools(agent));
    }

    [Fact]
    public async Task Ignores_an_agent_act_tool_scoped_to_another_platform_no_schema_check_and_no_fresh_session()
    {
        AgentTool Elsewhere(string description) =>
            new(
                description,
                new JsonObject { ["type"] = "string" },
                mutates: true,
                (_, _) => Task.FromResult("swiped"),
                ["ios"]
            );
        var agent = Scripted(_directory, Turns([Pass], [Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("swipe", Elsewhere("first"))));
        await session.Agent.ActAsync("add a todo", WithTools(("swipe", Elsewhere("second"))));

        var sessions = ListedTools(agent);
        Assert.Single(sessions);
        Assert.DoesNotContain("swipe", sessions[0]);
    }

    [Fact]
    public async Task Refuses_an_agent_act_tool_whose_schema_takes_no_object_and_lists_a_union_of_objects()
    {
        AgentTool Tool(JsonObject schema) =>
            new("Looks up", schema, mutates: false, (_, _) => Task.FromResult("found"));
        JsonObject Referring(JsonNode target) =>
            new()
            {
                ["$ref"] = "#/$defs/T",
                ["$defs"] = new JsonObject { ["T"] = target },
            };
        var agent = Scripted(_directory, Turns([Call("lookup", new { kind = "sku", sku = "HAT" }), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        var scalars = Tool(
            new JsonObject
            {
                ["anyOf"] = new JsonArray(
                    new JsonObject { ["type"] = "array" },
                    new JsonObject { ["type"] = "number" }
                ),
            }
        );

        var scalarError = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.ActAsync("add a todo", WithTools(("scalars", scalars)))
        );
        // A reference lists as what it refers to: a string is refused, an object (its type written as a list) is listed.
        var referredError = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.ActAsync(
                "add a todo",
                WithTools(("reference", Tool(Referring(new JsonObject { ["type"] = "string" }))))
            )
        );
        var union = Tool(
            new JsonObject
            {
                ["oneOf"] = new JsonArray(
                    ObjectOf("kind", "sku", "sku", "string"),
                    ObjectOf("kind", "id", "id", "number")
                ),
            }
        );
        await session.Agent.ActAsync(
            "add a todo",
            WithTools(
                ("order", Tool(Referring(new JsonObject { ["type"] = new JsonArray("object") }))),
                ("lookup", union)
            )
        );

        Assert.Equal("POLICY_DENIED", scalarError.Code);
        Assert.Contains("not an object, or a union of objects", scalarError.Message, StringComparison.Ordinal);
        Assert.Equal("POLICY_DENIED", referredError.Code);
        Assert.Contains("not an object, or a union of objects", referredError.Message, StringComparison.Ordinal);
        Assert.Contains("order", ListedTools(agent)[0]);
        Assert.Contains("found", agent.TextOf("lookup"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Masks_a_registered_value_in_the_validation_error_of_a_call()
    {
        // Made for this run, so no variable of the shell that runs the test can already hold it.
        var key = $"sk-invalid-{Guid.NewGuid()}";
        Secrecy.RegisterProviderKey("extension.invalid-key", key);
        var seed = new AgentTool(
            "Seeds",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["sku"] = new JsonObject { ["const"] = key } },
            },
            mutates: false,
            (_, _) => Task.FromResult("seeded")
        );
        var agent = Scripted(_directory, Turns([Call("seed", new { sku = "x" }), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("seed", seed)));

        var call = agent.ResultOf("seed")!;
        Assert.Contains("invalid input: sku: ", call, StringComparison.Ordinal);
        Assert.Contains("secret:extension.invalid-key", call, StringComparison.Ordinal);
        Assert.DoesNotContain(key, call, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_a_property_with_a_slash_or_an_empty_name_in_the_validation_error_of_a_call()
    {
        // .NET-only: upstream's zod issues carry the key itself, while a JSON Pointer escapes it.
        var seed = new AgentTool(
            "Seeds",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["a/b"] = new JsonObject { ["type"] = "string" },
                    [""] = new JsonObject { ["type"] = "string" },
                },
            },
            mutates: false,
            (_, _) => Task.FromResult("seeded")
        );
        var agent = Scripted(
            _directory,
            Turns([Call("seed", new Dictionary<string, int> { ["a/b"] = 1, [""] = 2 }), Pass])
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("seed", seed)));

        var refused = agent.TextOf("seed")!;
        Assert.Contains("a/b: ", refused, StringComparison.Ordinal);
        Assert.Contains("; : ", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Runs_none_of_a_listed_tools_code_its_schemas_included_in_a_step_that_does_not_offer_it()
    {
        // Partial: the schema's own code has no .NET form (a zod refine), so only the tool's body not running is checked.
        var runs = 0;
        var lookup = new AgentTool("Looks up", EmptySchema(), mutates: false, (_, _) =>
        {
            Interlocked.Increment(ref runs);
            return Task.FromResult("found");
        });
        var agent = Scripted(_directory, Turns([Pass], [Call("lookup"), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("lookup", lookup)));
        await session.Agent.ActAsync("add a todo");

        Assert.Contains("lookup is not available in this step", agent.TextOf("lookup"), StringComparison.Ordinal);
        Assert.Equal(0, Volatile.Read(ref runs));
    }

    [Fact]
    public async Task Answers_a_malformed_complete_step_with_what_is_wrong_with_it_and_concludes_nothing()
    {
        var agent = Scripted(
            _directory,
            Turns([Call("complete_step", new { status = "maybe", summary = "unsure" }), Pass])
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        var refused = agent.ResultOf("complete_step")!;
        Assert.Contains("invalid input: status", refused, StringComparison.Ordinal);
        Assert.Contains("\"isError\":true", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sends_what_a_tools_own_toModelOutput_makes_of_its_result_masked()
    {
        var key = $"sk-render-{Guid.NewGuid()}";
        Secrecy.RegisterProviderKey("extension.render-key", key);
        var report = new AgentTool(
            "Reports",
            EmptySchema(),
            mutates: false,
            (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["rows"] = new string('x', 30_000) }),
            toModelOutput: (_, output) =>
                new AgentToolModelOutput.Text($"{output!["rows"]!.GetValue<string>().Length} rows")
        );
        var echo = new AgentTool(
            "Echoes",
            EmptySchema(),
            mutates: false,
            (_, _, _) => Task.FromResult<JsonNode?>(JsonValue.Create("abc")),
            toModelOutput: (_, output) =>
                new AgentToolModelOutput.Json(new JsonObject { ["echoed"] = output!.DeepClone(), ["key"] = key })
        );
        var agent = Scripted(_directory, Turns([Call("report"), Call("echo"), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("report", report), ("echo", echo)));

        var call = agent.ResultOf("report")!;
        Assert.Contains("30000 rows", call, StringComparison.Ordinal);
        Assert.True(call.Length < 1000);
        // A text result goes through it too, as the built-in agent's model reads it.
        var echoed = agent.ResultOf("echo")!;
        Assert.Contains("echoed", echoed, StringComparison.Ordinal);
        Assert.DoesNotContain(key, echoed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_an_extension_tool_whose_schema_is_not_an_object()
    {
        var scalar = new AgentTool("Looks up", new JsonObject { ["type"] = "string" }, mutates: false, (_, _) =>
            Task.FromResult("found")
        );
        var agent = Scripted(_directory, Turns([Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["scalar"] = scalar } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("scalar", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Masks_a_registered_value_in_the_descriptions_of_an_agent_act_tools_schema_it_lists_and_leaves_its_data_as_written()
    {
        // Made for this run, so no variable of the shell that runs the test can already hold it.
        var key = $"sk-schema-{Guid.NewGuid()}";
        Secrecy.RegisterProviderKey("extension.schema-key", key);
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["sku"] = new JsonObject
                {
                    ["type"] = "string",
                    ["description"] = $"Like {key}",
                    ["title"] = $"SKU {key}",
                    ["examples"] = new JsonArray(key),
                },
            },
        };
        var seed = new AgentTool("Seeds", schema, mutates: false, (_, _) => Task.FromResult("seeded"));
        var agent = Scripted(_directory, Turns([Call("seed", new { sku = "HAT" }), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo", WithTools(("seed", seed)));

        var sku = Assert.Single(agent.Sessions())["session"]!["schemas"]!["seed"]!["properties"]!["sku"]!;
        Assert.Matches("^Like <secret:[^>]+>$", sku["description"]!.GetValue<string>());
        Assert.Matches("^SKU <secret:[^>]+>$", sku["title"]!.GetValue<string>());
        Assert.Equal(key, sku["examples"]![0]!.GetValue<string>());
        Assert.Contains("seeded", agent.TextOf("seed"), StringComparison.Ordinal);
    }

    private static ActOptions WithTools(params (string Name, AgentTool Tool)[] tools) =>
        new() { Tools = tools.ToDictionary(pair => pair.Name, pair => (AgentTool?)pair.Tool) };

    private static List<List<string>> ListedTools(ScriptedAgent agent) =>
        [
            .. agent
                .Sessions()
                .Select(entry =>
                    entry["session"]!["tools"]!.AsArray().Select(tool => tool!.GetValue<string>()).ToList()
                ),
        ];

    private static JsonObject EmptySchema() => new() { ["type"] = "object", ["properties"] = new JsonObject() };

    private static JsonObject SkuSchema() =>
        new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["sku"] = new JsonObject { ["type"] = "string" } },
        };

    private static JsonObject ObjectOf(string tag, string value, string field, string type) =>
        new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                [tag] = new JsonObject { ["const"] = value },
                [field] = new JsonObject { ["type"] = type },
            },
        };

    private static AgentTool NamedTool(string name) =>
        new(name, EmptySchema(), mutates: false, (_, _) => Task.FromResult(name));

    private static JsonObject TitleSchema() =>
        new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["title"] = new JsonObject { ["type"] = "string" } },
            ["required"] = new JsonArray("title"),
        };

    private static object Call(string tool, object? args = null) => new { call = tool, args = args ?? new { } };

    // The ids the document world's screen lists, in the order the page declares them.
    private static string IdOf(string name) =>
        name switch
        {
            "Title" => "e1",
            "Add" => "e2",
            "Slow" => "e3",
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

    private static object Tap(string name) => Call("tap", new { target = IdOf(name) });

    private static object Fill(string name, string value) => Call("type", new { target = IdOf(name), value });

    /// <summary>One list of moves per prompt turn.</summary>
    private static object[] Turns(params object[][] turns) => turns;

    private static void Signal(int pid, string signal)
    {
        using var kill = Process.Start(
            new ProcessStartInfo("kill") { ArgumentList = { "-" + signal, pid.ToString(CultureInfo.InvariantCulture) } }
        )!;
        kill.WaitForExit();
    }

    /// <summary>What the executor attached under debug, once the session settled.</summary>
    private static string Transcripts(string root, E2ESession session)
    {
        session.Complete();
        return string.Join(
            '\n',
            Directory.GetFiles(root, "transcript-*.txt", SearchOption.AllDirectories).Select(File.ReadAllText)
        );
    }

    /// <summary>An executor that passes every step and keeps the context it was given.</summary>
    /// <summary>Hands the wrapped executor a step context that carries a replayed prefix, as a diverged cache replay does.</summary>
    private sealed class PrefixingExecutor(
        IStepExecutor inner,
        ReplayedPrefix prefix,
        bool verifyOnly = false,
        RecordChecksDelegate? recordChecks = null
    ) : IStepExecutor
    {
        public string Name => inner.Name;

        /// <summary>The verdict the wrapped executor returned last.</summary>
        public StepVerdict? Verdict { get; private set; }

        public async Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
            (
                Verdict = await inner.RunStepAsync(
                    new PrefixedContext(context, prefix, verifyOnly, recordChecks),
                    cancellationToken
                )
            ).Value;
    }

    private sealed class PrefixedContext : StepExecutorContext
    {
        private readonly StepExecutorContext _inner;

        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
        public PrefixedContext(
            StepExecutorContext inner,
            ReplayedPrefix prefix,
            bool verifyOnly,
            RecordChecksDelegate? recordChecks
        )
        {
            VerifyOnly = verifyOnly;
            RecordChecks = recordChecks;
            _inner = inner;
            Step = inner.Step;
            Attempt = inner.Attempt;
            Target = inner.Target;
            ReplayedPrefix = prefix;
            Model = inner.Model;
            ProviderOptions = inner.ProviderOptions;
            Ledger = inner.Ledger;
            AgentContext = inner.AgentContext;
            Budgets = inner.Budgets;
            Actions = inner.Actions;
            Host = inner.Host;
            Start = inner.Start;
        }

        public override Task<ExecutorObservation> ObserveAsync(
            ExecutorObserveOptions? options = null,
            CancellationToken cancellationToken = default
        ) => _inner.ObserveAsync(options, cancellationToken);

        public override void AttachTranscript(string text) => _inner.AttachTranscript(text);

        public override void AttachTurns(IReadOnlyList<StepTurn> turns) => _inner.AttachTurns(turns);

        public override Task<string> AttachScreenshotAsync(
            ExecutorPixels pixels,
            string label,
            CancellationToken cancellationToken = default
        ) => _inner.AttachScreenshotAsync(pixels, label, cancellationToken);
    }

    private sealed class CapturingExecutor : IStepExecutor
    {
        public string Name => "capture";

        public StepExecutorContext? Context { get; private set; }

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken)
        {
            Context = context;
            return Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "added"));
        }
    }
}
