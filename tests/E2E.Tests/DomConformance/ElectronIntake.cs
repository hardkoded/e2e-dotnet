// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using E2E.Electron;
using E2E.Electron.Tests;
using E2E.Engine;

namespace E2E.Tests.DomConformance;

/// <summary>
/// The Electron engine's intake: <c>Runtime.evaluate</c> carries its reader into a window of the Electron the tests pin (upstream's
/// <c>electron-intake.ts</c>).
/// </summary>
public sealed class ElectronIntake : IIntake
{
    private static readonly JsonSerializerOptions s_raw = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string Name => "electron";

    public async Task<IIntakeSession> OpenAsync(string site)
    {
        await ElectronBinary.EnsureAsync();
        // A window lays out at its display's scale, which moves every box by half pixels from one host to the next.
        var opened = await TestWindow.OpenTestWindowAsync(["--force-device-scale-factor=1"]);
        var session = opened.Page.Session;
        try
        {
            // As the engine follows a window (`AppProcess.follow`), and the size every intake reads at.
            DevTools.StartWithReaderScripts(session);
            await session.SendAsync(
                "Emulation.setDeviceMetricsOverride",
                new
                {
                    width = IntakeSettings.ViewportWidth,
                    height = IntakeSettings.ViewportHeight,
                    deviceScaleFactor = 1,
                    mobile = false,
                }
            );
        }
        catch
        {
            await opened.DisposeAsync();
            throw;
        }

        return new ElectronIntakeSession(opened, new AppWindow(opened.Page, 1));
    }

    /// <summary>The engine's own protocol calls, with each read's raw answer kept as it passes (upstream's <c>ListenedDevTools</c>).</summary>
    private sealed class ListenedDevTools : DevTools
    {
        public List<IReadOnlyList<JsonObject>> Documents { get; set; } = [];

        public override async Task<PageRead> ReadAsync(
            PageTarget page,
            PageReadOptions options,
            IReadOnlyList<string> selectors
        )
        {
            var answer = await base.ReadAsync(page, options, selectors);
            Documents.Add(
                WithoutDocumentNode([
                    .. answer.Nodes.Select(node => AsWebNode((JsonObject)JsonSerializer.SerializeToNode(node, s_raw)!)),
                ])
            );
            return answer;
        }
    }

    /// <summary>
    /// The web intake's raw nodes are the children of the document element, each under none (its walk answers the elements and leaves the
    /// document out), where the shared reader's flat list opens with the document itself. .NET-only: upstream's two readers answer one shape. The
    /// document's own node is left out and its children are put under none, so the two lists compare node by node. The tree is the same: the
    /// web observation's roots are the children of the document element, where the contract tree of the shared reader is rooted at the document.
    /// </summary>
    private static IReadOnlyList<JsonObject> WithoutDocumentNode(List<JsonObject> nodes)
    {
        if (
            nodes.Count == 0
            || nodes[0]["parent"]?.GetValue<int>() != -1
            || nodes[0]["role"]?.GetValue<string>() != "document"
        )
        {
            return nodes;
        }

        var rest = nodes.Skip(1).ToList();
        foreach (var node in rest)
        {
            var parent = node["parent"]!.GetValue<int>();
            node["parent"] = parent <= 0 ? -1 : parent - 1;
        }

        return rest;
    }

    /// <summary>
    /// A node in the field names of the web intake's raw nodes. .NET-only: upstream's readers answer one shape. The shared reader names the
    /// iframe flag <c>isFrame</c> and keeps <c>frame</c> for the index of a registry read, and it answers <c>ariaHidden</c> and <c>roleHidden</c> for an <c>all</c> read; the web
    /// walk's <c>frame</c> is the flag. An iframe's window index and the selector and inset the reader gives it are fields the web walk does not have
    /// and stay on an iframe, where <c>expected/electron.txt</c> lists them.
    /// </summary>
    private static JsonObject AsWebNode(JsonObject node)
    {
        var index = node["frame"]?.DeepClone();
        node["frame"] = node["isFrame"]?.GetValue<bool>() == true ? index ?? true : false;
        node.Remove("isFrame");
        node.Remove("ariaHidden");
        node.Remove("roleHidden");
        foreach (var key in new[] { "frameSelector", "frameInset" })
        {
            if (node[key] is null)
            {
                node.Remove(key);
            }
        }

        return node;
    }

    private sealed class ElectronIntakeSession(TestWindow opened, AppWindow window) : IIntakeSession
    {
        private readonly ListenedDevTools _devtools = new();
        private readonly AppWindow _window = window;
        private readonly ReadContext _context = new(IntakeSettings.TestIdAttribute, [window]);

        public async Task<IntakeObservation> ReadAsync(string url)
        {
            await LoadAsync(url);
            _devtools.Documents = [];
            var read = await Locate.ReadWindowAsync(_devtools, _window, ReadMode.Tree, _context);
            return new IntakeObservation(_devtools.Documents, read.Root.Children ?? []);
        }

        public async Task<IReadOnlyList<IReadOnlyList<SemanticNode>>> LocateAsync(
            string url,
            IReadOnlyList<LocatorExpression> expressions
        )
        {
            await LoadAsync(url);
            var located = new List<IReadOnlyList<SemanticNode>>();
            // Matches `ElectronSurface.locate` without its running-app check or timeout budget.
            foreach (var expression in expressions)
            {
                located.Add((await Locate.LocateInAsync(_devtools, _window, expression, _context)).Nodes);
                _devtools.Documents = [];
            }

            return located;
        }

        public ValueTask DisposeAsync() => opened.DisposeAsync();

        private async Task LoadAsync(string url)
        {
            var page = opened.Page;
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var _ = page.Session.On("Page.loadEventFired", _ => loaded.TrySetResult());
            var navigated = await page.Session.SendAsync("Page.navigate", new { url });
            if (navigated.TryGetProperty("errorText", out var error))
            {
                throw new InvalidOperationException($"the window could not load {url}: {error.GetString()}");
            }

            await loaded.Task.WaitAsync(IntakeSettings.ReadTimeout);
            page.DocumentChanged();
        }
    }
}
