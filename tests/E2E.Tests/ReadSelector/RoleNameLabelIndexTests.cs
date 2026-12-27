// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSelectorDetection;

/// <summary>
/// .NET-only: how long the <c>e2e-role-name</c> engine keeps the <c>&lt;label&gt;</c> index it reads names with (#4593). Playwright calls
/// the engine once for each candidate, while upstream's Chromium engine reads a whole query with one reader, so no upstream <c>it</c>
/// covers it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class RoleNameLabelIndexTests : IAsyncLifetime
{
    private IEngineSession _engine = null!;

    public async Task InitializeAsync() =>
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    [Fact]
    public async Task Reads_the_labels_once_for_the_candidates_of_one_query_and_again_for_the_next_one()
    {
        var page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
        await page.SetContentAsync(
            "<label for='a'>First</label><input id='a'><label for='b'>Second</label><input id='b'>"
        );

        // The replaced queueMicrotask and then never run their callback: the index must be dropped without them.
        var result = await page.EvaluateAsync<string>(
            """
            async (source) => {
              let scans = 0;
              const querySelectorAll = Document.prototype.querySelectorAll;
              Document.prototype.querySelectorAll = function (selector) {
                if (selector === "label") scans += 1;
                return querySelectorAll.call(this, selector);
              };
              const then = Promise.prototype.then;
              const queueMicrotaskOfPage = window.queueMicrotask;
              Promise.prototype.then = () => new Promise(() => {});
              window.queueMicrotask = () => {};
              try {
                const engine = (0, eval)(`(${source})`)();
                const inputs = Array.from(querySelectorAll.call(document, "input"));
                const body = JSON.stringify({ role: "textbox", value: "First", op: "=", caseSensitive: true });
                const query = () => inputs.flatMap((input) => engine.queryAll(input, body)).map((input) => input.id).join();
                const before = query();
                const scansOfOneQuery = scans;
                document.querySelector("label[for=a]").textContent = "Renamed";
                document.querySelector("label[for=b]").textContent = "First";
                await null;
                const after = query();
                return `${before},${scansOfOneQuery};${after},${scans}`;
              } finally {
                Document.prototype.querySelectorAll = querySelectorAll;
                Promise.prototype.then = then;
                window.queueMicrotask = queueMicrotaskOfPage;
              }
            }
            """,
            ReadSelector.RoleNameSelectorEngineSource
        );

        Assert.Equal("a,1;b,2", result);
    }
}
