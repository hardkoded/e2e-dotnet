// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.WebEngineState;

/// <summary>
/// <c>captureState</c> and <c>restoreState</c> of the web engine's session (<c>web/src/surface.ts</c>). These are .NET-only tests:
/// upstream's one test of them is ported as <c>WebEngineLifecycleTests</c>, and the rest reach them only through its runner's setup sessions,
/// which the port does not have.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebEngineStateTests
{
    private static Task<IEngineSession> StartAsync(string url) =>
        new WebEngine(new WebEngineOptions()).StartAsync(
            new EngineStartOptions { BaseUrl = url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );

    private static async Task<string?> PlanAsync(IEngineSession session)
    {
        var observation = await session.ObserveAsync(CancellationToken.None);
        return Flatten(observation.Roots).FirstOrDefault(node => node.Role == "button")?.Name;
    }

    private static IEnumerable<SemanticNode> Flatten(IEnumerable<SemanticNode> nodes) =>
        nodes.SelectMany(node => new[] { node }.Concat(Flatten(node.Children ?? [])));

    [Fact]
    public async Task Captures_and_restores_IndexedDB_with_the_storage()
    {
        const string idbPage = """
            <!DOCTYPE html>
            <html><body>
            <button type="button" id="v">idb:loading</button>
            <script>
              const open = indexedDB.open("app", 1);
              open.onupgradeneeded = () => open.result.createObjectStore("kv");
              open.onsuccess = () => {
                const db = open.result;
                if (location.search === "?set") db.transaction("kv", "readwrite").objectStore("kv").put("pro", "plan");
                const read = db.transaction("kv").objectStore("kv").get("plan");
                read.onsuccess = () => { document.getElementById("v").textContent = "idb:" + (read.result ?? "none"); };
              };
            </script>
            </body></html>
            """;
        using var site = await TinySite.StartAsync(idbPage);
        EngineStorageData state;
        await using (var saving = await StartAsync(site.Url))
        {
            await saving.OpenAsync(site.Url + "/?set", CancellationToken.None);
            await EventuallyAsync(saving, "idb:pro");
            state = await saving.CaptureStateAsync(CancellationToken.None);
        }

        await using var fresh = await StartAsync(site.Url);
        await fresh.RestoreStateAsync(state, CancellationToken.None);
        await fresh.OpenAsync(site.Url, CancellationToken.None);
        await EventuallyAsync(fresh, "idb:pro");
    }

    private static async Task EventuallyAsync(IEngineSession session, string expected)
    {
        string? actual = null;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            actual = await PlanAsync(session);
            if (actual == expected)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Equal(expected, actual);
    }

    /// <summary>The storage bytes a web <c>storage.get</c> returns for <paramref name="state"/>: a versioned JSON envelope.</summary>
    private static EngineStorageData Stored(
        JsonNode? state,
        string format = "playwright-storage-state",
        int version = 1
    ) =>
        new(
            Encoding.UTF8.GetBytes(
                new JsonObject
                {
                    ["format"] = format,
                    ["version"] = version,
                    ["state"] = state?.DeepClone(),
                }.ToJsonString()
            )
        );

    [Fact]
    public async Task Refuses_a_state_Playwright_rejects_with_an_engine_error()
    {
        await using var session = await StartAsync("http://127.0.0.1:1/");
        var cookie = new JsonObject { ["name"] = "a" };
        var state = new JsonObject { ["cookies"] = new JsonArray(cookie), ["origins"] = new JsonArray() };

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.RestoreStateAsync(Stored(state), CancellationToken.None)
        );
        Assert.NotEmpty(error.Code);
    }

    [Fact]
    public async Task Refuses_a_cancelled_token()
    {
        await using var session = await StartAsync("http://127.0.0.1:1/");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.Equal(
            "CANCELLED",
            (await Assert.ThrowsAsync<EngineException>(() => session.CaptureStateAsync(cancelled.Token))).Code
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.RestoreStateAsync(
                Stored(new JsonObject { ["cookies"] = new JsonArray(), ["origins"] = new JsonArray() }),
                cancelled.Token
            )
        );
    }

    [Theory]
    [InlineData("other-format", 1, "unsupported storage format other-format@1")]
    [InlineData("playwright-storage-state", 2, "unsupported storage format playwright-storage-state@2")]
    public async Task Refuses_a_state_of_another_format_or_version(string format, int version, string message)
    {
        await using var session = await StartAsync("http://127.0.0.1:1/");

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.RestoreStateAsync(Stored(new JsonObject(), format, version), CancellationToken.None)
        );
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public async Task Refuses_stored_bytes_that_are_not_JSON()
    {
        await using var session = await StartAsync("http://127.0.0.1:1/");

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.RestoreStateAsync(new EngineStorageData(Encoding.UTF8.GetBytes("not json")), CancellationToken.None)
        );
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Equal("the stored browser storage is not JSON", error.Message);
    }

    [Fact]
    public async Task Refuses_stored_state_that_is_not_a_storage_state_object_so_a_string_is_never_read_as_a_path()
    {
        await using var session = await StartAsync("http://127.0.0.1:1/");

        foreach (
            var state in new JsonNode?[]
            {
                System.Text.Json.Nodes.JsonValue.Create("/etc/passwd"),
                new JsonObject { ["cookies"] = new JsonArray() },
                null,
            }
        )
        {
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                session.RestoreStateAsync(Stored(state), CancellationToken.None)
            );
            Assert.Equal("INVALID_STATE", error.Code);
            Assert.Equal("the stored storage is not a storage-state object", error.Message);
        }
    }
}
