// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using Core = E2E;

namespace E2E.Electron.Tests.AgentTyping;

/// <summary>
/// What <c>integration/agent-typing.test.ts</c> builds around its tests: <c>showing</c>, <c>typingAgent</c> and <c>launchApp</c> with a scripted
/// model for <c>agents</c>. A session on an app whose one window shows a page, opened through the public <c>Launch.LaunchAsync</c>.
/// .NET-only holder: the helpers of upstream's <c>app.ts</c> that C# has no module for.
/// </summary>
internal sealed class AgentTypingApp : IAsyncDisposable
{
    private const string Main = """
        const { app, BrowserWindow } = require('electron');
        app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('data:text/html,' + encodeURIComponent(process.env.E2E_PAGE)));
        """;

    private readonly string _directory;

    private AgentTypingApp(Core.Context context, string directory)
    {
        Context = context;
        _directory = directory;
    }

    public Core.Context Context { get; }

    public Core.Screen Screen => Context.Screen;

    /// <summary>The page of an app with one window that shows <paramref name="html"/>, with an output that lists every key the page receives. Upstream's <c>showing</c>.</summary>
    public static string Showing(string html) =>
        $$"""
            <title>Page</title>{{html}}<output></output><script>
                document.addEventListener('keydown', (event) => (document.querySelector('output').value += event.key), true);
              </script>
            """;

    /// <summary>Upstream's <c>launchApp(oneWindow(page), { agents: { default: { model } } })</c>, then <c>app.open()</c>.</summary>
    public static async Task<AgentTypingApp> OpenAsync(string page, ScriptedModel model)
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-electron-agent-typing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "main.js"), Main);
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            JsonSerializer.Serialize(new { name = "agent-typing-test", main = "main.js" })
        );
        Core.Context? context = null;
        try
        {
            var engine = ElectronEngine.Create(
                new ElectronOptions
                {
                    ExecutablePath = ElectronBinary.Binary(),
                    Env = new Dictionary<string, string> { ["E2E_PAGE"] = page },
                }
            );
            context = await Core
                .Launch.LaunchAsync(
                    engine,
                    new Core.LaunchOptions
                    {
                        App = new Core.LaunchApp { AppPath = "." },
                        Cwd = directory,
                        Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Model = model } },
                    }
                )
                .ConfigureAwait(false);
            await context.App.OpenAsync().ConfigureAwait(false);
            return new AgentTypingApp(context, directory);
        }
        catch
        {
            try
            {
                if (context is not null)
                {
                    await context.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                LaunchApp.RemoveDirectory(directory);
            }

            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Context.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            LaunchApp.RemoveDirectory(_directory);
        }
    }

    /// <summary>Runs <paramref name="focus"/> (a page function) in the window, has the agent type <paramref name="value"/>, and returns what the type tool answered. Upstream's <c>typeInto</c>.</summary>
    public async Task<string?> TypeIntoAsync(TypingAgent typing, string focus, string value, bool replace = false)
    {
        await Screen.Members<ElectronScreenMembers>().EvaluateAsync(focus, null).ConfigureAwait(false);
        typing.Values.Enqueue((value, replace));
        await Context.Agent.ActAsync("Type " + value).ConfigureAwait(false);
        return typing.Answers.Count == 0 ? null : typing.Answers[^1];
    }
}

/// <summary>
/// An AI SDK model whose every agent step calls the type tool with no target, then passes. Upstream's <c>typingAgent</c>: <see cref="Model"/>,
/// and the answers of the type tool it read back.
/// </summary>
internal sealed class TypingAgent
{
    private string? _pending;

    public TypingAgent()
    {
        Model = new ScriptedModel(Answer);
    }

    public ScriptedModel Model { get; }

    public Queue<(string Value, bool Replace)> Values { get; } = new();

    public List<string> Answers { get; } = [];

    private ModelResponse Answer(ModelRequest request)
    {
        var result = request.Messages.FirstOrDefault(message =>
            message.Role == "tool" && _pending is not null && message.ToolCallId == _pending
        );
        if (result is null)
        {
            var queued = Values.TryDequeue(out var next);
            var call = ModelResponses.Call(
                "type",
                new { value = queued ? next.Value : null, replace = queued && next.Replace }
            );
            _pending = call.ToolCalls[0].Id;
            return call;
        }

        Answers.Add(result.Content ?? "");
        _pending = null;
        return ModelResponses.Done("passed", "Typed.");
    }
}
