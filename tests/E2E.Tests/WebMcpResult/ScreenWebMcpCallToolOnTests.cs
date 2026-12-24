// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.WebMcpResult;

/// <summary>
/// Upstream's <c>describe.each(...)('screen.webMcp.callTool on $browser')</c> (<c>packages/web/tests/unit/webmcp-result.test.ts</c>): how a result is read
/// from its text, over a browser that answers with the value (Firefox's <c>invokeTool</c>) and over one that answers with text (Chromium's
/// <c>executeTool</c>). Upstream stubs <c>document.modelContext</c> in the test process and runs the in-page function there; the in-page function of the port is
/// source text, so each page here installs the same stubs as its own <c>modelContext</c> and the call runs in a real page.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScreenWebMcpCallToolOnTests : IAsyncLifetime
{
    /// <summary>What each tool's <c>execute</c> resolves with, and the two <c>modelContext</c>s over them.</summary>
    private const string Stubs = """
        <!doctype html><title>stubs</title>
        <script>
          const cycle = {};
          cycle.self = cycle;
          const RESULTS = {
            object: { ok: true, detail: undefined, none: null, list: [1, undefined] },
            date: new Date(0),
            inside: { at: new Date(0), ratio: Number.NaN },
            number: 42,
            bigint: 1n,
            nan: Number.NaN,
            text: 'done',
            jsonText: '42',
            nothing: undefined,
            function: () => 1,
            bigintInside: { total: 1n },
            cycle,
          };
          const listed = Object.keys(RESULTS).map((name) => ({ name, description: name }));
          // Firefox's modelContext: a call resolves with the value the tool resolved with.
          const valueContext = {
            getTools: async () => listed,
            invokeTool: async (name) => RESULTS[name],
          };
          // Chromium's modelContext: a call resolves with text, and rejects with a fixed message when the result has no JSON.
          const textContext = {
            getTools: async () => listed,
            executeTool: async (tool) => {
              const value = RESULTS[tool.name];
              if (typeof value !== 'object' || value === null) return typeof value === 'function' ? 'undefined' : String(value);
              try {
                return JSON.stringify(value);
              } catch {
                throw new Error('Tool execution failed.');
              }
            },
          };
          Object.defineProperty(document, 'modelContext', { value: location.pathname === '/value' ? valueContext : textContext, configurable: true });
        </script>
        """;

    private TinySite _site = null!;
    private string _artifacts = "";

    public async Task InitializeAsync()
    {
        _artifacts = Directory.CreateTempSubdirectory("e2e-webmcp-result-").FullName;
        // `localhost`, not the address: WebMCP needs a secure context, which localhost is.
        _site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Stubs), "localhost");
    }

    public Task DisposeAsync()
    {
        _site.Dispose();
        Directory.Delete(_artifacts, recursive: true);
        return Task.CompletedTask;
    }

    /// <summary>The browsers upstream runs over: one that answers with the value, one that answers with text.</summary>
    public static TheoryData<string> Browsers() => ["/value", "/text"];

    /// <summary><c>screen.webMcp</c> over a page whose <c>modelContext</c> is the stub the path names.</summary>
    private async Task<(IEngineSession Session, E2E.Engine.WebMcp WebMcp)> WebMcpOverAsync(string path)
    {
        var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions
            {
                BaseUrl = _site.Url,
                ArtifactsDir = _artifacts,
                ActionTimeout = TimeSpan.FromSeconds(30),
            },
            CancellationToken.None
        );
        try
        {
            var context = OperationContext.Test with { Timeout = TimeSpan.FromSeconds(30) };
            await session.OpenAsync(_site.Url.TrimEnd('/') + path, context, CancellationToken.None);
            var screen = new Screen(
                _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
                (_, _, _) => Task.CompletedTask,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1)
            );
            var members = (WebScreenMembers)
                ((IEngine)new WebEngineAdapter(headless: true)).ScreenMembers!(
                    session,
                    new EngineFixtureContext(screen, () => context)
                );
            return (session, members.WebMcp);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reads_the_result_from_its_text(string browser)
    {
        var (session, webMcp) = await WebMcpOverAsync(browser);
        await using var _ = session;
        var results = new List<string>();
        foreach (
            var tool in new[]
            {
                "object",
                "date",
                "inside",
                "number",
                "bigint",
                "nan",
                "text",
                "jsonText",
                "nothing",
                "function",
            }
        )
        {
            results.Add(tool + "=" + (await webMcp.CallToolAsync(tool)).GetRawText());
        }

        Assert.Equal(
            [
                """object={"ok":true,"none":null,"list":[1,null]}""",
                "date=\"1970-01-01T00:00:00.000Z\"",
                """inside={"at":"1970-01-01T00:00:00.000Z","ratio":null}""",
                "number=42",
                "bigint=1",
                "nan=\"NaN\"",
                "text=\"done\"",
                "jsonText=42",
                "nothing=null",
                "function=null",
            ],
            results
        );
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Fails_a_call_whose_result_JSON_cannot_hold(string browser)
    {
        var (session, webMcp) = await WebMcpOverAsync(browser);
        await using var _ = session;
        foreach (var tool in new[] { "bigintInside", "cycle" })
        {
            var failure = await Assert.ThrowsAnyAsync<E2EException>(() => webMcp.CallToolAsync(tool));
            Assert.Equal("ACTION_FAILED", failure.Code);
        }
    }
}
