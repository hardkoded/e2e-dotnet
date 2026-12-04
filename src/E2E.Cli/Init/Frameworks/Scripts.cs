// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Cli;

/// <summary>Upstream's <c>cli/init/frameworks/scripts.ts</c>: reading package.json and its scripts, for the framework classes.</summary>
internal static partial class Scripts
{
    /// <summary>The script that starts a dev server.</summary>
    public const string DevScript = "dev";

    /// <summary>Launchers whose quoted arguments are commands: <c>concurrently "vite" "tsc -w"</c>, <c>sh -c "vite"</c>.</summary>
    private static readonly HashSet<string> Runners = ["concurrently", "sh", "bash"];

    /// <summary>Whether package.json lists <paramref name="name"/> in <c>dependencies</c> or <c>devDependencies</c>.</summary>
    public static bool Declares(FrameworkManifest manifest, string name) =>
        manifest.Dependencies?.ContainsKey(name) == true || manifest.DevDependencies?.ContainsKey(name) == true;

    /// <summary>A script's commands, split at <c>&amp;&amp;</c>, <c>||</c>, <c>;</c>, <c>&amp;</c>, and <c>|</c>, each as its words.</summary>
    public static string[][] CommandsOf(string script) => [.. CommandSeparator().Split(script).Select(Words)];

    /// <summary>A raw port value as a port: a number from 1 to 65535, else null (<c>$PORT</c>, <c>0</c>).</summary>
    public static int? FixedPort(string value) =>
        FixedPortPattern().IsMatch(value)
        && int.TryParse(
            value,
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out var port
        )
        && port is >= 1 and <= 65_535
            ? port
            : null;

    /// <summary>
    /// A script's commands, each as its words from the binary on (see <c>Launched</c>). A script splits at <c>&amp;&amp;</c>,
    /// <c>||</c>, <c>;</c>, <c>&amp;</c>, and <c>|</c>. Under one of <c>Runners</c>, a quoted argument is a command of its own
    /// (<c>concurrently -k "vite" "json-server --port 3001"</c>); under any other command it is one word, as in <c>vite "web"</c>
    /// or <c>echo "vite"</c>.
    /// </summary>
    public static List<string[]> LaunchedCommands(string script)
    {
        var commands = new List<string[]>();
        foreach (var part in CommandSeparator().Split(script))
        {
            var outer = new List<string>();
            foreach (Match match in LaunchedToken().Matches(part))
            {
                var quoted =
                    match.Groups[1].Success ? match.Groups[1].Value
                    : match.Groups[2].Success ? match.Groups[2].Value
                    : null;
                if (quoted is null)
                {
                    outer.Add(match.Groups[3].Value);
                }
                else if (Runners.Contains(Launched(outer).FirstOrDefault() ?? ""))
                {
                    commands.Add(Launched([.. WhitespaceRun().Split(quoted).Where(word => word != "")]));
                }
                else
                {
                    outer.Add(quoted);
                }
            }

            commands.Add(Launched(outer));
        }

        return [.. commands.Where(command => command.Length > 0)];
    }

    /// <summary>The words of one shell command, with the quotes around each stripped.</summary>
    private static string[] Words(string command) =>
        [.. WhitespaceRun().Split(command).Select(word => QuoteEdges().Replace(word, "")).Where(word => word != "")];

    /// <summary>A command from its binary on: <c>npx vite</c>, <c>cross-env NODE_ENV=dev vite</c>, and <c>PORT=1 vite</c> are <c>vite</c>.</summary>
    private static string[] Launched(IReadOnlyList<string> command)
    {
        var start = 0;
        while (start < command.Count)
        {
            var word = command[start];
            if (word is "npx" or "bunx" or "yarn" or "cross-env" || EnvAssignment().IsMatch(word))
            {
                start += 1;
            }
            else if (word is "pnpm" or "npm" && start + 1 < command.Count && command[start + 1] == "exec")
            {
                start += 2;
            }
            else
            {
                break;
            }
        }

        return [.. command.Skip(start)];
    }

    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)]
    private static partial Regex WhitespaceRun();

    [GeneratedRegex(@"^[""']|[""']$", RegexOptions.None, 1000)]
    private static partial Regex QuoteEdges();

    [GeneratedRegex(@"&&|\|\||[;&|]", RegexOptions.None, 1000)]
    private static partial Regex CommandSeparator();

    [GeneratedRegex(@"^\d+\z", RegexOptions.None, 1000)]
    private static partial Regex FixedPortPattern();

    [GeneratedRegex("\"([^\"]*)\"|'([^']*)'|(\\S+)", RegexOptions.None, 1000)]
    private static partial Regex LaunchedToken();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*=", RegexOptions.None, 1000)]
    private static partial Regex EnvAssignment();
}
