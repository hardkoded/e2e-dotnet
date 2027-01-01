// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.SurfaceWindows;

/// <summary>.NET-only holder for the helpers of upstream's <c>surface-windows.test.ts</c> and <c>helpers/surface.ts</c>.</summary>
internal static class SurfaceWindowsSupport
{
    /// <summary>A surface no app was launched on, over <paramref name="windows"/>. Upstream's <c>testSurface</c>.</summary>
    public static ElectronSurface TestSurface(out WindowRegistry windows, TimeProvider? clock = null)
    {
        var options = ElectronOptionsResolver.Resolve(null);
        windows = new WindowRegistry();
        var dialogs = new DialogRouter(_ => { });
        var app = new AppProcess(options, windows, dialogs) { RunningOverride = true };
        return new ElectronSurface(options, app, windows, dialogs) { Clock = clock ?? TimeProvider.System };
    }

    /// <summary>A call of <paramref name="timeoutMs"/>. Upstream's <c>call</c>.</summary>
    public static OperationContext Call(int timeoutMs = 1_000, CancellationToken signal = default) =>
        new(OperationOrigin.Test) { Signal = signal, Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

    /// <summary>Registers a window whose page answers with <paramref name="answer"/>, as the app opening it does. Upstream's <c>openWindow</c>.</summary>
    public static AppWindow OpenWindow(WindowRegistry windows, string id, Func<string, JsonNode?>? answer = null) =>
        windows.Add(new PageTarget(id, AnsweringSession.Create(answer), $"file:///{id}.html"))
        ?? throw new InvalidOperationException($"window {id} was not registered");

    /// <summary>The answer of one page read, as the reader's script gives it: a JSON string of upstream's <c>PageRead</c>.</summary>
    public static JsonNode ReadAnswer(string title, string nodes = """[{"parent":-1}]""", string ids = """["n1"]""") =>
        new JsonObject
        {
            ["result"] = new JsonObject
            {
                ["value"] =
                    $$$"""{"nodes":{{{nodes}}},"ids":{{{ids}}},"truncated":false,"title":"{{{title}}}","viewport":{"width":800,"height":600},"selected":{},"invalid":{}}""",
            },
        };
}
