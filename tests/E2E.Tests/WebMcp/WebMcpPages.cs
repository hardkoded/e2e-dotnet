// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.WebMcp;

/// <summary>The testbed pages of upstream's <c>webmcp.test.ts</c>.</summary>
internal static class WebMcpPages
{
    /// <summary>A page that registers four tools, and one more when <c>registerLate()</c> is called.</summary>
    public const string Tools = """
        <!doctype html>
        <title>tools</title>
        <script>
          const context = document.modelContext ?? navigator.modelContext;
          context?.registerTool({
            name: 'add',
            description: 'Adds two numbers',
            inputSchema: { type: 'object', properties: { a: { type: 'number' }, b: { type: 'number' } }, required: ['a', 'b'] },
            annotations: { readOnlyHint: true },
            execute: async ({ a, b }) => ({ content: [{ type: 'text', text: String(a + b) }] }),
          });
          context?.registerTool({
            name: 'rename',
            description: 'Renames the page',
            inputSchema: { type: 'object', properties: { title: { type: 'string' } } },
            execute: async ({ title = 'untitled' }) => { document.title = title; return { content: [{ type: 'text', text: 'renamed' }] }; },
          });
          context?.registerTool({
            name: 'refuse',
            description: 'Always throws',
            inputSchema: { type: 'object' },
            execute: async () => { throw new Error('not today'); },
          });
          context?.registerTool({
            name: 'echo',
            description: 'Says what kind of input it got and resolves with nothing when asked to',
            inputSchema: {},
            execute: async (input) => (input?.silent ? undefined : { content: [{ type: 'text', text: input === null ? 'null' : typeof input }] }),
          });
          window.registerLate = () => context?.registerTool({
            name: 'late', description: 'Registered after load', inputSchema: { type: 'object' },
            execute: async () => ({ content: [{ type: 'text', text: 'late' }] }),
          });
        </script>
        """;

    /// <summary>A page whose tool says whether it runs with the transient user activation a person's input gives.</summary>
    public const string Activation = """
        <!doctype html>
        <title>activation</title>
        <script>
          const context = document.modelContext ?? navigator.modelContext;
          context?.registerTool({
            name: 'activation', description: 'Says whether the page has user activation', inputSchema: { type: 'object' },
            execute: async () => ({ content: [{ type: 'text', text: String(navigator.userActivation.isActive) }] }),
          });
        </script>
        """;

    /// <summary>The messages of the throwing tools of <see cref="Odd"/>: text an engine would otherwise read as the browser's own report.</summary>
    public static readonly IReadOnlyDictionary<string, string> BrowserLikeMessages = new Dictionary<string, string>
    {
        ["closed"] = "Target closed",
        ["destroyed"] = "Execution context was destroyed, most likely because of a navigation",
        ["disabled"] = "WebMCP is not enabled",
    };

    /// <summary>A page whose tools resolve with values that are not plain JSON, some of which JSON cannot hold at all, and tools that throw what a browser would say.</summary>
    public static readonly string Odd =
        """
            <!doctype html>
            <title>odd</title>
            <script>
              const context = document.modelContext ?? navigator.modelContext;
              const cycle = {};
              cycle.self = cycle;
              const values = [
                ['date', () => new Date(0)], ['bigint', () => 1n], ['nan', () => NaN], ['number', () => 42], ['text', () => 'done'], ['jsonText', () => '42'],
                ['inside', () => ({ at: new Date(0), ratio: NaN })], ['bigintInside', () => ({ total: 1n })], ['cycle', () => cycle],
              ];
              for (const [name, value] of values) {
                context?.registerTool({ name, description: 'Resolves with a ' + name, inputSchema: { type: 'object' }, execute: async () => value() });
              }
              context?.registerTool({
                name: 'sparse', description: 'Resolves with undefined inside', inputSchema: { type: 'object' },
                execute: async () => ({ ok: true, detail: undefined, none: null, list: [1, undefined, { gone: undefined }] }),
              });
              for (const [name, text] of Object.entries(
            """
        + System.Text.Json.JsonSerializer.Serialize(BrowserLikeMessages)
        + """
            )) {
                context?.registerTool({ name, description: 'Throws ' + text, inputSchema: { type: 'object' }, execute: async () => { throw new Error(text); } });
              }
            </script>
            """;

    public const string Plain = "<!doctype html><title>plain</title><p>no tools here</p>";

    /// <summary>A second tab's page with its own distinct tool, for verifying background-tab routing.</summary>
    public const string SecondTab = """
        <!doctype html>
        <title>second</title>
        <script>
          const context = document.modelContext ?? navigator.modelContext;
          context?.registerTool({
            name: 'multiply',
            description: 'Multiplies two numbers',
            inputSchema: { type: 'object', properties: { a: { type: 'number' }, b: { type: 'number' } }, required: ['a', 'b'] },
            execute: async ({ a, b }) => ({ content: [{ type: 'text', text: String(a * b) }] }),
          });
        </script>
        """;

    /// <summary>A page whose tools act and then never answer: one navigates away, one changes the title and hangs.</summary>
    public const string Acting = """
        <!doctype html>
        <title>acting</title>
        <script>
          const context = document.modelContext ?? navigator.modelContext;
          context?.registerTool({
            name: 'leave', description: 'Goes to another page', inputSchema: { type: 'object' },
            execute: async () => { location.href = '/plain'; await new Promise(() => {}); },
          });
          context?.registerTool({
            name: 'stall', description: 'Renames the page and never answers', inputSchema: { type: 'object' },
            execute: async () => { document.title = 'stalled'; await new Promise(() => {}); },
          });
        </script>
        """;

    /// <summary>
    /// A page whose tool answers first and then sends the page to a copy of itself, which the server is slow to send, as a checkout does when a tool
    /// starts a session and sets its cookie. Each copy registers its tools from a script the server is slow to send too, as a page's bundle does, so a
    /// copy lists its tools only once it has loaded. Its frame, like a checkout's payment frame, detaches before the main frame commits the copy.
    /// </summary>
    public const string Reloading = """
        <!doctype html>
        <title>reloading</title>
        <script src="/reloading.js"></script>
        <iframe srcdoc="<p>frame</p>"></iframe>
        """;

    /// <summary>Only the replacement document registers ping, so the original cannot satisfy either assertion.</summary>
    public const string ReloadingScript = """
        const context = document.modelContext ?? navigator.modelContext;
        context?.registerTool({
          name: 'restart', description: 'Reloads the page once it has answered', inputSchema: { type: 'object' },
          execute: async () => {
            // Firefox can finish the next listing before navigation commits. Keep it in flight until the document is replaced.
            context.getTools = () => new Promise(() => {});
            setTimeout(() => { location.href = '/reloading?slow'; }, 0);
            return { content: [{ type: 'text', text: 'reloading' }] };
          },
        });
        if (location.search === '?slow') {
          context?.registerTool({
            name: 'ping', description: 'Answers pong', inputSchema: { type: 'object' },
            execute: async () => ({ content: [{ type: 'text', text: 'pong' }] }),
          });
        }
        """;

    /// <summary>How long the server takes to send the reloading page's copy, and the script that registers its tools.</summary>
    public const int SlowReloadMs = 300;

    /// <summary>A page and a frame inside it that each register a tool.</summary>
    public const string Framed = """
        <!doctype html>
        <title>framed</title>
        <script>
          (document.modelContext ?? navigator.modelContext)?.registerTool({
            name: top === self ? 'cart' : 'gift', description: 'Shows the total', inputSchema: { type: 'object' },
            execute: async () => ({ content: [{ type: 'text', text: '20' }] }),
          });
          if (top === self) document.write('<iframe src="/framed"></iframe>');
        </script>
        """;
}
