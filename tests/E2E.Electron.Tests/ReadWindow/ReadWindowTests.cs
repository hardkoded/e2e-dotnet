// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.ReadWindow;

/// <summary>
/// .NET-only: upstream has no <c>it</c> for the address of a read. The port takes <c>RawRead.Url</c> from the DOM snapshot's own
/// <c>documentURL</c>, where upstream reads the page's address after the read (so a navigation could pair a tree with another document's
/// address, which the publication check of a local file reads).
/// </summary>
public sealed class ReadWindowTests
{
    private static readonly JsonNode s_capture = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sign-in.json"))
    )!;

    private static async Task<RawRead> ReadAsync(string pageAddress, Action<JsonObject>? change = null)
    {
        var snapshot = s_capture["snapshot"]!.DeepClone().AsObject();
        change?.Invoke(snapshot["documents"]![0]!.AsObject());
        var transport = new ScriptedTransport(
            (method, _) =>
                method switch
                {
                    "Accessibility.getFullAXTree" => new JsonObject
                    {
                        ["nodes"] = s_capture["ax"]!.DeepClone(),
                    }.ToJsonString(),
                    "DOMSnapshot.captureSnapshot" => snapshot.ToJsonString(),
                    "Page.getLayoutMetrics" => s_capture["metrics"]!.ToJsonString(),
                    _ => "{}",
                }
        );
        var connection = new Cdp.Connection(transport);
        var page = new PageTarget("target", connection.Root, pageAddress);
        return await Locate.ReadWindowAsync(new DevTools(), new AppWindow(page, 1));
    }

    [Fact]
    public async Task Takes_the_address_of_a_read_from_the_document_the_snapshot_is_of_not_from_the_page()
    {
        var snapshot = s_capture["snapshot"]!;
        var strings = snapshot["strings"]!.AsArray();
        var documentUrl = strings[snapshot["documents"]![0]!["documentURL"]!.GetValue<int>()]!.GetValue<string>();

        var read = await ReadAsync("file:///outside/the/app.html");

        Assert.Equal(documentUrl, read.Url);
    }

    [Fact]
    public async Task Fails_a_read_whose_snapshot_has_no_document_address()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            ReadAsync("file:///app/index.html", document => document.Remove("documentURL"))
        );

        Assert.Contains("no address", error.Message, StringComparison.Ordinal);
    }
}
