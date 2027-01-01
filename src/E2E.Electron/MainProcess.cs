// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Engine.Cdp;

namespace E2E.Electron;

/// <summary>One line the main process wrote to its console, and where in its code. Upstream's <c>MainConsole</c>.</summary>
public delegate void MainConsole(string type, string text, LogLocation? location);

/// <summary>
/// The app's main process, reached over the Node inspector it opens with <c>--inspect</c>: where <c>app.evaluate</c> runs, and where the
/// main process's console is read. An app that opens no inspector has none of this. Port of upstream's <c>main-process.ts</c>.
/// </summary>
public sealed class MainProcess
{
    private const string NodeConsole = "node:internal/console/";

    private readonly Connection _connection;
    private readonly object _gate = new();
    private Task<string>? _module;

    private MainProcess(Connection connection) => _connection = connection;

    /// <summary>Connects to the inspector at <paramref name="url"/> and starts reading the main process's console. Upstream's <c>connect</c>.</summary>
    public static async Task<MainProcess> ConnectAsync(Uri url, TimeSpan timeout, MainConsole onConsole)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(onConsole);
        var connection = new Connection(await Transports.WebSocketTransportAsync(url, timeout).ConfigureAwait(false));
        try
        {
            var root = connection.Root;
            root.On("Runtime.consoleAPICalled", @event =>
            {
                if (@event.TryGetProperty("args", out var released))
                {
                    ConsoleTexts.ReleaseArguments(root, released);
                }

                // Context 0 is the inspector's own; the app's console calls come from its default context.
                if (@event.TryGetProperty("executionContextId", out var context) && context.GetInt32() == 0)
                {
                    return;
                }

                // Node's own console prints through these too, at another level: only the app's call is logged.
                if (PrintedByNode(@event))
                {
                    return;
                }

                var type = @event.GetProperty("type").GetString() ?? "log";
                var args = @event.TryGetProperty("args", out var list)
                    ? list.EnumerateArray()
                    : Enumerable.Empty<JsonElement>();
                onConsole(
                    type,
                    E2E.Engine.ConsoleTexts.ConsoleText(args),
                    E2E.Engine.ConsoleTexts.LocationOf(
                        @event.TryGetProperty("stackTrace", out var stackTrace) ? stackTrace : null
                    )
                );
            });
            await root.SendAsync("Runtime.enable").ConfigureAwait(false);
            return new MainProcess(connection);
        }
        catch
        {
            connection.Close();
            throw;
        }
    }

    private static bool PrintedByNode(JsonElement @event) =>
        @event.TryGetProperty("stackTrace", out var stack)
        && stack.TryGetProperty("callFrames", out var frames)
        && frames.GetArrayLength() > 0
        && frames[0].TryGetProperty("url", out var url)
        && url.GetString()?.StartsWith(NodeConsole, StringComparison.Ordinal) == true;

    /// <summary>Registers a runtime binding in the main process: <paramref name="handler"/> gets each payload the app sends to it. Upstream's <c>bind</c>.</summary>
    public async Task BindAsync(string name, Action<string> handler)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(handler);
        var root = _connection.Root;
        root.On("Runtime.bindingCalled", @event =>
        {
            if (
                @event.TryGetProperty("name", out var called)
                && called.GetString() == name
                && @event.TryGetProperty("payload", out var payload)
            )
            {
                handler(payload.GetString() ?? "");
            }
        });
        await root.SendAsync("Runtime.addBinding", new { name }).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs <paramref name="function"/> in the main process with its <c>electron</c> module and <paramref name="arg"/>, and returns what it
    /// returns as plain data (<see cref="Evaluate.PlainData"/>). The function is sent as source text (a function expression such as
    /// <c>({ app }, arg) =&gt; ...</c>), and the argument as JSON. .NET-only: C# has no function to turn into source, so the caller names the
    /// source. Upstream's <c>evaluate</c>.
    /// </summary>
    public async Task<object?> EvaluateAsync(string function, object? arg)
    {
        ArgumentNullException.ThrowIfNull(function);
        Evaluate.CheckJsonArgument(arg, "app.evaluate");
        var objectId = await ElectronModuleAsync().ConfigureAwait(false);
        return await Evaluate
            .CallForPlainDataAsync(_connection.Root, "app.evaluate", objectId, function, arg, [new { objectId }])
            .ConfigureAwait(false);
    }

    /// <summary>Disconnects. Node waits for its inspector's clients before it exits, so a quitting app is let go of here. Upstream's <c>close</c>.</summary>
    public void Close() => _connection.Close();

    /// <summary>The main process's <c>electron</c> module, held as a remote object for every call to receive.</summary>
    private Task<string> ElectronModuleAsync()
    {
        lock (_gate)
        {
            if (_module is not null)
            {
                return _module;
            }

            var module = LoadModuleAsync();
            _module = module;
            _ = module.ContinueWith(
                _ =>
                {
                    lock (_gate)
                    {
                        if (ReferenceEquals(_module, module))
                        {
                            _module = null;
                        }
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            return module;
        }
    }

    private async Task<string> LoadModuleAsync()
    {
        // `require` is in scope only with the command-line API, since Electron 28.
        var response = await _connection
            .Root.SendAsync(
                "Runtime.evaluate",
                new { expression = "require('electron')", includeCommandLineAPI = true }
            )
            .ConfigureAwait(false);
        var result = response.GetProperty("result");
        var hasException = response.TryGetProperty("exceptionDetails", out var details);
        if (hasException || !result.TryGetProperty("objectId", out var id))
        {
            var why = hasException ? Evaluate.DescribeException(details) : result.GetProperty("type").GetString();
            throw new InvalidOperationException($"the main process has no electron module: {why}");
        }

        return id.GetString()!;
    }
}
