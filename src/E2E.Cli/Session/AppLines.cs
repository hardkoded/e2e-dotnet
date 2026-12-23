// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.SessionTools;
using E2E.Internal;

namespace E2E.Cli.Session;

/// <summary>
/// The app half of <c>open_session</c>'s summary (upstream's <c>mcp/app-lines.ts</c>): where the app is, the port the session assigned, and the
/// process it brought up for it, so an agent never reads the config to learn what is listening. Nothing that may carry a secret is printed:
/// <c>args</c> are left out, <c>env</c> and <c>inheritEnv</c> are named without values, and the readiness URL loses userinfo and query.
/// </summary>
internal static class AppLines
{
    /// <summary>
    /// The <c>App:</c> and <c>Process:</c> lines for a session (upstream's <c>appLines</c>; a C# class cannot hold a member of its own name).
    /// <paramref name="app"/> is the target's app as the session resolved it, and <paramref name="launchesPinnedApp"/> whether the session itself
    /// launches the app a device target pins (upstream reads it from the target). <paramref name="opened"/> holds what the engine logged while the
    /// session opened the pinned app, which then says how it opened in place of "launched fresh": an engine that attached to a copy the user runs
    /// says so.
    /// </summary>
    public static List<string> For(
        ResolvedApp app,
        bool launchesPinnedApp,
        IReadOnlyCollection<string> services,
        IReadOnlyList<string>? opened = null,
        string? servedBy = null
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(services);
        var lines = new List<string>();
        if (app.Base is { } appBase)
        {
            lines.Add(
                $"App: {appBase.Href}{(app.PortRequest?.Port is { } assigned ? $" (port {assigned}, assigned for the declared port 0)" : "")}{(servedBy is null ? "" : $" (served by service \"{servedBy}\")")}."
            );
        }
        else if (launchesPinnedApp && (app.AppIdentity ?? app.BundleId ?? app.AppPath) is { } pinned)
        {
            lines.Add($"App: {pinned}{HowOpened(opened ?? [])}");
        }

        if (services.Count > 0)
        {
            lines.Add(
                $"Services: {string.Join(", ", services)}. Every session open on this config file that uses one of them shares it."
            );
        }

        if (app.Command is { } command && app.ReadyUrl is { } readyUrl)
        {
            var outside = services.Count > 0 ? "" : "; a database or other service the app uses runs outside e2e";
            lines.Add(
                $"Process: {DescribeCommand(command, readyUrl)} e2e starts no other app process for this session{outside}."
            );
        }
        else if (app.Base is not null && servedBy is null)
        {
            lines.Add("Process: none; the target declares no app.command, so the app runs outside e2e.");
        }

        return lines;
    }

    /// <summary>How the pinned app opened: the engine's own lines, each a sentence, or "launched fresh" when it logged none. Upstream's <c>howOpened</c>.</summary>
    private static string HowOpened(IReadOnlyList<string> opened) =>
        opened.Count == 0 ? ", launched fresh." : "; " + string.Join(" ", opened.Select(Sentence));

    /// <summary>A line that ends a sentence, with a period added when it ends without one. Upstream's <c>sentence</c>.</summary>
    private static string Sentence(string line) => line.Length > 0 && line[^1] is '.' or '!' or '?' ? line : line + ".";

    /// <summary>One app command as the session ran it: its executable, where it answers, and what it was given.</summary>
    private static string DescribeCommand(CommandConfig command, string readyUrl)
    {
        var facts = new List<string> { $"ready at {Urls.PrintableUrl(readyUrl)}" };
        if (command.ReuseExisting == true)
        {
            facts.Add("reuseExisting: a server already answering there is used instead of starting one");
        }

        if (command.Env is { Count: > 0 } env)
        {
            facts.Add($"env {string.Join(", ", env.Keys)}");
        }

        if (command.InheritEnv is { Count: > 0 } inherited)
        {
            facts.Add($"inherits {string.Join(", ", inherited)}");
        }

        if (command.Cwd is { } cwd)
        {
            facts.Add($"cwd {cwd}");
        }

        if (command.Log is { } log)
        {
            facts.Add($"log {log}");
        }

        return $"app.command {SessionCatalog.Quote(command.Executable)} ({string.Join("; ", facts)}).";
    }
}
