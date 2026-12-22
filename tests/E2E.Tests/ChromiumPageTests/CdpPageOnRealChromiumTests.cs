// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.ChromiumPageTests;

/// <summary>
/// <c>describe('CdpPage on real Chromium')</c> of upstream's <c>chromium-page.test.ts</c>. The other cases drive upstream's own CDP page,
/// which the port does not have; this one runs through the public API. The directory is not <c>ChromiumPage</c>, which is a fixture class here.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class CdpPageOnRealChromiumTests
{
    private const string Body = """
        <h1>Orders</h1>
        <input id="upload" type="file">
        <div id="src" draggable="true" ondragstart="event.dataTransfer.setData('text', 'x')">Card</div>
        <div id="dst" ondragover="event.preventDefault()" ondrop="this.dataset.dropped = 'yes'">Bin</div>
        <div id="list" style="height: 100px; overflow: auto"><div style="height: 600px">Rows</div></div>
        """;

    [Fact]
    public async Task Uploads_payloads_drags_with_HTML_drag_events_scrolls_to_an_edge_and_measures_the_viewport()
    {
        await RunWithScreenAsync(Body, async session =>
        {
            var upload = session.Web().Locator("#upload");
            Task<T?> EvaluateAsync<T>(string expression) => session.Web().EvaluateAsync<T>(expression);
            (string Name, string Type)[] uploads =
            [
                ("june.csv", "text/csv"),
                ("june.unknownext", "application/octet-stream"),
                ("boundary.geojson", "application/geo+json"),
                ("setup.exe", "application/octet-stream"),
            ];
            foreach (var (name, type) in uploads)
            {
                await upload.SetInputFilesAsync([new FilePayload(name, "", Encoding.UTF8.GetBytes("id"))]);
                Assert.Equal(
                    (name, type),
                    (name, await EvaluateAsync<string>("document.querySelector(\"#upload\").files[0].type"))
                );
            }

            await upload.SetInputFilesAsync([new FilePayload("a.txt", "text/plain", Encoding.UTF8.GetBytes("hi"))]);
            Assert.Equal("a.txt", await EvaluateAsync<string>("document.querySelector(\"#upload\").files[0].name"));
            await EvaluateAsync<object>("() => { globalThis.keptFiles = document.querySelector(\"#upload\").files; }");
            await upload.SetInputFilesAsync([]);
            var kept = await EvaluateAsync<int[]>(
                "[globalThis.keptFiles.length, document.querySelector(\"#upload\").files.length]"
            );
            Assert.Equal([1, 0], kept!);
            await session.Web().Locator("#src").DragToAsync(session.Web().Locator("#dst"));
            Assert.Equal("yes", await EvaluateAsync<string>("document.querySelector(\"#dst\").dataset.dropped"));
            await session.Web().Locator("#list").ScrollToAsync(ScrollEdge.Bottom);
            Assert.True(await EvaluateAsync<double>("document.querySelector(\"#list\").scrollTop") > 400);
            await Expect.That(session.Screen.GetByRole("heading", "Orders")).ToBeInViewportAsync();
        });
    }
}
