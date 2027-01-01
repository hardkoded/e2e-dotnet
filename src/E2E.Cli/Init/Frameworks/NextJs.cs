// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;

namespace E2E.Cli;

/// <summary>Upstream's <c>cli/init/frameworks/nextjs.ts</c>. Next.js: <c>next dev</c> locally, and <c>next start</c> on the production build in CI when it serves the dev port.</summary>
internal sealed partial class NextJs : IFramework
{
    private const string Name = "Next.js";
    private const string Docs = "/frameworks/nextjs";
    private const int DefaultPort = 3000;
    private const string BuildScript = "build";
    private const string StartScript = "start";

    private static readonly HashSet<string> PortFlags = ["--port", "-p"];

    /// <summary>A project with <c>next</c> in <c>dependencies</c> or <c>devDependencies</c>.</summary>
    public bool Claims(FrameworkManifest manifest) => Scripts.Declares(manifest, "next");

    /// <summary>How to start the app. A project with no <c>dev</c> script, or a <c>dev</c> script whose port init cannot read as a fixed number, is <see cref="UnsupportedFramework"/>.</summary>
    public Detection Detect(Project project)
    {
        var scripts = project.Manifest.Scripts;
        if (scripts is null || !scripts.TryGetValue(Scripts.DevScript, out var dev))
        {
            return new UnsupportedFramework(Name, Docs, $"package.json has no {Scripts.DevScript} script");
        }

        if (ScriptPort(dev) is not { } port)
        {
            return new UnsupportedFramework(
                Name,
                Docs,
                $"init cannot read a fixed port from the {Scripts.DevScript} script"
            );
        }

        var production =
            scripts.ContainsKey(BuildScript)
            && scripts.TryGetValue(StartScript, out var start)
            && ScriptPort(start) == port;
        return new FrameworkApp(
            Name,
            Docs,
            // localhost, never 127.0.0.1: Next.js 16 dev blocks cross-origin dev resources, so a 127.0.0.1 page renders but never hydrates.
            $"http://localhost:{port.ToString(CultureInfo.InvariantCulture)}",
            Scripts.DevScript,
            production ? new ProductionScriptNames(BuildScript, StartScript) : null
        );
    }

    public ProductionScriptNames? ProductionScripts(FrameworkManifest manifest)
    {
        var scripts = manifest.Scripts;
        return scripts is null || !scripts.ContainsKey(BuildScript) || !scripts.ContainsKey(StartScript)
            ? null
            : new ProductionScriptNames(BuildScript, StartScript);
    }

    /// <summary>
    /// The port one command sets: the value of its <c>--port</c> or <c>-p</c> flag (<c>--port 3100</c>, <c>--port=3100</c>,
    /// <c>-p 3100</c>, <c>-p3100</c>), else a <c>PORT=</c> variable, else null. The value is raw, so <c>$PORT</c> stays as written.
    /// </summary>
    private static string? PortSetting(IReadOnlyList<string> tokens)
    {
        string? variable = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var flag = PortFlags.Contains(token)
                ? index + 1 < tokens.Count
                    ? tokens[index + 1]
                    : ""
                : LongPortFlag().Match(token) is { Success: true } longFlag
                    ? longFlag.Groups[1].Value
                    : ShortPortFlag().Match(token) is { Success: true } shortFlag
                        ? shortFlag.Groups[1].Value
                        : null;
            if (flag is not null)
            {
                return flag;
            }

            if (variable is null && PortVariable().Match(token) is { Success: true } assignment)
            {
                variable = assignment.Groups[1].Value;
            }
        }

        return variable;
    }

    private static bool RunsNext(string script) => Scripts.CommandsOf(script).Any(command => command.Contains("next"));

    /// <summary>
    /// The script without the quoted commands <c>concurrently</c> runs beside <c>next</c>, whose ports are their own. Unchanged
    /// when none of the quoted commands runs <c>next</c>.
    /// </summary>
    private static string WithoutSiblings(string script) =>
        ConcurrentlyArgs()
            .Replace(script, args =>
            {
                var found = false;
                var kept = QuotedArg()
                    .Replace(args.Value, match =>
                    {
                        // The value of -n or --names is a list of names, not a command.
                        var next = !match.Groups[1].Success && RunsNext(match.Groups[2].Value);
                        found |= next;
                        return next ? match.Value : "";
                    });
                return found ? kept : args.Value;
            });

    /// <summary>
    /// The port a script's server listens on, read from the command that runs <c>next</c> (<c>node check.js -p 8080 &amp;&amp; next dev</c>),
    /// else 3000. Null when init cannot write the port into <c>app.url</c>: a value that is not a fixed port, such as <c>$PORT</c>
    /// or <c>0</c>, or a port another command in the script sets, which may or may not reach the server. A script that never runs
    /// <c>next</c>, such as <c>turbo run dev</c>, is read as one command.
    /// </summary>
    private static int? ScriptPort(string script)
    {
        var commands = Scripts.CommandsOf(WithoutSiblings(script));
        var server = Array.FindIndex(commands, command => command.Contains("next"));
        if (
            server != -1
            && commands.Where((command, index) => index != server && PortSetting(command) is not null).Any()
        )
        {
            return null;
        }

        var value = PortSetting(server == -1 ? [.. commands.SelectMany(command => command)] : commands[server]);
        return value is null ? DefaultPort : Scripts.FixedPort(value);
    }

    [GeneratedRegex(@"(?<=(?:^|\s)concurrently\s).*", RegexOptions.None, 1000)]
    private static partial Regex ConcurrentlyArgs();

    [GeneratedRegex(@"((?:-n|--names)[\s=]+)?(""[^""]*""|'[^']*')", RegexOptions.None, 1000)]
    private static partial Regex QuotedArg();

    [GeneratedRegex(@"^--port=(.*)\z", RegexOptions.None, 1000)]
    private static partial Regex LongPortFlag();

    [GeneratedRegex(@"^-p(\d.*)\z", RegexOptions.None, 1000)]
    private static partial Regex ShortPortFlag();

    [GeneratedRegex(@"^PORT=(.*)\z", RegexOptions.None, 1000)]
    private static partial Regex PortVariable();
}
