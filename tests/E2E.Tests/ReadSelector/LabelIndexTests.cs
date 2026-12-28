// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSelectorDetection;

/// <summary>
/// .NET-only: how long our selector engines keep the <c>&lt;label&gt;</c> index they read labels with (#4593, #4667). Playwright calls
/// an engine once for each root, while upstream's Chromium engine reads a whole query with one reader, so no upstream <c>it</c>
/// covers it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class LabelIndexTests : IAsyncLifetime
{
    private const string Rows =
        "<div><label for='a'>First</label><input id='a'></div><div><label for='b'>Second</label><input id='b'></div>";

    // Runs `query`, which returns a string, then renames the labels and runs it again, counting the scans for labels. The replaced
    // queueMicrotask and then never run their callback: the index must be dropped without them.
    private const string CountScans = """
        async ([source, queryBody]) => {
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
            const query = new Function("engine", "inputs", queryBody).bind(null, engine, inputs);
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
        """;

    private IEngineSession _engine = null!;

    public async Task InitializeAsync() =>
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    [Fact]
    public async Task Reads_the_labels_once_for_the_candidates_of_one_query_and_again_for_the_next_one()
    {
        var result = await CountScansAsync(
            ReadSelector.RoleNameSelectorEngineSource,
            """
            const body = JSON.stringify({ role: "textbox", value: "First", op: "=", caseSensitive: true });
            return inputs.flatMap((input) => engine.queryAll(input, body)).map((input) => input.id).join();
            """
        );

        Assert.Equal("a,1;b,2", result);
    }

    [Fact]
    public async Task Reads_the_labels_once_for_the_matches_of_one_read_and_again_for_the_next_one()
    {
        var result = await CountScansAsync(
            ReadSelector.ReadSelectorEngineSource,
            """
            const token = "t";
            const body = JSON.stringify({ token, testIdAttribute: "data-testid" });
            for (const input of inputs) engine.queryAll(input, body);
            return inputs.map((input) => input[Symbol.for("e2e.locate.reads")].get(token).labels.join()).join("+");
            """
        );

        Assert.Equal("First+Second,1;Renamed+First,2", result);
    }

    [Fact]
    public async Task Reads_the_labels_once_for_the_roots_of_one_label_query_and_again_for_the_next_one()
    {
        var result = await CountScansAsync(
            LabelSelector.ExactLabelSelectorEngineSource,
            """
            const body = JSON.stringify({ value: "First", testIdAttribute: "data-testid" });
            return inputs.flatMap((input) => engine.queryAll(input.parentElement, body)).map((input) => input.id).join();
            """
        );

        Assert.Equal("a,1;b,2", result);
    }

    [Fact]
    public async Task Reads_the_labels_once_for_the_handles_of_one_read()
    {
        var page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
        await page.SetContentAsync(Rows);

        var result = await page.EvaluateAsync<string>(
            """
            (source) => {
              let scans = 0;
              const querySelectorAll = Document.prototype.querySelectorAll;
              Document.prototype.querySelectorAll = function (selector) {
                if (selector === "label") scans += 1;
                return querySelectorAll.call(this, selector);
              };
              try {
                const elements = Array.from(querySelectorAll.call(document, "input"));
                const reads = (0, eval)(`(${source})`)(elements[0], { elements, testIdAttribute: "data-testid" });
                return `${reads.map((read) => read.labels.join()).join("+")},${scans}`;
              } finally {
                Document.prototype.querySelectorAll = querySelectorAll;
              }
            }
            """,
            ReadSelector.ReadElementsFunction
        );

        Assert.Equal("First+Second,1", result);
    }

    private async Task<string> CountScansAsync(string source, string queryBody)
    {
        var page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
        await page.SetContentAsync(Rows);
        return await page.EvaluateAsync<string>(CountScans, new[] { source, queryBody });
    }
}
