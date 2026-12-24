// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Internal;
using E2E.OAuth;

namespace E2E.Cli;

/// <summary>
/// <c>e2e login</c>, <c>e2e logout</c>, and <c>e2e models</c>: upstream's subscription commands. Logins go to the
/// credentials file upstream's CLI uses, so a login made with either one serves both. <c>e2e guide</c> prints
/// the bundled skill, <c>e2e install</c> installs browsers, and <c>e2e mcp</c> serves a coding agent over MCP.
/// </summary>
public static partial class Program
{
    private const string Usage = """
        Usage:
          e2e login [provider] [--device] [--client-id <id>] [--from-gh] [--enterprise-url <host>]
          e2e logout [provider]
          e2e models [provider]
          e2e guide [topic]
          e2e install [chromium|firefox|webkit ...] [--with-deps]
          e2e mcp [--config <path>] [--target <name>] [--headed] [--max-sessions <n>]
          e2e session <open|list|tools|call|close> [options]
          e2e init [directory] [--yes] [--example <name>] [--framework <id>] [--engine <ids>] [--gateway <id>] [--endpoint <url>] [--skills <dirs>] [--mcp <files>] [--ci <id>] [--install | --no-install]
          e2e explore [goal] [--config <path>] [--target <id>] [--agent <name>] [--changed-since <ref>] [--max-steps <n>] [--timeout <ms>] [--headed] [--output <dir>]
                       [--debug] [--ai-trace] [--trace [mode]] [--video [mode]]
          e2e doctor [--config <path>] [--target <ids>] [--headed] [--check-model] [--json]
          e2e cache <ls|clear|stats> [--config <path>] [--cache-dir <dir>]

        e2e install downloads browsers for the Playwright version E2E runs. It installs chromium when no browser is named.

        Providers:
          openai            ChatGPT Plus/Pro, the Codex sign-in (--device for a machine without a browser)
          github-copilot    GitHub Copilot (gh signed in, or --client-id of your OAuth App; --enterprise-url for GHE)
          opencode-console  OpenCode Console workspace (OpenCode Zen and Go)
          spacexsi          SuperGrok or X Premium+

        e2e init scaffolds a test project (a .csproj and ExampleTests.cs) with e2e.config.json, installs the agent skill, registers the MCP server, and updates .gitignore.
        It asks the questions no flag answered; --yes takes the defaults instead. e2e init --help lists its flags.

        e2e explore runs the agent against the app toward a goal, without a test file, and reports its findings. e2e explore --help lists its options.

        e2e doctor checks that e2e explore and e2e mcp can start here, without starting anything: the runtime, the config, each target's engine, and each agent's model. e2e doctor --help lists its options.

        e2e cache reads the replay cache the runs write: ls lists the cached traces, stats prints the entry count and size, and clear deletes them. e2e cache --help lists its options.

        e2e mcp serves a coding agent such as Claude Code over MCP (stdio): the fixed tools and the guide
        resources. Each action prints the test line that repeats it, or says why it has none, so the agent writes a test while it walks the real app. Register it with: claude mcp add e2e -- e2e mcp

        e2e session drives a live app session from the CLI without an MCP server: open, list, tools, call, and close, over a background daemon per project. e2e session --help lists the subcommands.

        Credentials live in $XDG_CONFIG_HOME/e2e/oauth.json (or ~/.config/e2e/oauth.json).
        E2E_OAUTH_CREDENTIALS holding the same JSON stands in for the file. Use API keys in CI.
        """;

    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        // A closed terminal or a reader that went away must not fail the cleanup that is still writing.
        Console.SetOut(BrokenPipe.IgnoreBrokenPipes(Console.Out, !Console.IsOutputRedirected));
        Console.SetError(BrokenPipe.IgnoreBrokenPipes(Console.Error, !Console.IsErrorRedirected));
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        // A closed terminal sends SIGHUP. The first one interrupts like Ctrl-C, and a repeated one is ignored: shells send it twice.
        int sighupCount = 0;
        using var sighup = OperatingSystem.IsWindows()
            ? null
            : PosixSignalRegistration.Create(PosixSignal.SIGHUP, context =>
            {
                context.Cancel = true;
                if (Interlocked.Exchange(ref sighupCount, 1) == 0)
                {
                    cancel.Cancel();
                }
            });

        try
        {
            var exitCode = await RunAsync(
                    args,
                    Console.Out,
                    Console.Error,
                    Console.In,
                    !Console.IsInputRedirected && !Console.IsOutputRedirected,
                    cancel.Token,
                    cwd: null
                )
                .ConfigureAwait(false);
            await RunOutput
                .ExitIfStopped(exitCode, Console.Out, Console.Error, () => Environment.Exit(exitCode))
                .ConfigureAwait(false);
            return exitCode;
        }
        catch (E2EException ex)
        {
            await Console
                .Error.WriteAsync(E2E.Cli.Report.Format.FailureLine(ex.Code, ex.Message))
                .ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>Runs one command. The writers and reader are test seams.</summary>
    public static Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken
    ) => RunAsync(args, stdout, stderr, stdin, interactive, cancellationToken, cwd: null);

    /// <summary>Runs one command. <paramref name="cwd"/> is the working directory <c>explore</c> searches for its config from; the process's by default.</summary>
    internal static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken,
        string? cwd
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            await stdout.WriteLineAsync(Usage).ConfigureAwait(false);
            return args.Length == 0 ? 1 : 0;
        }

        if (args[0] == "mcp")
        {
            return await McpAsync(args.Skip(1), stdout, stderr, cancellationToken).ConfigureAwait(false);
        }

        if (args[0] == "session")
        {
            return await SessionCommand
                .RunAsync([.. args.Skip(1)], stdout, stderr, stdin, interactive, cancellationToken, cwd)
                .ConfigureAwait(false);
        }

        if (args[0] == "explore")
        {
            using var signals = new SignalLadder();
            using var armed = signals.Arm();
            using var interrupt = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                signals.InterruptSignal
            );
            return await ExploreCommand
                .RunAsync(
                    args.Skip(1),
                    stdout,
                    stderr,
                    interactive,
                    Explore.ExploreAsync,
                    interrupt.Token,
                    cwd,
                    (root, continueWith, token) =>
                        Init.RunAsync(
                            root,
                            new InitOptions
                            {
                                Interactive = true,
                                ContinueWith = continueWith,
                                Prompts = new ConsolePrompts(stdin, stdout),
                            },
                            stdout,
                            token
                        ),
                    signals.ForceSignal
                )
                .ConfigureAwait(false);
        }

        if (args[0] == "doctor")
        {
            using var signals = new SignalLadder();
            using var armed = signals.Arm();
            using var interrupt = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                signals.InterruptSignal
            );
            return await DoctorCommand
                .RunAsync(args.Skip(1), stdout, stderr, interactive, interrupt.Token, cwd)
                .ConfigureAwait(false);
        }

        if (args[0] == "cache")
        {
            return CacheCommand.Run(args.Skip(1), stdout, stderr, interactive, cwd);
        }

        if (args[0] == "init")
        {
            return await InitAsync(args.Skip(1).ToList(), stdout, stderr, stdin, interactive, cancellationToken)
                .ConfigureAwait(false);
        }

        if (args[0] == "install")
        {
            return await E2eWebCli
                .MainAsync(
                    args[1..],
                    new CliIo(stdout, stderr, forwarded => E2E.Engine.WebEngine.RunPlaywrightCli(forwarded))
                )
                .ConfigureAwait(false);
        }

        var (positional, flags) = Parse(args.Skip(1));
        var provider = positional.FirstOrDefault();
        if (args[0] is "login" or "logout" or "models" && provider is not null)
        {
            // Upstream registers PROVIDER_NAMES as commander `.choices(...)` on the provider argument: an unknown one exits 2.
            if (!OAuthProviders.Names.Contains(provider, StringComparer.Ordinal))
            {
                await stderr
                    .WriteLineAsync(
                        "error: command-argument value '"
                            + provider
                            + "' is invalid for argument 'provider'. Allowed choices are "
                            + string.Join(", ", OAuthProviders.Names)
                            + "."
                    )
                    .ConfigureAwait(false);
                return 2;
            }

            provider = OAuthProviders.CanonicalProviderId(provider);
        }
        switch (args[0])
        {
            case "login":
                return await LoginAsync(provider, flags, stdout, stdin, interactive, cancellationToken)
                    .ConfigureAwait(false);
            case "logout":
                return await LogoutAsync(provider, stdout, stdin, interactive, cancellationToken).ConfigureAwait(false);
            case "models":
                return await ModelsAsync(provider, stdout, stderr, cancellationToken).ConfigureAwait(false);
            case "guide":
                return await GuideAsync(positional.FirstOrDefault(), stdout, stderr).ConfigureAwait(false);
            default:
                await stderr.WriteLineAsync("unknown command \"" + args[0] + "\"\n\n" + Usage).ConfigureAwait(false);
                return 1;
        }
    }

    private static async Task<int> InitAsync(
        List<string> args,
        TextWriter stdout,
        TextWriter stderr,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken
    )
    {
        if (args.Contains("--help") || args.Contains("-h"))
        {
            await stdout.WriteLineAsync(InitFlags.Usage).ConfigureAwait(false);
            return 0;
        }

        var (options, error) = InitFlags.Parse(args);
        if (options is null)
        {
            await stderr.WriteLineAsync(error + "\n\n" + InitFlags.Usage).ConfigureAwait(false);
            return 2;
        }

        var root = Path.GetFullPath(options.Directory ?? Environment.CurrentDirectory);
        try
        {
            var outcome = await Init.RunAsync(
                    root,
                    options with
                    {
                        Interactive = interactive,
                        Prompts = new ConsolePrompts(stdin, stdout),
                    },
                    stdout,
                    cancellationToken
                )
                .ConfigureAwait(false);
            return outcome.ExitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            await stderr.WriteLineAsync("error: " + Clean(ex.Message)).ConfigureAwait(false);
            return 2;
        }
    }

    private static async Task<int> LoginAsync(
        string? providerId,
        Dictionary<string, string?> flags,
        TextWriter stdout,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken
    )
    {
        var store = CredentialStores.Default();
        var id = providerId
            ?? await PickAsync(
                    "Which subscription do you want to sign in to?",
                    OAuthProviders.Ids,
                    store,
                    stdout,
                    stdin,
                    interactive,
                    cancellationToken
                )
                .ConfigureAwait(false);
        var provider = OAuthProviders.Get(id);
        var options = new OAuthLoginOptions
        {
            Device = flags.ContainsKey("device"),
            ClientId = flags.GetValueOrDefault("client-id"),
            FromGitHubCli = flags.ContainsKey("from-gh"),
            EnterpriseUrl = flags.GetValueOrDefault("enterprise-url"),
        };
        var callbacks = new OAuthLoginCallbacks
        {
            OnAuth = info =>
            {
                // A device flow's URL, code, and instructions come from the vendor's answer. The URL is printed as the browser opener reads it, so
                // the two never differ; each value prints on one line, so a second address can't pass for one of ours.
                var url = OneLine(
                    Uri.TryCreate(info.Url, UriKind.Absolute, out var parsed) ? parsed.AbsoluteUri : info.Url
                );
                var userCode = info.UserCode is null ? null : OneLine(info.UserCode);
                var instructions = OneLine(info.Instructions);
                // The URL gets a line of its own, with nothing before or after it on that line, so a line copy takes it whole.
                if (interactive)
                {
                    stdout.WriteLine(
                        "Opening your browser. If it does not open, use this link"
                            + (userCode is null ? "" : " and enter the code")
                            + ":"
                    );
                }

                stdout.WriteLine(url);
                if (userCode is not null)
                {
                    stdout.WriteLine("Code: " + userCode);
                }

                stdout.WriteLine(instructions);
                if (interactive)
                {
                    OpenUrl(info.Url);
                }
            },
            OnPrompt = async (message, token) =>
            {
                if (!interactive)
                {
                    throw new OAuthException(
                        OAuthException.Misconfigured,
                        "the browser did not return and there is no terminal to paste the code into"
                    );
                }

                await stdout.WriteAsync(message + ": ").ConfigureAwait(false);
                return await stdin.ReadLineAsync(token).ConfigureAwait(false) ?? "";
            },
            OnProgress = message => stdout.WriteLine(message),
        };

        var credentials = await OAuthProviders
            .LoginAsync(id, callbacks, options, store, cancellationToken)
            .ConfigureAwait(false);
        await stdout
            .WriteLineAsync(
                provider.Name + " login stored" + (credentials.Expires == 0 ? "." : "; the token refreshes itself.")
            )
            .ConfigureAwait(false);
        return 0;
    }

    internal static async Task<int> LogoutAsync(
        string? providerId,
        TextWriter stdout,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken
    )
    {
        var store = CredentialStores.Default();
        string id;
        if (providerId is null)
        {
            var stored = (await store.ListAsync(cancellationToken).ConfigureAwait(false))
                .Where(OAuthProviders.Ids.Contains)
                .ToList();
            if (stored.Count == 0)
            {
                await stdout.WriteLineAsync("No logins stored.").ConfigureAwait(false);
                return 0;
            }

            id = await PickAsync(
                    "Which login do you want to forget?",
                    stored,
                    store,
                    stdout,
                    stdin,
                    interactive,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        else
        {
            id = providerId;
        }

        var name = OAuthProviders.Get(id).Name;
        var had = await OAuthProviders.LogoutAsync(id, store, cancellationToken).ConfigureAwait(false);
        await stdout
            .WriteLineAsync(had ? "Signed out of " + name + "." : "No " + name + " login was stored.")
            .ConfigureAwait(false);
        return 0;
    }

    /// <summary>One line per model: the id a config passes, the vendor's name for it, and what the vendor says about it.</summary>
    private static async Task<int> ModelsAsync(
        string? providerId,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken
    )
    {
        var store = CredentialStores.Default();
        IReadOnlyList<string> ids;
        if (providerId is null)
        {
            var stored = await store.ListAsync(cancellationToken).ConfigureAwait(false);
            ids = OAuthProviders
                .Ids.Where(id => stored.Contains(id) || OAuthProviders.ApiKeyFor(OAuthProviders.Get(id)) is not null)
                .ToList();
            if (ids.Count == 0)
            {
                throw new OAuthException(
                    OAuthException.NotLoggedIn,
                    "no login is stored; sign in with e2e login <"
                        + string.Join('|', OAuthProviders.Ids)
                        + ">"
                        + ApiKeyHint()
                );
            }
        }
        else
        {
            ids = [providerId];
        }

        var failed = false;
        foreach (var (id, index) in ids.Select((id, index) => (id, index)))
        {
            if (index > 0)
            {
                await stdout.WriteLineAsync().ConfigureAwait(false);
            }

            var name = OAuthProviders.Get(id).Name;
            IReadOnlyList<SubscriptionModel> models;
            try
            {
                models = await OAuthProviders.ListModelsAsync(id, store, cancellationToken).ConfigureAwait(false);
            }
            catch (E2EException ex) when (ids.Count > 1)
            {
                failed = true;
                await stderr.WriteLineAsync(name + " (" + id + "): " + Clean(ex.Message)).ConfigureAwait(false);
                continue;
            }

            var count =
                models.Count == 0
                    ? "no models listed"
                    : models.Count.ToString(CultureInfo.InvariantCulture) + (models.Count == 1 ? " model" : " models");
            await stdout.WriteLineAsync(name + " (" + id + "): " + count).ConfigureAwait(false);
            var width = models.Count == 0 ? 0 : models.Max(model => Clean(model.Id).Length);
            foreach (var model in models)
            {
                var rest = new[] { model.Name, model.Detail }
                    .Where(part => !string.IsNullOrEmpty(part) && part != model.Id)
                    .Select(part => Clean(part!))
                    .ToList();
                await stdout
                    .WriteLineAsync(
                        "  "
                            + (
                                rest.Count == 0
                                    ? Clean(model.Id)
                                    : Clean(model.Id).PadRight(width) + "  " + string.Join("  ", rest)
                            )
                    )
                    .ConfigureAwait(false);
            }
        }

        return failed ? 1 : 0;
    }

    /// <summary>The API key variables that stand in for a login, as a suffix to the sign-in hint.</summary>
    private static string ApiKeyHint()
    {
        var variables = OAuthProviders.Ids.Select(id => OAuthProviders.Get(id).ApiKeyEnv).OfType<string>().ToList();
        return variables.Count == 0 ? "" : ", or set " + string.Join(" or ", variables);
    }

    /// <summary><c>e2e guide</c>: prints the bundled skill's overview, or one topic. An unknown topic exits 2.</summary>
    private static async Task<int> GuideAsync(string? topic, TextWriter stdout, TextWriter stderr)
    {
        var text = Skill.ReadGuide(topic);
        if (text is null)
        {
            await stderr
                .WriteLineAsync("unknown topic \"" + topic + "\"; topics: " + string.Join(", ", Skill.Topics()))
                .ConfigureAwait(false);
            return 2;
        }

        await stdout.WriteAsync(text.EndsWith('\n') ? text : text + "\n").ConfigureAwait(false);
        return 0;
    }

    /// <summary>Parses the flags of <c>e2e mcp</c> and serves. A bad command line exits 2.</summary>
    private static async Task<int> McpAsync(
        IEnumerable<string> args,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken
    )
    {
        string? config = null;
        string? target = null;
        var headed = false;
        var maxSessions = SessionHost.SessionBounds.Default;
        var positional = 0;
        using var e = args.GetEnumerator();
        while (e.MoveNext())
        {
            var arg = e.Current;
            var eq = arg.IndexOf('=', StringComparison.Ordinal);
            var name = eq >= 0 ? arg[..eq] : arg;
            void NoValue()
            {
                if (eq >= 0)
                {
                    throw new ArgumentException("option '" + name + "' takes no argument");
                }
            }

            string? Value(string label) =>
                eq >= 0 ? arg[(eq + 1)..]
                : e.MoveNext() ? e.Current
                : throw new ArgumentException("option '" + name + " " + label + "' argument missing");
            try
            {
                switch (name)
                {
                    case "--config":
                        config = Value("<path>");
                        break;
                    case "--target":
                        target = Value("<name>");
                        break;
                    case "-h" or "--help":
                        await stdout.WriteLineAsync(Usage).ConfigureAwait(false);
                        return 0;
                    case "--headed":
                        NoValue();
                        headed = true;
                        break;
                    case "--max-sessions":
                        var value = Value("<n>");
                        var (min, max, _) = SessionHost.SessionBounds;
                        maxSessions =
                            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                            && parsed >= min
                            && parsed <= max
                                ? parsed
                                : throw new ArgumentException(
                                    "option '--max-sessions <n>' argument '"
                                        + value
                                        + "' is invalid. must be an integer from "
                                        + min.ToString(CultureInfo.InvariantCulture)
                                        + " through "
                                        + max.ToString(CultureInfo.InvariantCulture)
                                );
                        break;
                    case var _ when arg.StartsWith('-'):
                        throw new ArgumentException("unknown option '" + arg + "'");
                    default:
                        positional++;
                        break;
                }
            }
            catch (ArgumentException ex)
            {
                await stderr.WriteLineAsync("error: " + ex.Message).ConfigureAwait(false);
                return 2;
            }
        }

        if (positional > 0)
        {
            await stderr
                .WriteLineAsync(
                    "error: too many arguments for 'mcp'. Expected 0 arguments but got "
                        + positional.ToString(CultureInfo.InvariantCulture)
                        + "."
                )
                .ConfigureAwait(false);
            return 2;
        }

        var options = new McpCommandOptions
        {
            Config = config,
            Target = target,
            Headed = headed,
            MaxSessions = maxSessions,
        };
        return await McpCommand.RunAsync(options, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> PickAsync(
        string question,
        IReadOnlyList<string> ids,
        ICredentialStore store,
        TextWriter stdout,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken
    )
    {
        if (!interactive)
        {
            throw new OAuthException(OAuthException.Misconfigured, "name a provider: " + string.Join(", ", ids));
        }

        var stored = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        await stdout.WriteLineAsync(question).ConfigureAwait(false);
        for (var i = 0; i < ids.Count; i++)
        {
            var mark = stored.Contains(ids[i]) ? " (signed in)" : "";
            await stdout
                .WriteLineAsync(
                    "  "
                        + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + ") "
                        + ids[i]
                        + mark
                        + ": "
                        + OAuthProviders.Describe(ids[i])
                )
                .ConfigureAwait(false);
        }

        await stdout.WriteAsync("> ").ConfigureAwait(false);
        var answer = (await stdin.ReadLineAsync(cancellationToken).ConfigureAwait(false) ?? "").Trim();
        if (
            int.TryParse(answer, NumberStyles.Integer, CultureInfo.InvariantCulture, out var choice)
            && choice >= 1
            && choice <= ids.Count
        )
        {
            return ids[choice - 1];
        }

        return ids.Contains(answer)
            ? answer
            : throw new OAuthException(OAuthException.Cancelled, "the login was cancelled");
    }

    private static (List<string> Positional, Dictionary<string, string?> Flags) Parse(IEnumerable<string> args)
    {
        var positional = new List<string>();
        var flags = new Dictionary<string, string?>(StringComparer.Ordinal);
        using var e = args.GetEnumerator();
        while (e.MoveNext())
        {
            var arg = e.Current;
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positional.Add(arg);
                continue;
            }

            var name = arg[2..];
            var eq = name.IndexOf('=', StringComparison.Ordinal);
            if (eq >= 0)
            {
                flags[name[..eq]] = name[(eq + 1)..];
            }
            else if (name is "client-id" or "enterprise-url")
            {
                flags[name] = e.MoveNext()
                    ? e.Current
                    : throw new OAuthException(OAuthException.Misconfigured, "--" + name + " needs a value");
            }
            else
            {
                flags[name] = null;
            }
        }

        return (positional, flags);
    }

    /// <summary>Vendor text printed as one line: controls stripped and line breaks folded, so it can't add a line that passes for ours. Upstream's <c>oneLine</c>.</summary>
    internal static string OneLine(string text) => NewlineRuns().Replace(TextRules.SanitizeText(text), " ");

    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex NewlineRuns();

    /// <summary>Vendor text is untrusted: escape sequences are stripped whole, and the other terminal control characters are dropped.</summary>
    internal static string Clean(string text) => E2E.Reports.TerminalFormat.Clean(text);

    /// <summary>Opens the sign-in URL in the browser. A test seam, as upstream's <c>io.openUrl</c>.</summary>
    internal static Action<string> OpenUrl { get; set; } = OpenBrowser;

    private static void OpenBrowser(string url)
    {
        if (BrowserStart(url) is not { } start)
        {
            return;
        }

        try
        {
            using var _ = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No opener: the URL is printed above.
        }
    }

    /// <summary>The vendor's URL is untrusted: only an absolute http or https URL reaches the OS, never a file, a protocol handler, or text an opener could read as an option.</summary>
    internal static ProcessStartInfo? BrowserStart(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            return new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true };
        }

        return new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open")
        {
            ArgumentList = { uri.AbsoluteUri },
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
    }
}
