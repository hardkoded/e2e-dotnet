// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.ChromiumServices;

/// <summary>
/// <c>describe('direct Chromium services')</c> of <c>chromium-services.test.ts</c>, the IndexedDB snapshot cases of e2e-inc/e2e#3274.
/// Upstream builds them on its CDP <c>exportStorageState</c> and <c>importStorageState</c>, which the port does not have: its web engine
/// drives Chromium through Playwright. These tests feed the snapshot such an export writes to <c>RestoreStateAsync</c>, so only the
/// Playwright restore half runs; each is <c>Partial_</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class DirectChromiumServicesTests
{
    private const string Page = "<!DOCTYPE html><html><body><h1>idb</h1></body></html>";

    private static Task<IEngineSession> StartAsync(string url) =>
        new WebEngine(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );

    private static string Base64(params byte[] bytes) => Convert.ToBase64String(bytes);

    private static EngineStorageData Snapshot(string origin, JsonNode valueEncoded, int version = 1)
    {
        var record = new JsonObject { ["key"] = "key", ["valueEncoded"] = valueEncoded };
        var state = new JsonObject
        {
            ["cookies"] = new JsonArray(),
            ["origins"] = new JsonArray(
                new JsonObject
                {
                    ["origin"] = origin,
                    ["localStorage"] = new JsonArray(),
                    ["indexedDB"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "pw-compat",
                            ["version"] = 1,
                            ["stores"] = new JsonArray(
                                new JsonObject
                                {
                                    ["name"] = "views",
                                    ["autoIncrement"] = false,
                                    ["indexes"] = new JsonArray(),
                                    ["records"] = new JsonArray(record),
                                }
                            ),
                        }
                    ),
                }
            ),
        };
        return new EngineStorageData(
            Encoding.UTF8.GetBytes(
                new JsonObject
                {
                    ["format"] = "playwright-storage-state",
                    ["version"] = version,
                    ["state"] = state,
                }.ToJsonString()
            )
        );
    }

    private static JsonObject Entry(string key, JsonNode? value) => new() { ["k"] = key, ["v"] = value };

    [Fact]
    public async Task Partial_restores_Chromium_extended_IndexedDB_records_views_holes_invalid_dates_literal_hole_entries_through_Playwright_restoreStorage()
    {
        using var site = await TinySite.StartAsync(Page);
        var origin = site.Url.TrimEnd('/');
        var value = new JsonObject
        {
            ["id"] = 1,
            ["o"] = new JsonArray(
                Entry("ab", new JsonObject { ["id"] = 2, ["ab"] = new JsonObject { ["b"] = Base64(10, 20, 30, 40) } }),
                Entry(
                    "slice",
                    new JsonObject
                    {
                        ["id"] = 3,
                        ["ta"] = new JsonObject
                        {
                            ["k"] = "ui8",
                            ["buf"] = new JsonObject { ["ref"] = 2 },
                            ["o"] = 1,
                            ["l"] = 2,
                        },
                    }
                ),
                Entry("same", new JsonObject { ["ref"] = 3 }),
                Entry("badDate", new JsonObject { ["d"] = null }),
                Entry("status", "hole"),
                Entry(
                    "map",
                    new JsonObject { ["id"] = 4, ["m"] = new JsonArray(Entry("kind", "hole")) }
                ),
                Entry(
                    "sparse",
                    new JsonObject
                    {
                        ["id"] = 5,
                        ["a"] = new JsonArray("a", new JsonObject { ["v"] = "hole" }, "c"),
                    }
                )
            ),
        };

        await using var session = await StartAsync(site.Url);
        await session.RestoreStateAsync(Snapshot(origin, value, version: 2), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var readBack = await WebEngine
            .SurfaceOf(session)!
            .Page()
            .EvaluateAsync<JsonElement>(
                """
                () => new Promise((resolve, reject) => {
                  const open = indexedDB.open('pw-compat');
                  open.addEventListener('success', () => {
                    const req = open.result.transaction('views').objectStore('views').get('key');
                    req.addEventListener('success', () => {
                      const v = req.result;
                      resolve({
                        ab: [...new Uint8Array(v.ab)],
                        slice: [...v.slice],
                        same: [...v.same],
                        badDateIsNaN: v.badDate instanceof Date && Number.isNaN(v.badDate.getTime()),
                        status: v.status,
                        mapKind: v.map.get('kind'),
                        sparse: [v.sparse[0], v.sparse[1] ?? null, v.sparse[2]],
                        sparseLen: v.sparse.length,
                      });
                    });
                    req.addEventListener('error', () => reject(req.error));
                  });
                  open.addEventListener('error', () => reject(open.error));
                })
                """
            );

        // Playwright for .NET adds its own `$id` to an object it returns, so the fields are read one by one.
        string Field(string name) => readBack.GetProperty(name).GetRawText();
        Assert.Equal("[10,20,30,40]", Field("ab"));
        Assert.Equal("[20,30]", Field("slice"));
        Assert.Equal("[20,30]", Field("same"));
        Assert.Equal("true", Field("badDateIsNaN"));
        Assert.Equal("\"hole\"", Field("status"));
        Assert.Equal("\"hole\"", Field("mapKind"));
        Assert.Equal("""["a",null,"c"]""", Field("sparse"));
        Assert.Equal("3", Field("sparseLen"));
    }

    [Fact]
    public async Task Partial_rejects_unsupported_kinds_without_echoing_snapshot_text_invalid_Base64_bad_refs_null_offsets_and_misaligned_lengths_with_SESSION_INVALID()
    {
        using var site = await TinySite.StartAsync(Page);
        var origin = site.Url.TrimEnd('/');
        JsonObject Buf(params byte[] bytes) => new() { ["ab"] = new JsonObject { ["b"] = Base64(bytes) } };
        JsonObject Ta(string kind, JsonNode? buf, JsonNode? offset, JsonNode? length) =>
            new()
            {
                ["ta"] = new JsonObject
                {
                    ["k"] = kind,
                    ["buf"] = buf,
                    ["o"] = offset,
                    ["l"] = length,
                },
            };

        var buf4 = Buf(1, 2, 3, 4);
        var cases = new JsonNode[]
        {
            Ta("ui8", new JsonObject { ["ref"] = 999 }, 0, 2),
            Ta("ui8", new JsonObject { ["ref"] = 999, ["ab"] = buf4["ab"]!.DeepClone() }, 0, 2),
            new JsonObject
            {
                ["ta"] = new JsonObject
                {
                    ["k"] = "ui8",
                    ["buf"] = new JsonObject { ["ab"] = new JsonObject { ["b"] = "!" } },
                },
            },
            new JsonObject { ["ab"] = new JsonObject { ["b"] = null } },
            new JsonObject
            {
                ["ta"] = new JsonObject
                {
                    ["k"] = "ui8",
                    ["buf"] = new JsonObject { ["ab"] = new JsonObject { ["b"] = null } },
                },
            },
            Ta("ui16", Buf(1, 2, 3), 0, 3),
            Ta("ui8", buf4.DeepClone(), 2, 4),
            Ta("ui8", buf4.DeepClone(), null, null),
            new JsonObject { ["ta"] = new JsonObject { ["k"] = "ui8", ["b"] = "AQ@@ID" } },
        };

        await using var session = await StartAsync(site.Url);
        foreach (var value in cases)
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(Snapshot(origin, value.DeepClone()), CancellationToken.None)
            );
            Assert.Equal("SESSION_INVALID", error.Code);
        }

        var secretKind = new JsonObject
        {
            ["ta"] = new JsonObject { ["k"] = "secret-kind-token", ["b"] = Base64(1, 2) },
        };
        var dataView = new JsonObject { ["ta"] = new JsonObject { ["k"] = "dv", ["b"] = Base64(1, 2) } };
        var blob = new JsonObject
        {
            ["id"] = 1,
            ["blob"] = new JsonObject { ["b"] = Base64(1, 2), ["type"] = "application/octet-stream" },
        };
        foreach (var value in new JsonNode[] { secretKind, dataView, blob })
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(Snapshot(origin, value), CancellationToken.None)
            );
            Assert.Equal("SESSION_INVALID", error.Code);
            Assert.DoesNotContain("secret-kind-token", error.Message, StringComparison.Ordinal);
        }

        // Large valid Base64 payloads (8 MiB) validate without exhausting a stack.
        var large = new JsonObject
        {
            ["ab"] = new JsonObject { ["b"] = Convert.ToBase64String(new byte[8 * 1024 * 1024]) },
        };
        await session.RestoreStateAsync(Snapshot(origin, large), CancellationToken.None);
    }

    [Fact]
    public async Task Partial_reads_a_version_1_and_a_version_2_envelope_and_writes_version_2()
    {
        using var site = await TinySite.StartAsync(Page);
        await using var session = await StartAsync(site.Url);
        const string empty = """{"cookies":[],"origins":[]}""";
        foreach (var version in new[] { 1, 2 })
        {
            await session.RestoreStateAsync(
                new EngineStorageData(
                    Encoding.UTF8.GetBytes($$"""{"format":"playwright-storage-state","version":{{version}},"state":{{empty}}}""")
                ),
                CancellationToken.None
            );
        }

        var captured = JsonNode
            .Parse(Encoding.UTF8.GetString((await session.CaptureStateAsync(CancellationToken.None)).Data))!
            .AsObject();
        Assert.Equal(2, (int?)captured["version"]);
    }
}
