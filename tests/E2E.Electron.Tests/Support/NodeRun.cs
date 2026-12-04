// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// .NET-only: runs a page-side or main-process function, which stays JavaScript in the port, on Node, as upstream's unit tests call it
/// directly. Needs <c>node</c> on the PATH.
/// </summary>
internal static class NodeRun
{
    /// <summary>
    /// Evaluates <paramref name="function"/> (a function's source) on the value <paramref name="valueExpression"/> builds, and answers its
    /// result as JSON; null for <c>undefined</c>.
    /// </summary>
    public static JsonNode? Call(string function, string valueExpression)
    {
        var script =
            $"const fn = ({function}); const out = fn({valueExpression}); "
            + "process.stdout.write(out === undefined ? 'undefined' : JSON.stringify(out));";
        var info = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("-e");
        info.ArgumentList.Add(script);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("node did not start");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("node did not finish in 30 seconds");
        }

        Task.WaitAll(output, error);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"node failed: {error.Result}");
        }

        return output.Result == "undefined" ? null : JsonNode.Parse(output.Result);
    }
}
