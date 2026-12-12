// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>
/// Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('context.create() inside a test'): a second context of the test's target, on a
/// fresh handle of its engine. Its steps are in the test's record under its name, its video among the test's artifacts, and it closes with the test or through
/// its own <c>CloseAsync()</c>. Not ported yet: the made context's video among the test's artifacts (the fake engine declares no video), and 'closes every context a test made, whether the test closed it or not' (the fake engine counts no handle closes). Partial: the saved sessions the made context starts from (<c>session</c> and <c>sessions</c>, whose setup tests an in-memory run
/// does not schedule), a context a `beforeEach` hook makes (an in-memory hook reads no fixture of the attempt), the counter the fake engine's scene keeps per handle, the agent's replay cache keyed by the context, and the unknown-option refusal a C#
/// record cannot make are not ported yet.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ContextCreateInsideATestTests(ContextCreateInsideATestTests.TheRun run)
    : IClassFixture<ContextCreateInsideATestTests.TheRun>
{
    private static (string Name, string Target, string Own)? _facts;
    private static string? _after;
    private static Dictionary<string, string>? _refused;

    private static readonly TimeSpan OpeningDelay = TimeSpan.FromMilliseconds(300);

    private static Context ContextOf(E2ESession session) => session.Context.Context!;

    private static async Task<string> Refusal(Func<Task> making)
    {
        try
        {
            await making();
        }
        catch (E2EException cause)
        {
            return cause.Code + ": " + cause.Message;
        }

        return "made";
    }

    private static IReadOnlyList<InMemoryTest> Suite() => [new InMemoryTest("two users drive the app", async session =>
            {
                var context = ContextOf(session);
                var reviewer = await context.CreateAsync(new ContextOptions { Name = "reviewer" });
                _facts = (reviewer.Name, reviewer.Target, context.Name);
                await session.App.OpenAsync();
                await reviewer.App.OpenAsync("/review");
                await session.Screen.GetByRole("button", "Submit").TapAsync();
                await reviewer.Screen.GetByRole("button", "Submit").TapAsync();
                await reviewer.Screen.GetByRole("button", "Submit").TapAsync();
            }), new InMemoryTest("closes a context early and names another like it", async session =>
            {
                await session.App.OpenAsync();
                var guest = await ContextOf(session).CreateAsync(new ContextOptions { Name = "guest" });
                await guest.App.OpenAsync("/first");
                await guest.CloseAsync();
                await guest.CloseAsync();
                var after = await Refusal(() => guest.App.OpenAsync("/after-close"));
                var again = await ContextOf(session).CreateAsync(new ContextOptions { Name = "guest" });
                await again.App.OpenAsync("/second");
                _after = after;
            }), new InMemoryTest("makes a sibling from a made context", async session =>
            {
                await session.App.OpenAsync();
                var second = await ContextOf(session).CreateAsync(new ContextOptions { Name = "second" });
                var third = await second.CreateAsync(new ContextOptions { Name = "third" });
                await third.App.OpenAsync("/third");
                await second.App.OpenAsync("/second");
            }), new InMemoryTest("refuses what create() cannot make", async session =>
            {
                await session.App.OpenAsync();
                var context = ContextOf(session);
                var open = await context.CreateAsync(new ContextOptions { Name = "open" });
                Task<Context> Make(string? name) => context.CreateAsync(new ContextOptions { Name = name });
                _refused = new Dictionary<string, string>
                {
                    ["none"] = await Refusal(() => context.CreateAsync(null!)),
                    ["unnamed"] = await Refusal(() => Make(null)),
                    ["blank"] = await Refusal(() => Make("")),
                    ["path"] = await Refusal(() => Make("../up")),
                    ["own"] = await Refusal(() => Make("default")),
                    ["ownCase"] = await Refusal(() => Make("Default")),
                    ["launch"] = await Refusal(() => Make("launch-1")),
                    ["twice"] = await Refusal(() => Make("open")),
                    ["otherCase"] = await Refusal(() => Make("OPEN")),
                    ["launchCase"] = await Refusal(() => Make("Launch-2")),
                    ["video"] = await Refusal(() => Make("Video")),
                    ["part"] = await Refusal(() => Make("guest-part2")),
                    ["unlisted"] = await Refusal(() =>
                        context.CreateAsync(new ContextOptions { Name = "other", Session = "stranger" })
                    ),
                    ["closeOwn"] = await Refusal(() => context.CloseAsync()),
                    ["fromMade"] = await Refusal(() => open.CreateAsync(new ContextOptions { Name = "open" })),
                };
            }), new InMemoryTest("fails on the made context", async session =>
            {
                await session.App.OpenAsync();
                var reviewer = await ContextOf(session).CreateAsync(new ContextOptions { Name = "reviewer" });
                await reviewer.App.OpenAsync();
                await reviewer.Screen.GetByRole("button", "Never there").TapAsync();
            }), new InMemoryTest("never awaits the context it makes", async session =>
            {
                await session.App.OpenAsync();
                _ = ContextOf(session).CreateAsync(new ContextOptions { Name = "late" });
            })];

    private R.ReportAttempt AttemptOf(string title) => RunProject.ResultByTitle(run.Outcome, title).Attempts[0];

    [Fact]
    public void Partial_Records_the_made_contexts_steps_in_the_tests_record_under_its_name_and_in_the_order_they_began()
    {
        var attempt = AttemptOf("two users drive the app");

        Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
        Assert.Equal(
            [
                (null, "app.open", R.StepStatus.Passed),
                ("reviewer", "app.open", R.StepStatus.Passed),
                (null, "locator.tap", R.StepStatus.Passed),
                ("reviewer", "locator.tap", R.StepStatus.Passed),
                ("reviewer", "locator.tap", R.StepStatus.Passed),
            ],
            attempt.Steps.Select(step => ((string?)step.Actor, step.Api, step.Status))
        );
        Assert.Equal([0, 1, 2, 3, 4], attempt.Steps.Select(step => step.Index));
    }

    [Fact]
    public void Names_the_made_context_on_the_tests_target_beside_the_default_one()
    {
        Assert.Equal(("reviewer", "web", "default"), _facts);
    }

    [Fact]
    public void Partial_Closes_a_context_early_once_and_frees_its_name()
    {
        var attempt = AttemptOf("closes a context early and names another like it");

        Assert.Equal(R.AttemptStatus.Passed, attempt.Status);
        Assert.Matches("^CANCELLED: .*context \"guest\" is closed", _after);
        Assert.Equal(
            // Upstream also records the `/after-close` step, as cancelled: the port's closed session refuses the call before it starts a step.
            [("/first", R.StepStatus.Passed), ("/second", R.StepStatus.Passed)],
            attempt.Steps.Where(step => step.Actor == "guest").Select(step => (step.Label, step.Status))
        );
    }

    [Fact]
    public void Opens_each_handle_under_an_attempt_id_the_tests_own_its_attempts_a_made_contexts_one_of_its_own()
    {
        var attempt = AttemptOf("two users drive the app");
        var ids = run.Engine.AttemptIds;

        Assert.All(ids, id => Assert.NotEmpty(id));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains(attempt.Id, ids);
    }

    [Fact]
    public void Makes_a_sibling_of_the_test_from_a_made_context()
    {
        var attempt = AttemptOf("makes a sibling from a made context");

        Assert.Equal(R.AttemptStatus.Passed, attempt.Status);
        Assert.Equal(
            [((string?)null, "/"), ("third", "/third"), ("second", "/second")],
            attempt.Steps.Select(step => (step.Actor, step.Label))
        );
    }

    [Fact]
    public void Partial_Refuses_a_bad_name_a_name_taken_a_session_the_test_does_not_list_and_closing_the_default_context()
    {
        Assert.Equal(R.AttemptStatus.Passed, AttemptOf("refuses what create() cannot make").Status);
        var refused = _refused!;

        Assert.Matches(@"^INVALID_ARGUMENT: context\.create\(\) takes \{ name \}", refused["none"]);
        foreach (var key in new[] { "unnamed", "blank", "path" })
        {
            Assert.Matches(@"^INVALID_ARGUMENT: context\.create\(\) needs a name", refused[key]);
        }

        Assert.Matches("^INVALID_ARGUMENT: .*\"default\": that is the test's own", refused["own"]);
        Assert.Matches("^INVALID_ARGUMENT: .*\"Default\": that is the test's own", refused["ownCase"]);
        Assert.Matches("^INVALID_ARGUMENT: .*\"launch-1\"", refused["launch"]);
        Assert.Matches("^INVALID_ARGUMENT: .*already made a context named \"open\"", refused["twice"]);

        // Two names that differ only in case would share a video file and a screenshot name.
        Assert.Matches(
            "^INVALID_ARGUMENT: .*already made a context named \"OPEN\".*case does not tell two names apart",
            refused["otherCase"]
        );
        Assert.Matches(
            @"^INVALID_ARGUMENT: .*""Launch-2"": a session opened with launch\(\) is called that",
            refused["launchCase"]
        );
        Assert.Matches("^INVALID_ARGUMENT: .*\"Video\": the test's own video is called that", refused["video"]);

        // A later part of a video is `<key>~part<n>`, which no name can be.
        Assert.Equal("made", refused["part"]);
        Assert.Matches("^INVALID_ARGUMENT: .*already made a context named \"open\"", refused["fromMade"]);
        Assert.Matches(
            "(?s)^INVALID_CONFIG: .*session: \"stranger\".*does not list.*add \\[E2ESessions\\(\"stranger\"\\)\\] to the test",
            refused["unlisted"]
        );
        Assert.Matches(
            @"^INVALID_ARGUMENT: context\.close\(\) closes a context that context\.create\(\) made",
            refused["closeOwn"]
        );
    }

    [Fact]
    public void Fails_the_test_with_the_made_contexts_failure_under_its_name()
    {
        var attempt = AttemptOf("fails on the made context");

        Assert.Equal(R.AttemptStatus.Failed, attempt.Status);
        var last = attempt.Steps[^1];
        Assert.Equal(("reviewer", "locator.tap", R.StepStatus.Failed), (last.Actor, last.Api, last.Status));
    }

    [Fact]
    public void Fails_a_test_that_never_awaited_create_and_leaves_nothing_open()
    {
        var attempt = AttemptOf("never awaits the context it makes");

        Assert.Equal(R.AttemptStatus.Failed, attempt.Status);
        Assert.Equal("STEP_NOT_AWAITED", attempt.Error?.Code);
        Assert.Contains("context.CreateAsync()", attempt.Error!.Message, StringComparison.Ordinal);
    }

    /// <summary>The run of the suite, once for the class (upstream's <c>beforeAll</c>).</summary>
    public sealed class TheRun : IAsyncLifetime
    {
        private FixtureProject _project = null!;

        internal FakeScreensEngine Engine { get; private set; } = null!;

        internal RunOutcome Outcome { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            Engine = new FakeScreensEngine(
                new FakeEngineBehavior
                {
                    Navigation = true,
                    // A handle takes a moment to open, so a test that never awaits create() leaves its opening in flight.
                    OnStartAttempt = () => Task.Delay(OpeningDelay),
                    Locate = expression =>
                        expression.Value?.ToString()?.Contains("Never there", StringComparison.Ordinal) == true
                            ? []
                            : [new SemanticNode(new NodeRef("node-1", ""), Role: "button", Name: "Submit")],
                }
            );
            _project = RunProject.CreateProject();
            Outcome = await RunProject.RunExistingAsync(
                _project,
                new RunProjectOptions
                {
                    Tests = Suite(),
                    EngineHandle = Engine.Handle,
                    Config =
                        """{ "video": "on", "actionTimeout": 300, "assertionTimeout": 300, "cleanupTimeout": 2000 }""",
                }
            );
        }

        public Task DisposeAsync()
        {
            _project.Cleanup();
            return Task.CompletedTask;
        }
    }
}
