// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Cli;

/// <summary>
/// Upstream's <c>cli/init/frameworks/vite.ts</c>. Vite: the dev server, locally and in CI, on the <c>--port</c> of the
/// <c>vite</c> command, else 5173. A root <c>vite.config.*</c> that sets another port keeps the placeholder. Vite reads no
/// <c>PORT</c> variable, and <c>vite preview</c> serves the build on 4173, so CI runs <c>dev</c> too.
/// </summary>
internal sealed partial class Vite : IFramework
{
    private const string Name = "Vite";
    private const string Docs = "/reference/cli#vite-apps";
    private const int DefaultPort = 5173;

    /// <summary><c>vite</c> subcommands that start no dev server.</summary>
    private static readonly HashSet<string> OtherCommands = ["build", "preview", "optimize"];

    /// <summary>The dev server's options that take a value, so the word after one is not the root it serves.</summary>
    private static readonly HashSet<string> ValueOptions =
    [
        "--host",
        "--port",
        "--open",
        "--base",
        "-l",
        "--logLevel",
        "-m",
        "--mode",
        "-d",
        "--debug",
        "-f",
        "--filter",
        "--configLoader",
        "--profile",
    ];

    /// <summary>The dev server's boolean options, which take <c>true</c> or <c>false</c> as a value (<c>--clearScreen false</c>) and any other word as the root.</summary>
    private static readonly HashSet<string> BooleanOptions =
    [
        "--clearScreen",
        "--cors",
        "--strictPort",
        "--force",
        "--experimentalBundle",
    ];

    /// <summary>Vite plugins of a backend that serves the app, while Vite serves only its assets.</summary>
    private static readonly string[] BackendPlugins =
    [
        "laravel-vite-plugin",
        "vite-plugin-symfony",
        "vite-plugin-ruby",
        "vite-plugin-rails",
    ];

    /// <summary>Root files of Laravel and Django, whose Vite integrations list no plugin in package.json.</summary>
    private static readonly string[] BackendFiles = ["artisan", "manage.py"];

    /// <summary>Vite plugins that serve the dev server over HTTPS, where init writes an <c>http</c> URL.</summary>
    private static readonly string[] HttpsPlugins = ["@vitejs/plugin-basic-ssl", "vite-plugin-mkcert"];

    private static readonly string[] Configs =
    [
        "vite.config.ts",
        "vite.config.mts",
        "vite.config.cts",
        "vite.config.js",
        "vite.config.mjs",
        "vite.config.cjs",
    ];

    /// <summary>A project with <c>vite</c> in <c>dependencies</c> or <c>devDependencies</c>.</summary>
    public bool Claims(FrameworkManifest manifest) => Scripts.Declares(manifest, "vite");

    /// <summary>
    /// How to start the app. <see cref="UnsupportedFramework"/> when init cannot tell where it answers: a backend serves it, the
    /// dev server serves HTTPS, the <c>dev</c> script starts no Vite dev server, serves another directory or names its own
    /// config, or the port is not a fixed number init can read.
    /// </summary>
    public Detection Detect(Project project)
    {
        var manifest = project.Manifest;
        var readFile = project.ReadFile;
        Detection Unsupported(string reason) => new UnsupportedFramework(Name, Docs, reason);

        var backend = BackendPlugins.FirstOrDefault(name => Scripts.Declares(manifest, name))
            ?? BackendFiles.FirstOrDefault(name => readFile(name) is not null);
        if (backend is not null)
        {
            return Unsupported(
                $"{backend} marks a backend that serves the app, and the Vite dev server serves its assets"
            );
        }

        var configs = Configs
            .SelectMany(name =>
                readFile(name) is { } text
                    ? [(Name: name, Code: WithoutComments(text))]
                    : Array.Empty<(string Name, string Code)>()
            )
            .ToList();
        var https = HttpsPlugins.FirstOrDefault(name => Scripts.Declares(manifest, name))
            ?? configs.FirstOrDefault(config => ConfigHttps().IsMatch(config.Code)).Name;
        if (https is not null)
        {
            return Unsupported($"{https} serves the Vite dev server over HTTPS");
        }

        if (manifest.Scripts is null || !manifest.Scripts.TryGetValue(Scripts.DevScript, out var dev))
        {
            return Unsupported($"package.json has no {Scripts.DevScript} script");
        }

        var commands = Scripts.LaunchedCommands(dev);
        var server = commands.FindIndex(command =>
            command[0] == "vite" && !OtherCommands.Contains(command.Length > 1 ? command[1] : "")
        );
        if (server == -1)
        {
            return Unsupported($"the {Scripts.DevScript} script does not start the Vite dev server");
        }

        var command = commands[server];
        var options = command.Length > 1 && command[1] is "dev" or "serve" ? command[2..] : command[1..];
        // Vite's CLI ignores what follows `--`.
        var end = Array.IndexOf(options, "--");
        var args = end == -1 ? options : options[..end];
        if (args.Any(word => word is "-c" or "--config" || word.StartsWith("--config=", StringComparison.Ordinal)))
        {
            return Unsupported($"the {Scripts.DevScript} script names its own Vite config");
        }

        // Vite reads the config of the directory it serves, which init does not.
        var root = args.Where(
                (word, index) => !word.StartsWith('-') && !IsOptionValue(index == 0 ? "" : args[index - 1], word)
            )
            .Any();
        if (root || commands.Take(server).Any(earlier => earlier[0] == "cd"))
        {
            return Unsupported($"the {Scripts.DevScript} script serves another directory");
        }

        var flag = PortFlag(args);
        var port = flag is null ? DefaultPort : Scripts.FixedPort(flag);
        if (port is not { } fixedPort)
        {
            return Unsupported($"init cannot read a fixed port from the {Scripts.DevScript} script");
        }

        // `--port` wins over the config's port.
        var config = flag is null ? configs.FirstOrDefault(entry => NamesOtherPort(entry.Code, fixedPort)).Name : null;
        if (config is not null)
        {
            return Unsupported($"{config} sets a port other than {fixedPort}");
        }

        return new FrameworkApp(Name, Docs, $"http://localhost:{fixedPort}", Scripts.DevScript);
    }

    /// <summary>Whether <paramref name="word"/> is the value of <paramref name="option"/>, the word before it, rather than the root the dev server serves.</summary>
    private static bool IsOptionValue(string option, string word) =>
        ValueOptions.Contains(option) || (BooleanOptions.Contains(option) && word is "true" or "false");

    /// <summary>The value of a <c>--port</c> option (<c>--port 4100</c>, <c>--port=4100</c>), the only form Vite's CLI takes, raw.</summary>
    private static string? PortFlag(string[] args)
    {
        for (var index = 0; index < args.Length; index++)
        {
            var word = args[index];
            if (word == "--port")
            {
                return index + 1 < args.Length ? args[index + 1] : "";
            }

            if (word.StartsWith("--port=", StringComparison.Ordinal))
            {
                return word["--port=".Length..];
            }
        }

        return null;
    }

    /// <summary>A config's code without its <c>/* */</c> and <c>//</c> comments; a <c>//</c> inside a word or a string, as in <c>'//cdn'</c> or <c>https://</c>, stays.</summary>
    private static string WithoutComments(string text) =>
        LineComment().Replace(BlockComment().Replace(text, " "), "$1");

    /// <summary>
    /// Whether a config's code names a port other than <paramref name="port"/>, or one init cannot read: any <c>port</c> key
    /// counts, <c>preview</c> and <c>hmr</c> ones too, so a config that only repeats the dev port
    /// (<c>server: { port: 5173, strictPort: true }</c>) is the one that keeps it.
    /// </summary>
    private static bool NamesOtherPort(string code, int port) =>
        ConfigPort()
            .Matches(code)
            .Any(match =>
                (match.Groups[1].Success ? match.Groups[1].Value.Trim() : null)
                != port.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );

    /// <summary>Every <c>port</c> key in a config, as <c>port: 3000</c>, <c>port: env.PORT</c>, or the shorthand <c>{ port }</c>.</summary>
    [GeneratedRegex(@"\bport\b(?:\s*:\s*([^,}\n]*))?", RegexOptions.None, 1000)]
    private static partial Regex ConfigPort();

    /// <summary>An <c>https</c> key in a config, as <c>https: { ... }</c> or the shorthand <c>{ https }</c>, and not <c>https: false</c> or an <c>https://</c> URL.</summary>
    [GeneratedRegex(@"\bhttps\s*(?::(?!//|\s*false\b)|[,}])", RegexOptions.None, 1000)]
    private static partial Regex ConfigHttps();

    [GeneratedRegex(@"/\*[\s\S]*?\*/", RegexOptions.None, 1000)]
    private static partial Regex BlockComment();

    [GeneratedRegex(@"(^|\s)//[^\n\r  ]*", RegexOptions.Multiline, 1000)]
    private static partial Regex LineComment();
}
