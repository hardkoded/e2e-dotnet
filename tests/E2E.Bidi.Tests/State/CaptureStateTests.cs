// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Bidi.Tests.State;

/// <summary>
/// Ported from <c>describe('captureState')</c> in upstream's <c>packages/bidi/tests/unit/state.test.ts</c>. A C# <see cref="EngineStorageData"/>
/// holds bytes where upstream's holds a <c>Blob</c> with a media type, so the <c>type</c> check is left out of the first <c>it</c>.
/// </summary>
public sealed class CaptureStateTests
{
    /// <summary>A browser that answers <c>storage.getCookies</c> with no cookies and each tab's storage read with <c>reads[context]</c>, an error when that is a string.</summary>
    private static Task<FakeBrowser> BrowserWith(IReadOnlyDictionary<string, string> reads, params string[] errors) =>
        FakeBrowser.StartAsync(command =>
        {
            if (command.Method == "storage.getCookies")
            {
                return FakeAnswer.Success("""{"cookies":[],"partitionKey":{}}""");
            }

            var context = command.Params.GetProperty("target").GetProperty("context").GetString()!;
            return errors.Contains(context) ? FakeAnswer.Error(reads[context]) : FakeAnswer.Success(reads[context]);
        });

    private static string StorageRead(string origin, params (string Key, string Value)[] entries)
    {
        static JsonObject Text(string value) => new() { ["type"] = "string", ["value"] = value };
        var pairs = new JsonArray();
        foreach (var (key, value) in entries)
        {
            pairs.Add(new JsonObject { ["type"] = "array", ["value"] = new JsonArray(Text(key), Text(value)) });
        }

        return new JsonObject
        {
            ["type"] = "success",
            ["realm"] = "r",
            ["result"] = new JsonObject
            {
                ["type"] = "array",
                ["value"] = new JsonArray(Text(origin), new JsonObject { ["type"] = "array", ["value"] = pairs }),
            },
        }.ToJsonString();
    }

    [Fact]
    public async Task Partial_Keeps_the_storage_of_each_http_s_origin_and_skips_an_opaque_one_and_a_tab_that_closed()
    {
        await using var browser = await BrowserWith(
            new Dictionary<string, string>
            {
                ["app"] = StorageRead("http://localhost:3000", ("token", "abc")),
                ["blank"] = StorageRead("null"),
                ["gone"] = "no such frame",
            },
            "gone"
        );
        var state = await E2E.Bidi.State.CaptureStateAsync(browser.Driver, "user", ["app", "blank", "gone"]);
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    """{"format":"e2e-bidi-storage","version":1,"data":{"cookies":[],"origins":[{"origin":"http://localhost:3000","localStorage":[["token","abc"]]}]}}"""
                ),
                JsonNode.Parse(Encoding.UTF8.GetString(state.Data))
            )
        );
    }

    [Fact]
    public async Task Fails_when_a_tabs_storage_cannot_be_read_rather_than_saving_a_session_without_it()
    {
        const string Thrown =
            """{"type":"exception","realm":"r","exceptionDetails":{"text":"SecurityError","columnNumber":0,"lineNumber":0,"stackTrace":{"callFrames":[]},"exception":{"type":"error"}}}""";
        await using (var thrown = await BrowserWith(new Dictionary<string, string> { ["app"] = Thrown }))
        {
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                E2E.Bidi.State.CaptureStateAsync(thrown.Driver, "user", ["app"])
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
        }

        await using var failed = await BrowserWith(new Dictionary<string, string> { ["app"] = "unknown error" }, "app");
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            E2E.Bidi.State.CaptureStateAsync(failed.Driver, "user", ["app"])
        );
        Assert.Matches("unknown error", failure.Message);
    }
}
