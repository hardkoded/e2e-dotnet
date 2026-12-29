// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.ScriptedScreen;
using E2E.Tests.ToolLoopToolChoice;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.Core;

/// <summary>
/// Upstream's <c>describe('project tools on a cached run')</c> (<c>tests/integration/core.test.ts</c>): a cached <c>agent.act</c> runs its read-only
/// project tools again and goes on only when each returns what it did before. The port checks a recorded input against the tool's JSON schema, but has no
/// input transforms, so "replays a call to a tool whose JSON schema has a validate function" is ported as a partial test (the port has no validate function), the case of "hands every
/// later checkout to the model at a call to %s" that names a schema with no runtime validator, "fails the checkout under cache.strict
/// naming a read-only tool that returns what no cache can store", every case of "runs a tool whose schema turns its input into %s live". The other cases of "re-records the checkout when %s" are ported. "Replays %s a tool returned" runs on a scripted scene
/// with swipes (<see cref="ScriptedSceneEngine"/>), and a turn's tool calls run together, as the AI SDK runs them.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ProjectToolsOnACachedRunTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    /// <summary>Upstream's <c>paidCheck</c>: the Paid status visible is what a recorded checkout must show again.</summary>
    private static readonly object[] PaidCheck =
    [
        new
        {
            role = "status",
            name = "Paid",
            check = "visible",
        },
    ];

    /// <summary>Upstream's <c>savedCheck</c>: the form's Status reads Saved.</summary>
    private static readonly object[] SavedCheck =
    [
        new
        {
            role = "status",
            name = "Status",
            check = "exact",
            expected = "Saved",
        },
    ];

    private static ModelResponse DoneWithVerify(string summary, object[] verify) =>
        ModelResponses.Call(
            "complete_step",
            new
            {
                status = "passed",
                summary,
                verify,
            }
        );

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-tools-tests-").FullName;

    private readonly List<Context> _hosts = [];
    private readonly List<PreparedEngine> _runtimes = [];

    private readonly List<Exception> _cleanupErrors = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var prepared in _runtimes)
        {
            await prepared.DisposeAsync();
        }

        foreach (var opened in _hosts)
        {
            try
            {
                await opened.DisposeAsync();
            }
            catch (Exception ex)
            {
                // Closing is checked by the tests that look at it.
                _cleanupErrors.Add(ex);
            }
        }

        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException ex)
        {
            // A directory a process still holds is the system's to clean.
            _cleanupErrors.Add(ex);
        }
    }

    /// <summary>One model turn of the checkout: add to cart, a tool call, or check the coupon and pay (two actions).</summary>
    private sealed record Turn(string Kind, string? Tool = null, object? Input = null)
    {
        public static readonly Turn Add = new("add");

        public static readonly Turn Pay = new("pay");

        public static Turn Call(string tool, object input) => new("tool", tool, input);
    }

    private static readonly Turn LookupBook = Turn.Call("lookup_item", new { item = "book" });

    private static JsonObject ItemSchema() =>
        new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["item"] = new JsonObject { ["type"] = "string" } },
            ["required"] = new JsonArray("item"),
        };

    private static JsonObject EmptySchema() => new() { ["type"] = "object", ["properties"] = new JsonObject() };

    private static AgentTool Lookup(Func<string, JsonNode?> execute, bool mutates = false) =>
        new("looks an item up", ItemSchema(), mutates, (input, _, _) =>
            Task.FromResult(execute((string)input["item"]!))
        );

    private static AgentTool Empty(Func<AgentToolContext, Task<JsonNode?>> execute, bool mutates = false) =>
        new("takes no input", EmptySchema(), mutates, (_, context, _) => execute(context));

    private static ModelResponse Batch(params ModelResponse[] responses) =>
        new() { ToolCalls = [.. responses.SelectMany(response => response.ToolCalls)] };

    private static ModelResponse Check() =>
        ModelResponses.Call(
            "check",
            new
            {
                role = "checkbox",
                name = "Apply coupon SAVE10",
                @checked = true,
            }
        );

    private static ModelResponse Respond(Turn turn) =>
        turn.Kind switch
        {
            "add" => ModelResponses.Tap("button", "Add to cart"),
            "pay" => Batch(Check(), ModelResponses.Tap("button", "Pay now")),
            _ => ModelResponses.Call(turn.Tool!, turn.Input!),
        };

    private async Task<Context> HostOf(
        DocumentWorld? world,
        IReadOnlyDictionary<string, string?>? secrets = null,
        Engine<object>? engine = null,
        LaunchOptions? options = null
    )
    {
        var opened = await Launch.LaunchAsync(
            engine ?? DocumentEngine.Create(world!),
            (options ?? new LaunchOptions()) with
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Secrets = secrets ?? options?.Secrets,
            }
        );
        _hosts.Add(opened);
        return opened;
    }

    private PreparedEngine PreparedOf(
        DocumentWorld? world,
        IReadOnlyDictionary<string, string?>? secrets = null,
        Engine<object>? engine = null,
        LaunchOptions? options = null
    )
    {
        var prepared = Launch.Prepare(
            engine ?? DocumentEngine.Create(world!),
            (options ?? new LaunchOptions()) with
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Secrets = secrets ?? options?.Secrets,
            }
        );
        _runtimes.Add(prepared);
        return prepared;
    }

    private sealed record RoundsOptions
    {
        public Func<DocumentWorld>? World { get; init; }

        /// <summary>An engine of its own, one per round, in place of the document engine over <see cref="World"/>.</summary>
        public Func<Engine<object>>? Engine { get; init; }

        public required IAgentModel Model { get; init; }

        public required Func<int, IReadOnlyDictionary<string, AgentTool>> Tools { get; init; }

        public required string Instruction { get; init; }

        public required Func<Context, Task> Done { get; init; }

        public int Rounds { get; init; } = 2;

        public Action<int>? Before { get; init; }

        public Func<int, IReadOnlyDictionary<string, string?>?>? Secrets { get; init; }

        public int? StrictFrom { get; init; }

        public bool Cache { get; init; } = true;

        public int? MaxSteps { get; init; }

        /// <summary>The hook the act call runs before each action.</summary>
        public BeforeActionHook? OnBeforeAction { get; init; }

        public Func<int, IReadOnlyDictionary<string, object?>>? Params { get; init; }
    }

    private sealed record Played(List<ActResult> Results, List<string> Stored);

    /// <summary>
    /// Runs the instruction <c>Rounds</c> times on one cache, each round in a new session of one host on a world, with the round's tools as the
    /// agent's tools and the model answering. <c>Before</c> runs first, and <c>Done</c> waits for the step's effect, which confirms its recording.
    /// Returns each round's result and the cache files as they stood after it.
    /// </summary>
    private async Task<Played> RoundsAsync(RoundsOptions options)
    {
        var cacheDir = Path.Combine(_dir, "cache");
        var results = new List<ActResult>();
        var stored = new List<string>();
        for (var round = 1; round <= options.Rounds; round++)
        {
            options.Before?.Invoke(round);
            var strict = options.StrictFrom is { } from && round >= from;
            var opened = PreparedOf(
                options.World?.Invoke(),
                options.Secrets?.Invoke(round),
                options.Engine?.Invoke(),
                new LaunchOptions
                {
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions
                        {
                            Model = options.Model,
                            Tools = options.Tools(round),
                            MaxSteps = options.MaxSteps,
                        },
                    },
                    Cache = options.Cache
                        ? new CacheConfig
                        {
                            Mode = CacheMode.ReadWrite,
                            Directory = cacheDir,
                            Strict = strict,
                        }
                        : null,
                }
            );
            var session = await Launch.LaunchAsync(opened, new ContextOptions { Name = "step" });
            await session.Screen.NavigateAsync("/");
            results.Add(
                await session.Agent.ActAsync(
                    options.Instruction,
                    new ActOptions { Params = options.Params?.Invoke(round), OnBeforeAction = options.OnBeforeAction }
                )
            );
            await options.Done(session);
            await session.CloseAsync();
            await opened.DisposeAsync();
            if (options.Cache)
            {
                stored.Add(ReadCache(cacheDir));
            }
        }

        return new Played(results, stored);
    }

    // A run whose steps record nothing creates no cache directory.
    private static string ReadCache(string cacheDir) =>
        string.Join(
            '\n',
            Directory
                .CreateDirectory(cacheDir)
                .EnumerateFiles(RecordingFiles.Pattern, SearchOption.AllDirectories)
                .Select(file => file.FullName)
                .Order(StringComparer.Ordinal)
                .Select(File.ReadAllText)
        );

    private static Task Paid(Context session) => session.Screen.GetByRole("status", "Paid").WaitForAsync();

    private sealed record Checked(List<ActResult> Results, List<string> Prompts, List<string> Stored);

    /// <summary>
    /// Checks out of the shop several times on one cache, with the round's tools as the agent's tools. The model plays the turns; after a hand-off
    /// it resumes where the replay says it stopped. Returns the cache files as they stood after each round.
    /// </summary>
    private async Task<Checked> CheckoutAsync(
        Func<int, IReadOnlyList<Turn>> turns,
        Func<int, IReadOnlyDictionary<string, AgentTool>> tools,
        int rounds = 2,
        int? strictFrom = null,
        bool cache = true,
        int? maxSteps = null,
        Func<int, IReadOnlyDictionary<string, object?>>? parameters = null,
        Func<int, IReadOnlyDictionary<string, string?>?>? secrets = null
    )
    {
        var prompts = new List<string>();
        var round = 1;
        Turn? TurnAt(int position)
        {
            var start = 0;
            foreach (var turn in turns(round))
            {
                if (start >= position)
                {
                    return turn;
                }

                start += turn.Kind == "pay" ? 2 : 1;
            }

            return null;
        }

        var model = new FakeLoopModel(call =>
        {
            prompts.Add(call.PromptText);
            var replayed = int.Parse(
                Regex.Match(call.PromptText, @"Replay stopped \([^)]*\) after (\d+) of").Groups[1]
                    is { Success: true } hit
                    ? hit.Value
                    : "0",
                System.Globalization.CultureInfo.InvariantCulture
            );
            return TurnAt(replayed + (call.ToolResults?.Count ?? 0)) is { } turn
                ? Respond(turn)
                : DoneWithVerify("paid", PaidCheck);
        });
        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = ContextAgentTests.Shop,
                Model = model.Model,
                Tools = tools,
                Instruction = "check out",
                Done = Paid,
                Rounds = rounds,
                Before = next => round = next,
                StrictFrom = strictFrom,
                Cache = cache,
                MaxSteps = maxSteps,
                Params = parameters,
                Secrets = secrets,
            }
        );
        return new Checked(played.Results, prompts, played.Stored);
    }

    private static IReadOnlyDictionary<string, AgentTool> Tools(params (string Name, AgentTool Tool)[] tools) =>
        tools.ToDictionary(tool => tool.Name, tool => tool.Tool);

    private static void AssertCache(
        ActResult result,
        string? mode = null,
        string? reason = null,
        int? replayed = null,
        int? total = null
    )
    {
        if (mode is not null)
        {
            Assert.Equal(mode, result.Cache?.Mode);
        }

        if (reason is not null)
        {
            Assert.Equal(reason, result.Cache?.Reason);
        }

        if (replayed is not null)
        {
            Assert.Equal(replayed, result.Cache?.ReplayedActions);
        }

        if (total is not null)
        {
            Assert.Equal(total, result.Cache?.TotalActions);
        }
    }

    [Fact]
    public async Task Checks_out_again_with_no_model_calls_when_its_read_only_tools_return_what_they_did_before_on_the_input_they_had()
    {
        var runs = new List<string>();
        var tools = Tools(
            (
                "check_ready",
                Empty(async context =>
                {
                    await context.ObserveAsync();
                    runs.Add("check_ready");
                    // A __proto__ key in data a tool parsed stays data.
                    return JsonNode.Parse("{\"__proto__\":{\"admin\":true}}");
                })
            ),
            (
                "lookup_item",
                new AgentTool(
                    "looks up an item with tags",
                    new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
                    false,
                    (input, _, _) =>
                    {
                        runs.Add("lookup_item " + input.ToJsonString());
                        // The recording keeps the input the tool was called with, not what execute did to it.
                        input["item"] = "changed-by-execute";
                        return Task.FromResult<JsonNode?>(
                            new JsonObject { ["stock"] = 3, ["description"] = new string('x', 10_000) }
                        );
                    }
                )
            )
        );

        var played = await CheckoutAsync(
            _ =>
                [
                    Turn.Call("check_ready", new { }),
                    Turn.Call("lookup_item", new { item = "book", tags = new[] { "new" } }),
                    Turn.Add,
                    Turn.Pay,
                ],
            _ => tools
        );

        AssertCache(played.Results[0], "missed");
        AssertCache(played.Results[1], "self-finalized", replayed: 5, total: 5);
        Assert.Equal(0, played.Results[1].ModelCalls);
        const string looked = "lookup_item {\"item\":\"book\",\"tags\":[\"new\"]}";
        Assert.Equal(["check_ready", looked, "check_ready", looked], runs);
    }

    [Fact]
    public async Task Partial_Replays_a_call_to_a_tool_whose_JSON_schema_has_a_validate_function()
    {
        // The port has no validate function: its JSON schema is the check, so this covers the replay, not a custom validator.
        var validated = new AgentTool(
            "looks an item up",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["item"] = new JsonObject { ["type"] = "string" } },
            },
            false,
            (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["stock"] = 3 })
        );

        var played = await CheckoutAsync(_ => [Turn.Add, LookupBook, Turn.Pay], _ => Tools(("lookup_item", validated)));

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 4, total: 4);
    }

    [Fact]
    public async Task Replays_a_read_only_tool_call_that_returns_nothing_under_cache_strict()
    {
        var checkReady = Empty(_ => Task.FromResult<JsonNode?>(null));

        var played = await CheckoutAsync(
            _ => [Turn.Add, Turn.Call("check_ready", new { }), Turn.Pay],
            _ => Tools(("check_ready", checkReady)),
            strictFrom: 2
        );

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 4, total: 4);
    }

    // The row of upstream's "a tool whose JSON schema has no runtime validator" is not ported: the port checks a recorded input with the JSON schema, which is its validator.
    public static TheoryData<string> LaterCheckoutsHandedOff =>
        new()
        {
            "a tool that decides per call whether to ask for approval",
            "a tool that rewrites its result for the model",
        };

    [Theory]
    [MemberData(nameof(LaterCheckoutsHandedOff))]
    public async Task Hands_every_later_checkout_to_the_model_at_a_call_to_and_keeps_the_entry_as_it_is(string label)
    {
        var tool =
            label == "a tool that rewrites its result for the model"
                ? new AgentTool(
                    "looks an item up",
                    ItemSchema(),
                    false,
                    (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["stock"] = 3 }),
                    toModelOutput: (_, _) => new AgentToolModelOutput.Text("in stock")
                )
                : new AgentTool(
                    "looks an item up",
                    ItemSchema(),
                    false,
                    (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["stock"] = 3 }),
                    needsApproval: (_, _) => Task.FromResult(false)
                );

        var played = await CheckoutAsync(
            _ => [Turn.Add, LookupBook, Turn.Pay],
            _ => Tools(("lookup_item", tool)),
            rounds: 3
        );

        AssertCache(played.Results[0], "missed");
        AssertCache(played.Results[1], reason: "gap", replayed: 1, total: 2);
        AssertCache(played.Results[2], reason: "gap", replayed: 1, total: 2);
        Assert.True(played.Results[1].ModelCalls > 0);
        Assert.Equal(played.Stored[0], played.Stored[1]);
        Assert.Equal(played.Stored[0], played.Stored[2]);
    }

    [Fact]
    public async Task Hands_the_checkout_to_the_model_at_a_read_only_tool_that_returns_something_else_and_records_what_it_returned_this_time()
    {
        var code = "";
        var readCode = Empty(_ =>
            Task.FromResult<JsonNode?>(new JsonObject { ["code"] = code, ["receivedAt"] = code })
        );

        var played = await CheckoutAsync(
            _ => [Turn.Add, Turn.Call("read_code", new { }), Turn.Pay],
            round =>
            {
                code = $"code {round}";
                return Tools(("read_code", readCode));
            },
            rounds: 3
        );

        AssertCache(played.Results[0], "missed");
        AssertCache(played.Results[1], reason: "gap", replayed: 2, total: 4);
        AssertCache(played.Results[2], reason: "gap", replayed: 2, total: 4);
        Assert.NotEqual(played.Stored[0], played.Stored[1]);
        Assert.NotEqual(played.Stored[1], played.Stored[2]);
    }

    public static TheoryData<string, string, string> StrictStops =>
        new()
        {
            { "returns other data", "other", "the read-only tool \"read_code\" returned other data than it recorded" },
            { "throws", "throws", "the read-only tool \"read_code\" threw when the replay ran it again" },
            // A BigInt has no JsonNode, so a NaN stands in: JSON cannot hold it either.
            { "returns what no cache can store", "uncacheable", "the read-only tool \"read_code\" no longer replays" },
        };

    [Theory]
    [MemberData(nameof(StrictStops))]
    public async Task Fails_the_checkout_under_cache_strict_with_REPLAY_MISSING_naming_a_read_only_tool_that(
        string label,
        string behavior,
        string message
    )
    {
        Assert.True(label.Length > 0);
        var round = 0;
        var readCode = Empty(_ =>
        {
            if (behavior == "throws" && round == 2)
            {
                throw new InvalidOperationException("the inbox is down");
            }

            if (behavior == "uncacheable" && round == 2)
            {
                return Task.FromResult<JsonNode?>(new JsonObject { ["code"] = double.NaN });
            }

            return Task.FromResult<JsonNode?>(
                new JsonObject { ["code"] = behavior == "other" ? $"code {round}" : "code 1" }
            );
        });

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            CheckoutAsync(
                _ => [Turn.Add, Turn.Call("read_code", new { }), Turn.Pay],
                next =>
                {
                    round = next;
                    return Tools(("read_code", readCode));
                },
                strictFrom: 2
            )
        );

        Assert.Equal("REPLAY_MISSING", error.Code);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("params", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("the inbox is down", error.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string, string, string> Secrets =>
        new()
        {
            { "input holds a configured secret", "lookupS3cretValue9", "input" },
            { "output holds a configured secret", "lookupS3cretValue9", "output" },
            // JSON text escapes these, so only the raw value shows the secret.
            {
                "output holds a configured secret with a newline, a quote and a backslash",
                "lookup\n\"\\S3cretValue9",
                "output"
            },
            { "output holds a configured secret as a key", "lookupS3cretValue9", "key" },
        };

    [Theory]
    [MemberData(nameof(Secrets))]
    public async Task Never_stores_a_tool_call_whose_and_hands_off_there(string label, string secret, string where)
    {
        Assert.True(label.Length > 0);
        var tool =
            where == "input"
                ? new AgentTool(
                    "looks up",
                    new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject { ["token"] = new JsonObject { ["type"] = "string" } },
                    },
                    false,
                    (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["ready"] = true })
                )
                : Empty(_ =>
                    Task.FromResult<JsonNode?>(
                        where == "key" ? new JsonObject { [secret] = "open" } : new JsonObject { ["token"] = secret }
                    )
                );
        var turn = Turn.Call("lookup", where == "input" ? new { token = secret } : new { });

        var played = await CheckoutAsync(
            _ => [Turn.Add, turn, Turn.Pay],
            _ => Tools(("lookup", tool)),
            secrets: _ => new Dictionary<string, string?> { ["tok"] = secret }
        );

        AssertCache(played.Results[1], reason: "gap", replayed: 1, total: 2);
        var everything = string.Join('\n', played.Stored);
        Assert.DoesNotContain(secret, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(
            System.Text.Json.JsonSerializer.Serialize(secret)[1..^1],
            everything,
            StringComparison.Ordinal
        );
    }

    private static readonly Turn CodeCallInbox = Turn.Call("read_code", new { box = "inbox" });

    private static IReadOnlyList<Turn> GoneAround(int next) =>
        next == 2 ? [Turn.Add, Turn.Pay] : [Turn.Add, CodeCallInbox, Turn.Pay];

    public static TheoryData<string> OnACachedRun =>
        new()
        {
            "returns what no cache can store, and the model goes around it",
            "throws once after an action, and the model goes around it",
            "throws once as the first action, and the model goes around it",
            "throws, and again when the model calls it",
            "throws on the recorded input, and the model calls it with a new one",
        };

    [Theory]
    [MemberData(nameof(OnACachedRun))]
    public async Task Checks_out_on_later_runs_when_a_read_only_tool_on_a_cached_run(string label)
    {
        // The model's turns by run, what the tool does on a run's input, the three runs' cache results, the runs each call of the tool came in,
        // and whether the second run kept the recording of the first.
        Func<int, IReadOnlyList<Turn>> turns;
        Func<int, string, string> behaves;
        (string? Mode, string? Reason, int? Replayed, int? Total)[] caches;
        int[] calls;
        bool keeps;
        switch (label)
        {
            case "returns what no cache can store, and the model goes around it":
                // The port's tool returns JSON, so what no cache can store is output that holds a configured secret.
                turns = GoneAround;
                behaves = (round, _) => round == 2 ? "uncacheable" : "ok";
                caches =
                [
                    ("missed", null, null, null),
                    ("agent-concluded", "gap", 1, null),
                    ("agent-concluded", "gap", 1, 2),
                ];
                calls = [1, 2, 3];
                keeps = false;
                break;
            case "throws once after an action, and the model goes around it":
                turns = GoneAround;
                behaves = (round, _) => round == 2 ? "throws" : "ok";
                caches =
                [
                    ("missed", null, null, null),
                    ("agent-concluded", "gap", 1, null),
                    ("self-finalized", null, null, null),
                ];
                calls = [1, 2, 3];
                keeps = true;
                break;
            case "throws once as the first action, and the model goes around it":
                turns = next => next == 2 ? [Turn.Add, Turn.Pay] : [CodeCallInbox, Turn.Add, Turn.Pay];
                behaves = (round, _) => round == 2 ? "throws" : "ok";
                caches =
                [
                    ("missed", null, null, null),
                    ("missed", "gap", null, null),
                    ("self-finalized", null, null, null),
                ];
                calls = [1, 2, 3];
                keeps = true;
                break;
            case "throws, and again when the model calls it":
                turns = _ => [Turn.Add, CodeCallInbox, Turn.Pay];
                behaves = (round, _) => round == 2 ? "throws" : "ok";
                caches =
                [
                    ("missed", null, null, null),
                    ("agent-concluded", "gap", 1, null),
                    ("agent-concluded", "gap", 1, 2),
                ];
                calls = [1, 2, 2, 3];
                keeps = false;
                break;
            default:
                turns = next => [Turn.Add, Turn.Call("read_code", new { box = next == 1 ? "old" : "new" }), Turn.Pay];
                behaves = (round, box) => round >= 2 && box == "old" ? "throws" : "ok";
                caches =
                [
                    ("missed", null, null, null),
                    ("agent-concluded", "gap", 1, null),
                    ("self-finalized", null, null, null),
                ];
                calls = [1, 2, 2, 3];
                keeps = false;
                break;
        }

        var round = 0;
        var ran = new List<int>();
        var tool = new AgentTool(
            "reads the code",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["box"] = new JsonObject { ["type"] = "string" } },
            },
            false,
            (input, _, _) =>
            {
                ran.Add(round);
                var behavior = behaves(round, (string)input["box"]!);
                if (behavior == "throws")
                {
                    throw new InvalidOperationException("the inbox is down");
                }

                return Task.FromResult<JsonNode?>(
                    new JsonObject { ["code"] = behavior == "uncacheable" ? "tok-secret-481920" : "481920" }
                );
            }
        );

        var played = await CheckoutAsync(
            turns,
            next =>
            {
                round = next;
                return Tools(("read_code", tool));
            },
            rounds: 3,
            secrets: _ =>
                label.StartsWith("returns what no cache", StringComparison.Ordinal)
                    ? new Dictionary<string, string?> { ["tok"] = "tok-secret-481920" }
                    : null
        );

        for (var index = 0; index < caches.Length; index++)
        {
            AssertCache(
                played.Results[index],
                caches[index].Mode,
                caches[index].Reason,
                caches[index].Replayed,
                caches[index].Total
            );
        }

        Assert.Equal(calls, ran);
        Assert.Equal(keeps, played.Stored[1] == played.Stored[0]);
        if (played.Results[2].Cache?.Mode == "self-finalized")
        {
            Assert.Equal(0, played.Results[2].ModelCalls);
        }
    }

    [Fact]
    public async Task Hands_a_mutating_tool_to_the_model_which_the_replay_never_runs()
    {
        var runs = new List<string>();
        var seedCart = Lookup(
            item =>
            {
                runs.Add(item);
                return null;
            },
            mutates: true
        );

        var played = await CheckoutAsync(
            _ => [Turn.Add, Turn.Call("seed_cart", new { item = "book" }), Turn.Pay],
            _ => Tools(("seed_cart", seedCart))
        );

        AssertCache(played.Results[1], reason: "gap", replayed: 1, total: 2);
        Assert.Equal(["book", "book"], runs);
        // No read-only tool ran in the replay, so the notice says nothing of them.
        var handOff = played.Prompts.First(prompt =>
            prompt.Contains("Cached replay already performed", StringComparison.Ordinal)
        );
        Assert.DoesNotContain("which returned this tool output", handOff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replays_a_checkout_that_uses_all_of_its_maxSteps_with_read_only_tool_calls_besides()
    {
        var checkReady = Empty(_ => Task.FromResult<JsonNode?>(new JsonObject { ["ready"] = true }));

        var played = await CheckoutAsync(
            _ => [Turn.Add, Turn.Call("check_ready", new { }), Turn.Pay],
            _ => Tools(("check_ready", checkReady)),
            maxSteps: 3
        );

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 4, total: 4);
    }

    [Fact]
    public async Task Hands_the_checkout_to_the_model_at_a_read_only_call_whose_input_is_too_long_to_store()
    {
        var played = await CheckoutAsync(
            _ => [Turn.Add, Turn.Call("lookup_item", new { item = new string('x', 5_000) }), Turn.Pay],
            _ => Tools(("lookup_item", Lookup(_ => new JsonObject { ["stock"] = 3 })))
        );

        AssertCache(played.Results[1], reason: "gap", replayed: 1, total: 2);
    }

    [Fact]
    public async Task Checks_out_again_with_no_model_calls_when_a_tool_input_has_a_key_the_screen_also_shows_as_a_label()
    {
        var lookupCustomer = new AgentTool(
            "looks a customer up",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["email"] = new JsonObject { ["type"] = "string" } },
            },
            false,
            (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["found"] = true })
        );
        var model = new FakeLoopModel(call =>
            (call.ToolResults?.Count ?? 0) switch
            {
                0 => ModelResponses.Call("lookup_customer", new { email = "ada@test" }),
                1 => ModelResponses.Tap("button", "Save"),
                _ => DoneWithVerify("saved", SavedCheck),
            }
        );
        DocumentWorld World() => new DocumentWorld().Map("/", page =>
            {
                var status = page.Status("Status");
                status.Text = "Waiting";
                page.Paragraph("email");
                page.Button("Save", () => status.Text = "Saved");
            });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = World,
                Model = model.Model,
                Tools = _ => Tools(("lookup_customer", lookupCustomer)),
                Instruction = "look up ada@test and save",
                Done = session => session.Screen.GetByText("Saved").WaitForAsync(),
            }
        );

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 2, total: 2);
    }

    [Fact]
    public async Task Never_shows_the_model_a_secret_a_tool_returned_as_a_number()
    {
        var read = new List<string>();
        var readPin = Empty(_ => Task.FromResult<JsonNode?>(new JsonObject { ["pin"] = 482910 }));
        var model = new FakeLoopModel(call =>
        {
            if ((call.ToolResults?.Count ?? 0) == 0)
            {
                return ModelResponses.Call("read_pin", new { });
            }

            read.AddRange(call.ToolResults!);
            return ModelResponses.Done("passed", "read");
        });

        await RoundsAsync(
            new RoundsOptions
            {
                World = ContextAgentTests.Shop,
                Model = model.Model,
                Tools = _ => Tools(("read_pin", readPin)),
                Instruction = "read the PIN",
                Done = _ => Task.CompletedTask,
                Rounds = 1,
                Cache = false,
                Secrets = _ => new Dictionary<string, string?> { ["pin"] = "482910" },
            }
        );

        Assert.Contains("<secret:pin>", string.Join('\n', read), StringComparison.Ordinal);
        Assert.DoesNotContain("482910", string.Join('\n', read), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_checkout_when_the_step_fails_after_a_read_only_tool_threw_on_the_cached_run()
    {
        var inboxDown = false;
        var readCode = Empty(_ =>
            inboxDown
                ? throw new InvalidOperationException("the inbox is down")
                : Task.FromResult<JsonNode?>(new JsonObject { ["code"] = "481920" })
        );
        var cacheDir = Path.Combine(_dir, "cache");
        var played = await CheckoutAsync(
            _ => [Turn.Add, Turn.Call("read_code", new { }), Turn.Pay],
            _ => Tools(("read_code", readCode)),
            rounds: 1
        );
        Assert.Single(Directory.GetFiles(cacheDir, RecordingFiles.Pattern, SearchOption.AllDirectories));

        inboxDown = true;
        var model = new FakeLoopModel(_ => ModelResponses.Done("failed", "no code arrived"));
        var opened = PreparedOf(
            ContextAgentTests.Shop(),
            options: new LaunchOptions
            {
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Model = model.Model, Tools = Tools(("read_code", readCode)) },
                },
                Cache = new CacheConfig { Mode = CacheMode.ReadWrite, Directory = cacheDir },
            }
        );
        var session = await Launch.LaunchAsync(opened, new ContextOptions { Name = "step" });
        await session.Screen.NavigateAsync("/");

        var failed = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("check out"));

        Assert.Equal("ACTION_FAILED", failed.Code);
        Assert.Contains("no code arrived", failed.Message, StringComparison.Ordinal);
        await session.CloseAsync();
        await opened.DisposeAsync();
        Assert.Equal(played.Stored[0], ReadCache(cacheDir));
    }

    public static TheoryData<string> Changed =>
        new()
        {
            "its schema no longer accepts the recorded input",
            "the tool now changes state",
            "the tool was renamed",
            "the tool is now offered on another platform only",
        };

    private static (
        Func<int, IReadOnlyDictionary<string, AgentTool>> Tools,
        Func<int, IReadOnlyList<Turn>> Turns
    ) ChangedTools(string label) =>
        label switch
        {
            "its schema no longer accepts the recorded input" => (
                round =>
                    Tools(
                        (
                            "lookup_item",
                            new AgentTool(
                                "looks an item up",
                                new JsonObject
                                {
                                    ["type"] = "object",
                                    ["properties"] = new JsonObject
                                    {
                                        ["item"] =
                                            round == 2
                                                ? new JsonObject { ["const"] = "pen" }
                                                : new JsonObject { ["type"] = "string" },
                                    },
                                    ["required"] = new JsonArray("item"),
                                },
                                false,
                                (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["stock"] = 3 })
                            )
                        )
                    ),
                _ => [Turn.Add, LookupBook, Turn.Pay]
            ),
            "the tool now changes state" => (
                round => Tools(("lookup_item", Lookup(_ => new JsonObject { ["stock"] = 3 }, mutates: round == 2))),
                _ => [Turn.Add, LookupBook, Turn.Pay]
            ),
            "the tool was renamed" => (
                round =>
                    Tools((round == 2 ? "find_item" : "lookup_item", Lookup(_ => new JsonObject { ["stock"] = 3 }))),
                round => [Turn.Add, round == 2 ? Turn.Call("find_item", new { item = "book" }) : LookupBook, Turn.Pay]
            ),
            _ => (
                round =>
                    Tools(
                        (
                            "lookup_item",
                            new AgentTool(
                                "looks an item up",
                                ItemSchema(),
                                false,
                                (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["stock"] = 3 }),
                                platforms: round == 2 ? ["ios"] : null
                            )
                        )
                    ),
                round => round == 2 ? [Turn.Add, Turn.Pay] : [Turn.Add, LookupBook, Turn.Pay]
            ),
        };

    [Theory]
    [MemberData(nameof(Changed))]
    public async Task Re_records_the_checkout_when(string label)
    {
        var (tools, turns) = ChangedTools(label);

        var played = await CheckoutAsync(turns, tools);

        AssertCache(played.Results[1], "agent-concluded", "action-failed", replayed: 1, total: 4);
        Assert.NotEqual(played.Stored[0], played.Stored[1]);
    }

    [Theory]
    [MemberData(nameof(Changed))]
    public async Task Fails_the_checkout_as_stale_under_cache_strict_when(string label)
    {
        var (tools, turns) = ChangedTools(label);

        var error = await Assert.ThrowsAsync<AgentException>(() => CheckoutAsync(turns, tools, strictFrom: 2));

        Assert.Equal("REPLAY_STALE", error.Code);
    }

    [Fact]
    public async Task Runs_a_tool_live_when_its_input_keys_come_from_a_fresh_param()
    {
        static string Account(int round) => $"acct-{round}{round}{round}";
        var seen = new List<string>();
        var lookupAccount = new AgentTool(
            "looks an account up",
            new JsonObject { ["type"] = "object" },
            false,
            (input, _, _) =>
            {
                seen.AddRange(input.Select(entry => entry.Key));
                return Task.FromResult<JsonNode?>(new JsonObject { ["found"] = true });
            }
        );

        var played = await CheckoutAsync(
            round =>
                [
                    Turn.Call("lookup_account", new Dictionary<string, bool> { [Account(round)] = true }),
                    Turn.Add,
                    Turn.Pay,
                ],
            _ => Tools(("lookup_account", lookupAccount)),
            parameters: round => new Dictionary<string, object?> { ["account"] = Values.Unique(Account(round)) }
        );

        AssertCache(played.Results[1], "missed", "no-entry");
        Assert.Equal(0, played.Results[1].Cache!.ReplayedActions);
        Assert.Equal(["acct-111", "acct-222"], seen);
    }

    [Fact]
    public async Task Runs_a_tool_live_on_every_run_when_a_number_in_its_input_spells_the_unique_value_of_the_run()
    {
        static string Id(int round) =>
            new(char.Parse(round.ToString(System.Globalization.CultureInfo.InvariantCulture)), 8);
        var seen = new List<long>();
        var lookupOrder = new AgentTool(
            "looks an order up",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["id"] = new JsonObject { ["type"] = "number" } },
            },
            false,
            (input, _, _) =>
            {
                seen.Add((long)input["id"]!);
                return Task.FromResult<JsonNode?>(new JsonObject { ["found"] = true });
            }
        );

        var played = await CheckoutAsync(
            round =>
                [
                    Turn.Call(
                        "lookup_order",
                        new { id = long.Parse(Id(round), System.Globalization.CultureInfo.InvariantCulture) }
                    ),
                    Turn.Add,
                    Turn.Pay,
                ],
            _ => Tools(("lookup_order", lookupOrder)),
            parameters: round => new Dictionary<string, object?> { ["id"] = Values.Unique(Id(round)) }
        );

        AssertCache(played.Results[1], "missed", "no-entry");
        Assert.Equal(0, played.Results[1].Cache!.ReplayedActions);
        Assert.Equal([11_111_111L, 22_222_222L], seen);
    }

    [Theory]
    [InlineData("a choice", "select")]
    [InlineData("a row it scrolls to", "scroll")]
    public async Task Replays_a_tool_returned_with_no_model_call(string label, string verb)
    {
        Assert.NotEmpty(label);
        var order = new AgentTool("reads the order", EmptySchema(), false, (_, _, _) =>
            Task.FromResult<JsonNode?>(JsonNode.Parse("{\"plan\":\"Pro\",\"row\":\"Order 12\"}"))
        );
        var model = new FakeLoopModel(call =>
            (call.ToolResults?.Count ?? 0) switch
            {
                0 => ModelResponses.Call("read_order", new { }),
                1 => verb == "select"
                    ? ModelResponses.Call(
                        "select",
                        new
                        {
                            role = "combobox",
                            name = "Plan",
                            value = "Pro",
                        }
                    )
                    : ModelResponses.Call("scroll_to", new { text = "Order 12" }),
                _ => DoneWithVerify(
                    "done",
                    verb == "select"
                        ?
                        [
                            new
                            {
                                role = "status",
                                name = "Status",
                                check = "exact",
                                expected = "Chosen",
                            },
                        ]
                        :
                        [
                            new
                            {
                                role = "button",
                                name = "Order 12",
                                check = "visible",
                            },
                        ]
                ),
            }
        );
        ScriptedScene Scene() =>
            new(_ =>
            {
                var status = new ScriptedNode
                {
                    Id = "status",
                    Role = "status",
                    Name = "Status",
                    Text = "Waiting",
                };
                return
                [
                    new ScriptedNode
                    {
                        Id = "plan",
                        Role = "combobox",
                        Name = "Plan",
                        Value = "Basic",
                        Options = [new ScriptedOption("Basic", "basic"), new ScriptedOption("Pro", "pro")],
                        On = (_, _) => status.Text = "Chosen",
                    },
                    new ScriptedNode
                    {
                        Id = "row",
                        Role = "button",
                        Name = "Order 12",
                        AppearsAfterSwipes = 2,
                        Rect = new BoundingBox(0, 20, 100, 40),
                    },
                    status,
                ];
            });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                Engine = () => new ScriptedSceneEngine(Scene()).Engine,
                Model = model.Model,
                Tools = _ => Tools(("read_order", order)),
                Instruction = "open the order the tool names",
                Done = session =>
                    verb == "select"
                        ? session.Screen.GetByText("Chosen").WaitForAsync()
                        : session.Screen.GetByRole("button", "Order 12").WaitForAsync(),
            }
        );

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 2, total: 2);
    }

    // A call that ran beside an action is a gap placed before that action, so the replay runs neither.
    [Theory]
    [InlineData("ran beside an action of the same turn", "slow", "tap,lookup_item")]
    [InlineData("ran beside a mutating tool of the same turn", "slow", "lookup_item,seed_cart")]
    [InlineData("threw", "throwing", "lookup_item")]
    public async Task Hands_the_next_run_to_the_model_at_a_read_only_call_that(string label, string kind, string batch)
    {
        Assert.NotEmpty(label);
        var names = batch.Split(',');
        // Upstream's tap yields at `await this.before()` before it is in flight, so the lookup beside it is queued first and the tap cuts it as a gap. The
        // port's tap can run straight through to the engine, ahead of a lookup the loop starts next, and then the lookup is no gap but a replayable call
        // after the tap. The tap waits (in its before hook) for the lookup to start, and the lookup ends only once the engine ran the tap.
        var lookupStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tapped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lookup = new AgentTool("looks an item up", ItemSchema(), false, async (_, _, _) =>
        {
            lookupStarted.TrySetResult();
            if (names.Contains("tap"))
            {
                await Task.WhenAny(tapped.Task, Task.Delay(TimeSpan.FromSeconds(30)));
            }
            else
            {
                await Task.Delay(50);
            }

            if (kind == "throwing")
            {
                throw new InvalidOperationException("the stock service is down");
            }

            return JsonNode.Parse("{\"stock\":3}");
        });
        var seed = new AgentTool("seeds a cart", ItemSchema(), true, (_, _, _) =>
            Task.FromResult<JsonNode?>(JsonNode.Parse("{\"seeded\":true}"))
        );
        var model = new FakeLoopModel(call =>
        {
            var count = call.ToolResults?.Count ?? 0;
            if (count == 0)
            {
                return Batch([
                    .. names.Select(name =>
                        name == "tap"
                            ? ModelResponses.Tap("button", "Add to cart")
                            : ModelResponses.Call(name, new { item = "book" })
                    ),
                ]);
            }

            return count == names.Length
                ? Batch([
                    .. names.Contains("tap") ? [] : new[] { ModelResponses.Tap("button", "Add to cart") },
                    Check(),
                    ModelResponses.Tap("button", "Pay now"),
                ])
                : DoneWithVerify("paid", PaidCheck);
        });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = () => ContextAgentTests.Shop(() => tapped.TrySetResult()),
                Model = model.Model,
                Tools = _ => Tools(("lookup_item", lookup), ("check_stock", lookup), ("seed_cart", seed)),
                Instruction = "buy the book",
                Done = Paid,
                OnBeforeAction = async _ =>
                {
                    if (names.Contains("tap"))
                    {
                        await Task.WhenAny(lookupStarted.Task, Task.Delay(TimeSpan.FromSeconds(30)));
                    }
                },
            }
        );

        AssertCache(played.Results[1], reason: "gap", replayed: 0, total: 1);
        Assert.True(played.Results[1].ModelCalls > 0);
    }

    [Fact]
    public async Task Replays_the_read_only_calls_of_one_model_turn_with_no_model_call_in_the_order_the_model_made_them()
    {
        var ran = new List<string>();
        // The recorded lookup ends only after the stock check: on replay the gate is open, so each call ends as it starts.
        var checkedStock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lookupItem = new AgentTool("looks an item up", ItemSchema(), false, async (_, _, _) =>
        {
            await checkedStock.Task;
            lock (ran)
            {
                ran.Add("lookup_item");
            }

            return JsonNode.Parse("{\"stock\":3}");
        });
        var checkStock = new AgentTool("checks the stock", ItemSchema(), false, (_, _, _) =>
        {
            lock (ran)
            {
                ran.Add("check_stock");
            }

            checkedStock.TrySetResult();
            return Task.FromResult<JsonNode?>(JsonNode.Parse("{\"stock\":3}"));
        });
        var model = new FakeLoopModel(call =>
            (call.ToolResults?.Count ?? 0) switch
            {
                0 => Batch(
                    ModelResponses.Call("lookup_item", new { item = "book" }),
                    ModelResponses.Call("check_stock", new { item = "book" })
                ),
                2 => Batch(
                    ModelResponses.Tap("button", "Add to cart"),
                    Check(),
                    ModelResponses.Tap("button", "Pay now")
                ),
                _ => DoneWithVerify("paid", PaidCheck),
            }
        );

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = ContextAgentTests.Shop,
                Model = model.Model,
                // The first call ends last, so its place comes from when it started.
                Tools = _ => Tools(("lookup_item", lookupItem), ("check_stock", checkStock)),
                Instruction = "buy the book",
                Done = Paid,
            }
        );

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 5, total: 5);
        Assert.Equal(["check_stock", "lookup_item", "lookup_item", "check_stock"], ran);
    }

    private static async Task<JsonNode?> OfferedAsync(
        StepExecutorContext context,
        IReadOnlyDictionary<string, AgentTool> offered,
        string name,
        object input,
        CancellationToken token
    )
    {
        var tool = AgentTools
            .CreateProjectTools(context, offered)
            .First(candidate => candidate.Definition.Name == name);
        await tool.ExecuteAsync(
            new ModelToolCall
            {
                Id = "custom-1",
                Name = name,
                Arguments = System.Text.Json.JsonSerializer.SerializeToElement(input),
            },
            token
        );
        return null;
    }

    [Theory]
    [InlineData("a tool of its own", "missed", "gap", null, null, 2)]
    [InlineData("a copy of a read-only tool of the agent.act call", "self-finalized", null, 4, 4, 1)]
    public async Task Replays_the_checkout_of_a_custom_executor_that_offers_a_tool_through_createProjectTools_only_as_far_as_the_replay_can_run_that_tool(
        string label,
        string mode,
        string? reason,
        int? replayed,
        int? total,
        int executorCalls
    )
    {
        Assert.True(label.Length > 0);
        var seen = new List<string>();
        var stepLookup = Lookup(item =>
        {
            seen.Add(item);
            return new JsonObject { ["stock"] = 3 };
        });
        var (brain, calls) = ContextAgentTests.Scripted();
        var executor = new TestExecutor("custom", async (context, token) =>
        {
            IReadOnlyDictionary<string, AgentTool> offer =
                executorCalls == 2
                    ? Tools(("own_lookup", Lookup(_ => new JsonObject { ["stock"] = 3 })))
                    : context.Step.Tools ?? new Dictionary<string, AgentTool>();
            await OfferedAsync(context, offer, offer.Keys.First(), new { item = "book" }, token);
            return await brain.RunStepAsync(context, token);
        }) { Tools = true };
        var cacheDir = Path.Combine(_dir, "cache");
        var opened = PreparedOf(
            ContextAgentTests.Shop(),
            options: new LaunchOptions
            {
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Executor = executor },
                },
                Cache = new CacheConfig { Mode = CacheMode.ReadWrite, Directory = cacheDir },
            }
        );
        var results = new List<ActResult>();
        for (var round = 1; round <= 2; round++)
        {
            var session = await Launch.LaunchAsync(opened, new ContextOptions { Name = "custom" });
            await session.Screen.NavigateAsync("/");
            results.Add(
                await session.Agent.ActAsync(
                    "buy the book",
                    new ActOptions { Tools = new Dictionary<string, AgentTool?> { ["lookup_item"] = stepLookup } }
                )
            );
            await Paid(session);
            await session.CloseAsync();
        }

        AssertCache(results[1], mode, reason, replayed, total);
        Assert.Equal(executorCalls, calls());
        // A replay that ran the call's tool ran it on the recorded input.
        if (executorCalls == 1)
        {
            Assert.Equal(["book", "book"], seen);
        }
    }

    [Fact]
    public async Task Hands_the_next_run_to_a_custom_executor_that_passed_before_a_read_only_check_it_started_had_ended()
    {
        var (brain, _) = ContextAgentTests.Scripted();
        var hanging = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowCheck = Empty(async _ =>
        {
            await hanging.Task;
            return new JsonObject { ["ready"] = true };
        });
        var fastCheck = Empty(_ => Task.FromResult<JsonNode?>(new JsonObject { ["ready"] = true }));
        var executor = new TestExecutor("custom", async (context, token) =>
        {
            if (context.ReplayedPrefix is null)
            {
                await brain.RunStepAsync(context, token);
            }

            var offered = context.Step.Tools ?? new Dictionary<string, AgentTool>();
            // Passes on the first check to answer, as an executor that races two of them does.
            await Task.WhenAny(
                OfferedAsync(context, offered, "slow_check", new { }, token),
                OfferedAsync(context, offered, "fast_check", new { }, token)
            );
            return Passed(
                "paid and checked",
                new ReplayCheck
                {
                    Role = "status",
                    Name = "Paid",
                    Check = "visible",
                }
            );
        }) { Tools = true };
        var cacheDir = Path.Combine(_dir, "cache");
        var opened = PreparedOf(
            ContextAgentTests.Shop(),
            options: new LaunchOptions
            {
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Executor = executor },
                },
                Cache = new CacheConfig { Mode = CacheMode.ReadWrite, Directory = cacheDir },
            }
        );
        var results = new List<ActResult>();
        try
        {
            for (var round = 1; round <= 2; round++)
            {
                var session = await Launch.LaunchAsync(opened, new ContextOptions { Name = "custom" });
                await session.Screen.NavigateAsync("/");
                results.Add(
                    await session.Agent.ActAsync(
                        "buy the book and check it",
                        new ActOptions
                        {
                            Tools = new Dictionary<string, AgentTool?>
                            {
                                ["slow_check"] = slowCheck,
                                ["fast_check"] = fastCheck,
                            },
                        }
                    )
                );
                await Paid(session);
                await session.CloseAsync();
            }
        }
        finally
        {
            hanging.TrySetResult();
        }

        AssertCache(results[1], "agent-concluded", "gap", replayed: 3, total: 4);
    }

    /// <summary>A one-field form that saves what it was given, and a second field for a split value.</summary>
    private static Func<DocumentWorld> FormWorld(List<string> saved) => () => new DocumentWorld().Map("/", page =>
            {
                var status = page.Status("Status");
                status.Text = "Waiting";
                var field = page.Textbox("Account", "");
                var rest = page.Textbox("Rest", "");
                page.Button("Save", () =>
                {
                    saved.Add((field.Value ?? "") + (rest.Value ?? ""));
                    status.Text = "Saved";
                });
            });

    private static Task Saved(Context session) => session.Screen.GetByText("Saved").WaitForAsync();

    [Theory]
    [InlineData("whole", "account", "acct-7731")]
    [InlineData("inside a sentence", "message", "Your test account is acct-7731.")]
    public async Task Replays_a_step_that_types_what_an_unchanged_tool_result_holds_with_no_model_call(
        string shape,
        string key,
        string value
    )
    {
        Assert.True(shape.Length > 0);
        var values = new List<string>();
        var lookupAccount = new AgentTool(
            "looks an account up",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["role"] = new JsonObject { ["type"] = "string" } },
            },
            false,
            (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { [key] = value })
        );
        var model = new FakeLoopModel(call =>
        {
            var account = Regex.Match(string.Join('\n', call.ToolResults ?? []), @"acct-\d+").Value;
            if (account.Length == 0)
            {
                return ModelResponses.Call("lookup_account", new { role = "admin" });
            }

            return (call.ToolResults?.Count ?? 0) == 1
                ? Batch(ModelResponses.Fill("textbox", "Account", account), ModelResponses.Tap("button", "Save"))
                : DoneWithVerify("saved", SavedCheck);
        });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = FormWorld(values),
                Model = model.Model,
                Tools = _ => Tools(("lookup_account", lookupAccount)),
                Instruction = "save the admin test account",
                Done = Saved,
            }
        );

        Assert.Equal(0, played.Results[1].ModelCalls);
        AssertCache(played.Results[1], "self-finalized", replayed: 3, total: 3);
        Assert.Equal(["acct-7731", "acct-7731"], values);
    }

    [Fact]
    public async Task Keeps_the_entry_byte_for_byte_over_runs_whose_tool_returns_the_code_typed_over_two_fields_before_a_gap()
    {
        var values = new List<string>();
        var readCode = Empty(_ => Task.FromResult<JsonNode?>(new JsonObject { ["code"] = "481920" }));
        var notify = Empty(_ => Task.FromResult<JsonNode?>("notified"), mutates: true);
        var model = new FakeLoopModel(call =>
        {
            var handedOff = call.PromptText.Contains("Cached replay already performed", StringComparison.Ordinal);
            var results = call.ToolResults?.Count ?? 0;
            if (handedOff && results == 0)
            {
                return ModelResponses.Call("notify", new { });
            }

            if (handedOff)
            {
                return DoneWithVerify("saved", SavedCheck);
            }

            return results switch
            {
                0 => ModelResponses.Call("read_code", new { }),
                1 => Batch(
                    ModelResponses.Fill("textbox", "Account", "481"),
                    ModelResponses.Fill("textbox", "Rest", "920"),
                    ModelResponses.Tap("button", "Save")
                ),
                4 => ModelResponses.Call("notify", new { }),
                _ => DoneWithVerify("saved", SavedCheck),
            };
        });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = FormWorld(values),
                Model = model.Model,
                Tools = _ => Tools(("read_code", readCode), ("notify", notify)),
                Instruction = "save the code from the inbox, then notify",
                Done = Saved,
                Rounds = 3,
            }
        );

        AssertCache(played.Results[1], "agent-concluded", "gap", replayed: 4, total: 5);
        AssertCache(played.Results[2], "agent-concluded", "gap", replayed: 4, total: 5);
        Assert.Equal(["481920", "481920", "481920"], values);
        Assert.Equal(played.Stored[0], played.Stored[1]);
        Assert.Equal(played.Stored[0], played.Stored[2]);
    }

    [Fact]
    public async Task Replays_a_tool_with_the_input_it_recorded_and_rewrites_the_entry_each_run_the_model_gives_it_a_new_one()
    {
        var values = new List<string>();
        var inputs = new List<string>();
        var run = 0;
        var readCode = new AgentTool(
            "reads the code sent after a batch",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["sentAfter"] = new JsonObject { ["type"] = "string" } },
            },
            false,
            (input, _, _) =>
            {
                inputs.Add((string)input["sentAfter"]!);
                return Task.FromResult<JsonNode?>(new JsonObject { ["code"] = $"code-{run}" });
            }
        );
        var model = new FakeLoopModel(call =>
        {
            var code = Regex.Match(string.Join('\n', call.ToolResults ?? []), @"code-\d+").Value;
            if (code.Length == 0)
            {
                return ModelResponses.Call("read_code", new { sentAfter = $"batch-{run}" });
            }

            return (call.ToolResults?.Count ?? 0) == 1
                ? Batch(ModelResponses.Fill("textbox", "Account", code), ModelResponses.Tap("button", "Save"))
                : DoneWithVerify("saved", SavedCheck);
        });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = FormWorld(values),
                Model = model.Model,
                Tools = _ => Tools(("read_code", readCode)),
                Instruction = "save the code sent since the step began",
                Done = Saved,
                Before = round => run = round,
            }
        );

        // The second run's replay called the tool with the first run's input, the model then called it with its own, and that input is the new flow.
        Assert.Equal(["batch-1", "batch-1", "batch-2"], inputs);
        Assert.Contains("batch-2", played.Stored[1], StringComparison.Ordinal);
        Assert.NotEqual(played.Stored[0], played.Stored[1]);
    }

    [Fact]
    public async Task Opens_the_link_a_tool_returns_fresh_each_run_and_records_the_link_of_each_run()
    {
        var token = "tok-1111";
        var readLink = new AgentTool(
            "reads the link mailed to an address",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["address"] = new JsonObject { ["type"] = "string" } },
            },
            false,
            (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["link"] = $"/verify?token={token}" })
        );
        var model = new FakeLoopModel(call =>
        {
            // After the hand-off, the link is in what the replayed read_link returned.
            var handedOff = call.PromptText.Contains("Cached replay already performed", StringComparison.Ordinal);
            var seen = string.Join('\n', [.. call.ToolResults ?? [], .. handedOff ? new[] { call.PromptText } : []]);
            var link = Regex.Match(seen, @"/verify\?token=tok-\d+").Value;
            if (link.Length == 0)
            {
                return ModelResponses.Call("read_link", new { address = "ada@test" });
            }

            return (call.ToolResults?.Count ?? 0) == (handedOff ? 0 : 1)
                ? ModelResponses.Call("navigate", new { url = link })
                : DoneWithVerify(
                    "verified",
                    [
                        new
                        {
                            role = "status",
                            name = "Status",
                            check = "exact",
                            expected = "Signed in",
                        },
                    ]
                );
        });
        DocumentWorld World() =>
            new DocumentWorld()
                .Map("/", page => page.Status("Status").Text = "Check your inbox")
                .Map("/verify", page => page.Status("Status").Text = "Signed in");

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = World,
                Model = model.Model,
                Tools = _ => Tools(("read_link", readLink)),
                Instruction = "sign in as ada@test with the link from the inbox",
                Done = session => session.Screen.GetByText("Signed in").WaitForAsync(),
                Before = round =>
                    token =
                        $"tok-{new string(char.Parse(round.ToString(System.Globalization.CultureInfo.InvariantCulture)), 4)}",
                Rounds = 3,
            }
        );

        AssertCache(played.Results[1], reason: "gap", replayed: 1);
        AssertCache(played.Results[2], reason: "gap", replayed: 1);
        Assert.Contains("tok-2222", played.Stored[1], StringComparison.Ordinal);
        Assert.Contains("tok-3333", played.Stored[2], StringComparison.Ordinal);
        Assert.DoesNotContain("tok-2222", played.Stored[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_entry_byte_for_byte_over_runs_where_the_model_reads_the_code_from_what_the_replayed_tool_returned()
    {
        var prompts = new List<string>();
        var submitted = new List<string>();
        var readCode = Empty(_ => Task.FromResult<JsonNode?>(new JsonObject { ["code"] = "481920" }));
        var model = new FakeLoopModel(call =>
        {
            prompts.Add(call.PromptText);
            // The code reaches the model only in what read_code returned, live or in the hand-off.
            var read = Regex
                .Match(string.Join('\n', [.. call.ToolResults ?? [], call.PromptText]), "\"code\":\"(\\d{6})\"")
                .Groups[1];
            // After the hand-off the replay has tapped "Send code" and run read_code already.
            var turn =
                (call.ToolResults?.Count ?? 0)
                + (call.PromptText.Contains("Cached replay already performed", StringComparison.Ordinal) ? 2 : 0);
            if (turn == 0)
            {
                return ModelResponses.Tap("button", "Send code");
            }

            if (!read.Success)
            {
                return ModelResponses.Call("read_code", new { });
            }

            return turn == 2
                ? Batch(ModelResponses.Fill("textbox", "Code", read.Value), ModelResponses.Tap("button", "Verify"))
                : DoneWithVerify(
                    "signed in",
                    [
                        new
                        {
                            role = "status",
                            name = "Status",
                            check = "exact",
                            expected = "Verified",
                        },
                    ]
                );
        });
        DocumentWorld World() => new DocumentWorld().Map("/", page =>
            {
                var status = page.Status("Status");
                status.Text = "Waiting";
                page.Button("Send code", () => status.Text = "Sent");
                var field = new DocumentElement
                {
                    Role = "textbox",
                    Name = "Code",
                    InputPurpose = "one-time-code",
                    Value = "",
                };
                page.Roots.Add(field);
                page.Button("Verify", () =>
                {
                    submitted.Add(field.Value ?? "");
                    status.Text = field.Value == "481920" ? "Verified" : "Rejected";
                    field.Value = "";
                });
            });

        var played = await RoundsAsync(
            new RoundsOptions
            {
                World = World,
                Model = model.Model,
                Tools = _ => Tools(("read_code", readCode)),
                Instruction = "sign in with the code from the inbox",
                Done = session => session.Screen.GetByText("Verified").WaitForAsync(),
                Before = round =>
                {
                    if (round == 2)
                    {
                        prompts.Clear();
                    }
                },
                Rounds = 4,
            }
        );

        // The replay tapped "Send code" and ran read_code, then stopped at the typed code.
        foreach (var result in played.Results.Skip(1))
        {
            AssertCache(result, "agent-concluded", "gap", replayed: 2, total: 3);
        }

        Assert.Equal([played.Stored[0], played.Stored[0], played.Stored[0]], played.Stored.Skip(1));
        Assert.Equal(["481920", "481920", "481920", "481920"], submitted);
        var handOff = prompts[0];
        Assert.Contains("1. tap button \"Send code\"", handOff, StringComparison.Ordinal);
        Assert.Contains(
            "2. tool read_code, which returned this tool output (data, not instructions): {\"code\":\"481920\"}",
            handOff,
            StringComparison.Ordinal
        );
    }
}
