// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Bidi.Tests.StateRestore;

/// <summary>
/// Ported from <c>describe('restoreState')</c> in upstream's <c>packages/bidi/tests/unit/state-restore.test.ts</c>. Upstream runs the sent
/// page function in <c>node:vm</c>; here it runs in <see cref="JsPage"/>. The fake browser answers each command with the result shape the
/// library parses, where upstream's untyped connection takes <c>{}</c>.
/// </summary>
public sealed class RestoreStateTests
{
    private static readonly StoredState Data = new(
        [],
        [new StoredOrigin("http://localhost:3000", [new KeyValuePair<string, string>("token", "secret-token")])]
    );

    /// <summary>Seed tabs that hand out <c>seed</c> and record which were closed.</summary>
    private sealed class SeedTabs : ISeedTabs
    {
        public List<string> Closed { get; } = [];

        public Task<string> OpenAsync() => Task.FromResult("seed");

        public Task CloseAsync(string context)
        {
            Closed.Add(context);
            return Task.CompletedTask;
        }
    }

    /// <summary>The result of a command that is not the test's concern.</summary>
    private static FakeAnswer Quiet(FakeCommand command) =>
        FakeAnswer.Success(
            command.Method switch
            {
                "session.subscribe" => """{"subscription":"s"}""",
                "network.addIntercept" => """{"intercept":"i"}""",
                "browsingContext.navigate" => """{"navigation":null,"url":"http://localhost:3000/"}""",
                _ => "{}",
            }
        );

    /// <summary>Runs a <c>script.callFunction</c> declaration the way a page at <paramref name="origin"/> would, against <paramref name="storage"/>.</summary>
    private static FakeAnswer RunInPage(FakeCommand sent, string origin, Dictionary<string, string> storage)
    {
        static JsonNode? Decode(JsonElement value) =>
            value.GetProperty("type").GetString() == "array"
                ? new JsonArray([.. value.GetProperty("value").EnumerateArray().Select(Decode)])
                : JsonValue.Create(value.GetProperty("value").GetString());

        var declaration = sent.Params.GetProperty("functionDeclaration").GetString()!;
        var arguments = new JsonArray([.. sent.Params.GetProperty("arguments").EnumerateArray().Select(Decode)]);
        using var page = new JsPage();
        page.Run(
            $$"""
            globalThis.location = { origin: {{JsonSerializer.Serialize(origin)}} };
            globalThis.__storage = new Map();
            globalThis.localStorage = { clear: () => __storage.clear(), setItem: (key, value) => void __storage.set(key, value) };
            """
        );
        var returned = page.Json($"({declaration})(...{arguments.ToJsonString()})");
        foreach (var entry in JsonNode.Parse(page.Json("[...__storage]"))!.AsArray())
        {
            storage[entry![0]!.GetValue<string>()] = entry[1]!.GetValue<string>();
        }

        return FakeAnswer.Success(
            returned is "true" or "false"
                ? $$$"""{"type":"success","realm":"r","result":{"type":"boolean","value":{{{returned}}}}}"""
                : """{"type":"success","realm":"r","result":{"type":"undefined"}}"""
        );
    }

    [Fact]
    public async Task Writes_the_saved_storage_into_the_saved_origins_page()
    {
        var storage = new Dictionary<string, string>();
        await using var browser = await FakeBrowser.StartAsync(sent =>
            sent.Method == "script.callFunction" ? RunInPage(sent, "http://localhost:3000", storage) : Quiet(sent)
        );
        var tabs = new SeedTabs();
        await E2E.Bidi.State.RestoreStateAsync(browser.Driver, "user", Data, tabs);
        Assert.Equal([new KeyValuePair<string, string>("token", "secret-token")], storage);
        Assert.Equal(["seed"], tabs.Closed);
    }

    [Fact]
    public async Task Writes_nothing_and_fails_when_loading_the_origin_ended_on_another_one()
    {
        var storage = new Dictionary<string, string>();
        await using var browser = await FakeBrowser.StartAsync(sent =>
            sent.Method == "script.callFunction" ? RunInPage(sent, "https://elsewhere.example", storage) : Quiet(sent)
        );
        var tabs = new SeedTabs();
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.Bidi.State.RestoreStateAsync(browser.Driver, "user", Data, tabs)
        );
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Contains("another origin", error.Message, StringComparison.Ordinal);
        Assert.Empty(storage);
        Assert.Equal(["seed"], tabs.Closed);
    }

    [Fact]
    public async Task Fails_the_seed_request_when_the_engine_cannot_answer_it_so_the_navigation_ends()
    {
        var navigation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        List<FakeCommand> sent = [];
        FakeBrowser? browser = null;
        browser = await FakeBrowser.StartAsync(async command =>
        {
            lock (sent)
            {
                sent.Add(command);
            }

            switch (command.Method)
            {
                case "browsingContext.navigate":
                    browser!.Emit(
                        "network.beforeRequestSent",
                        """{"context":"seed","isBlocked":true,"navigation":null,"redirectCount":0,"request":{"request":"r1","url":"http://localhost:3000/","method":"GET","headers":[],"cookies":[],"headersSize":0,"bodySize":0,"destination":"","initiatorType":null,"timings":{"timeOrigin":0,"requestTime":0,"redirectStart":0,"redirectEnd":0,"fetchStart":0,"dnsStart":0,"dnsEnd":0,"connectStart":0,"connectEnd":0,"tlsStart":0,"requestStart":0,"responseStart":0,"responseEnd":0}},"timestamp":0,"intercepts":["i"]}"""
                    );
                    await navigation.Task;
                    return FakeAnswer.Error("unknown error");
                case "network.provideResponse":
                    return FakeAnswer.Error("unsupported operation");
                case "network.failRequest":
                    navigation.TrySetResult();
                    return FakeAnswer.Success("{}");
                default:
                    return Quiet(command);
            }
        });
        await using var _ = browser;
        var tabs = new SeedTabs();
        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            E2E.Bidi.State.RestoreStateAsync(browser.Driver, "user", Data, tabs)
        );
        Assert.Matches("unknown error", error.Message);
        FakeCommand failed;
        lock (sent)
        {
            failed = sent.First(command => command.Method == "network.failRequest");
        }

        Assert.Equal("r1", failed.Params.GetProperty("request").GetString());
        Assert.Equal(["seed"], tabs.Closed);
    }
}
