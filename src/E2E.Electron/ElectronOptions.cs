// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Electron;

/// <summary>
/// Options of the Electron engine: what the engine is given. The app under test is the target's <c>app</c> (<c>appPath</c>,
/// <c>launchArguments</c>); these options only say how the engine starts Electron and reads its windows. Port of upstream's
/// <c>ElectronOptions</c> in <c>options.ts</c>.
/// </summary>
public sealed record ElectronOptions
{
    /// <summary>
    /// The executable to start: a packaged app's binary, or an Electron binary of your own; relative to the project root. Default: the
    /// <c>electron</c> package installed in the project, which runs the target's <c>app.appPath</c>.
    /// </summary>
    public string? ExecutablePath { get; init; }

    /// <summary>
    /// Variables added to the app's environment. The app does not get the run's environment, only what a process needs to start and draw
    /// (<c>PATH</c>, <c>HOME</c>, the locale, the display): pass anything else it reads here.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Env { get; init; }

    /// <summary>The directory the app's process starts in: absolute, or relative to the project root. Default: the project root.</summary>
    public string? Cwd { get; init; }

    /// <summary>The attribute <c>getByTestId</c> reads. Default <c>data-testid</c>.</summary>
    public string? TestIdAttribute { get; init; }

    /// <summary>
    /// How long the engine waits after an action the agent took before the agent observes again, in milliseconds. A test's own steps never
    /// wait: <c>expect</c> polls their outcome. Default 100. Upstream's <c>settle</c>, whose <c>false</c> is <see cref="Settle"/>.
    /// </summary>
    public int? SettleMilliseconds { get; init; }

    /// <summary>False skips the wait (upstream's <c>settle: false</c>). .NET-only split of the <c>number | false</c> union.</summary>
    public bool Settle { get; init; } = true;

    /// <summary>
    /// Emulates a touchscreen in every window. <c>tap()</c>, <c>doubleTap()</c>, <c>check()</c>, <c>uncheck()</c>, <c>longPress()</c>,
    /// <c>dragTo()</c>, <c>swipe()</c>, and the taps at a point send touch events; <c>click()</c>, <c>dblclick()</c>, <c>hover()</c>,
    /// <c>secondaryTap()</c>, <c>screen.mouse</c>, and every other pointer action stay mouse input. Default <c>false</c>. Upstream's
    /// <c>touchscreen</c>.
    /// </summary>
    public bool? Touchscreen { get; init; }
}

/// <summary>The options with defaults applied, checked once at config load. Port of upstream's <c>ResolvedElectronOptions</c>.</summary>
public sealed record ResolvedElectronOptions(
    string? ExecutablePath,
    IReadOnlyDictionary<string, string> Env,
    string? Cwd,
    string TestIdAttribute,
    int SettleMs,
    bool Touchscreen = false
);

/// <summary>What <c>app.open()</c> was given, checked. Upstream's return shape of <c>checkLaunchOptions</c>.</summary>
/// <param name="Restart">Whether the app is launched again when it runs.</param>
/// <param name="Extra">The arguments, variables, and directory of the test's own, or null when it gave none.</param>
public sealed record CheckedLaunchOptions(bool Restart, LaunchExtra? Extra = null);

/// <summary>.NET-only holder name (C# has no free functions): the functions and constants of upstream's <c>options.ts</c>.</summary>
public static partial class ElectronOptionsResolver
{
    /// <summary>Variables no app is started with, whoever sets them, by their upper-case names. Upstream's <c>REFUSED_ENV</c>.</summary>
    public static IReadOnlySet<string> RefusedEnv { get; } =
        new HashSet<string>(["ELECTRON_RUN_AS_NODE", "NODE_OPTIONS"], StringComparer.Ordinal);

    private const int DefaultSettleMs = 100;

    /// <summary>
    /// Why the engine refuses a launch argument it owns, or null: Chromium's profile directory (every attempt gets an empty one), and the
    /// inspector and the DevTools transport the engine drives the app through (a fixed port would also collide between workers).
    /// Upstream's <c>ownedArgument</c>; <paramref name="windows"/> stands for <c>platform === 'win32'</c>.
    /// </summary>
    public static string? OwnedArgument(string argument, bool? windows = null)
    {
        // On Windows Chromium also reads `/` as a switch prefix and trims U+0085 (NEXT LINE), which JavaScript's `String.prototype.trim` keeps; elsewhere `/...` is a path.
        var trimmed = windows ?? OperatingSystem.IsWindows() ? WindowsTrim(argument) : TrimJs(argument);
        if (UserDataDir().IsMatch(trimmed))
        {
            return "must not set --user-data-dir: the engine gives every attempt an empty one of its own";
        }

        var port = DebugPort().Match(trimmed);
        return port.Success
            ? $"must not set --{port.Groups[1].Value.ToLowerInvariant()}: the engine opens the inspector and the DevTools pipe it drives the app through itself"
            : null;
    }

    /// <summary>Checks the target's <c>app.launchArguments</c>: the app's own switches and Chromium's, none of the engine's. Upstream's <c>checkLaunchArguments</c>.</summary>
    public static void CheckLaunchArguments(IReadOnlyList<string>? launchArguments)
    {
        // .NET-only: the list-content check core used to run for every engine (upstream moved it into its desktop and mobile engines).
        for (var index = 0; launchArguments is not null && index < launchArguments.Count; index++)
        {
            if (launchArguments[index] is null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"app.launchArguments must be an array of strings; item {index} is null"
                );
            }

            if (launchArguments[index].Contains('\0', StringComparison.Ordinal))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"app.launchArguments item {index} holds a NUL character"
                );
            }
        }

        var owned = launchArguments?.Select(argument => OwnedArgument(argument)).FirstOrDefault(r => r is not null);
        if (owned is not null)
        {
            throw new ConfigurationException("INVALID_CONFIG", $"app.launchArguments {owned}");
        }
    }

    /// <summary>Checks the option bag the way every config option is checked. Upstream's <c>resolveOptions</c>.</summary>
    public static ResolvedElectronOptions Resolve(ElectronOptions? options)
    {
        var bag = options ?? new ElectronOptions();
        if (bag.ExecutablePath is { Length: 0 })
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "electron({ executablePath }) must be a path to an executable"
            );
        }

        CheckEnv("electron({ env })", bag.Env, false);
        CheckCwdShape("electron({ cwd })", bag.Cwd, false);
        if (bag.TestIdAttribute is { } attribute && !AttributeName().IsMatch(attribute))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"electron({{ testIdAttribute }}) must be an attribute name such as \"data-testid\", got \"{attribute}\""
            );
        }

        if (bag.SettleMilliseconds is < 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "electron({ settle }) must be a whole number of milliseconds, or false"
            );
        }

        return new ResolvedElectronOptions(
            bag.ExecutablePath,
            bag.Env ?? new Dictionary<string, string>(),
            bag.Cwd,
            bag.TestIdAttribute ?? "data-testid",
            bag.Settle ? bag.SettleMilliseconds ?? DefaultSettleMs : 0,
            bag.Touchscreen ?? false
        );
    }

    /// <summary>Checks that <c>cwd</c> names a directory a process can start in, from the project root. Upstream's <c>checkCwd</c>.</summary>
    public static void CheckCwd(string label, string projectRoot, string? cwd, bool testInput)
    {
        if (CwdProblem(label, projectRoot, cwd) is { } problem)
        {
            throw Refusal(testInput, problem);
        }
    }

    /// <summary>Why <c>cwd</c> names no directory a process can start in, or null when it does. Upstream's <c>cwdProblem</c>.</summary>
    public static string? CwdProblem(string label, string projectRoot, string? cwd)
    {
        if (cwd is null)
        {
            return null;
        }

        var resolved = Path.GetFullPath(cwd, projectRoot);
        return Directory.Exists(resolved) ? null : $"{label} names {resolved}, which is not a directory";
    }

    /// <summary>What <c>app.open()</c> takes. Upstream's <c>LAUNCH_KEYS</c>.</summary>
    private static readonly string[] s_launchKeys = ["launchArguments", "env", "cwd", "restart"];

    /// <summary>
    /// What <c>app.open()</c> was given, checked: the arguments, variables, and directory one test adds to its launches. Upstream's
    /// <c>checkLaunchOptions</c>; the wrong-type checks of its untyped bag are the C# type's.
    /// </summary>
    public static CheckedLaunchOptions CheckLaunchOptions(ElectronAppOpenOptions? options, string projectRoot) =>
        CheckLaunchOptions((object?)options, projectRoot);

    /// <summary>The same check of what the engine contract forwards, whose type is not known yet, as upstream's <c>options: unknown</c>.</summary>
    internal static CheckedLaunchOptions CheckLaunchOptions(object? given, string projectRoot)
    {
        if (given is null)
        {
            return new CheckedLaunchOptions(false);
        }

        Internal.Options.RejectUnknownKeys("app.open() options", given, typeof(ElectronAppOpenOptions), s_launchKeys);
        var options = given switch
        {
            ElectronAppOpenOptions electron => electron,
            AppOpenOptions core => new ElectronAppOpenOptions { Restart = core.Restart, Timeout = core.Timeout },
            // .NET-only: an untyped bag with known names would otherwise launch without them.
            _ => throw new TestException("INVALID_ARGUMENT", "app.open() options must be ElectronAppOpenOptions"),
        };

        if (FixtureArguments.HoldsSecret(options.LaunchArguments) || FixtureArguments.HoldsSecret(options.Env))
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                "app.open() cannot take a secret in its arguments or variables"
            );
        }

        var (launchArguments, env, cwd) = (options.LaunchArguments, options.Env, options.Cwd);
        if (launchArguments is null && env is null && cwd is null)
        {
            return new CheckedLaunchOptions(options.Restart);
        }

        var args = launchArguments ?? [];
        // The type says string; a null gets past it with `null!` or a binder, as upstream's `typeof argument !== 'string'` refuses.
        if (args.Any(argument => argument is null))
        {
            throw Refusal(true, "app.open({ launchArguments }) must be a list of strings");
        }

        var owned = args.Select(argument => OwnedArgument(argument)).FirstOrDefault(reason => reason is not null);
        if (owned is not null)
        {
            throw Refusal(true, $"app.open({{ launchArguments }}) {owned}");
        }

        CheckEnv("app.open({ env })", env, true);
        CheckCwdShape("app.open({ cwd })", cwd, true);
        CheckCwd("app.open({ cwd })", projectRoot, cwd, true);
        return new CheckedLaunchOptions(
            options.Restart,
            new LaunchExtra([.. args], new Dictionary<string, string>(env ?? new Dictionary<string, string>()), cwd)
        );
    }

    /// <summary>A config's mistake is a configuration error; a test's call with the same mistake is the test's.</summary>
    private static E2EException Refusal(bool testInput, string message) =>
        testInput
            ? new TestException("INVALID_ARGUMENT", message)
            : new ConfigurationException("INVALID_CONFIG", message);

    /// <summary>Checks variables for the app's environment: names to strings, none of the ones no app is started with.</summary>
    private static void CheckEnv(string label, IReadOnlyDictionary<string, string>? env, bool testInput)
    {
        if (env is null)
        {
            return;
        }

        // The type says string; a null value gets past it with `null!` or a binder, as upstream's `typeof value !== 'string'` refuses.
        if (env.Values.Any(value => value is null))
        {
            throw Refusal(testInput, $"{label} must be an object of variable name to string value");
        }

        var invalid = env.Keys.FirstOrDefault(name => name.Length == 0 || name.Contains('=', StringComparison.Ordinal));
        if (invalid is not null)
        {
            throw Refusal(
                testInput,
                $"{label} must not have {(invalid.Length == 0 ? "an empty variable name" : "a variable name containing \"=\"")}"
            );
        }

        // Windows reads a variable's name in any case.
        var refused = env.Keys.FirstOrDefault(name => RefusedEnv.Contains(name.ToUpperInvariant()));
        if (refused is not null)
        {
            throw Refusal(
                testInput,
                $"{label} must not set {refused}: {(refused.Equals("NODE_OPTIONS", StringComparison.OrdinalIgnoreCase) ? "the engine starts the app with its own Node.js switches" : "it starts the binary as plain Node.js, which opens no window")}"
            );
        }
    }

    private static void CheckCwdShape(string label, string? cwd, bool testInput)
    {
        if (cwd is { Length: 0 })
        {
            throw Refusal(testInput, $"{label} must be a path to a directory");
        }
    }

    /// <summary>
    /// JavaScript's <c>String.prototype.trim</c>: the white space and line terminators of ECMAScript. .NET's <c>Trim</c> also removes U+0085
    /// (NEXT LINE), which JavaScript keeps, and keeps U+FEFF, which JavaScript removes.
    /// </summary>
    private static string TrimJs(string value) => value.Trim(s_jsWhiteSpace);

    /// <summary>The white space and line terminators ECMAScript trims.</summary>
    private static readonly char[] s_jsWhiteSpace =
    [
        '\t',
        '\n',
        '\v',
        '\f',
        '\r',
        ' ',
        '\u00A0',
        '\u1680',
        '\u2000',
        '\u2001',
        '\u2002',
        '\u2003',
        '\u2004',
        '\u2005',
        '\u2006',
        '\u2007',
        '\u2008',
        '\u2009',
        '\u200A',
        '\u2028',
        '\u2029',
        '\u202F',
        '\u205F',
        '\u3000',
        '\uFEFF',
    ];

    private static string WindowsTrim(string value)
    {
        var trimmed = value.Trim(['\u0085', .. value.Where(char.IsWhiteSpace).Distinct()]);
        return trimmed.StartsWith('/') ? "-" + trimmed[1..] : trimmed;
    }

    [GeneratedRegex(@"^--?user-data-dir(?:=|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex UserDataDir();

    [GeneratedRegex(
        @"^--?(inspect(?:-(?:brk(?:-node)?|port|publish-uid))?|debug-port|remote-debugging-port|remote-debugging-pipe)(?:=|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex DebugPort();

    /// <summary>An attribute name the document grammar accepts (XML <c>Name</c>, ASCII). Upstream's <c>ATTRIBUTE_NAME</c>.</summary>
    [GeneratedRegex(@"^[A-Za-z_:][A-Za-z0-9_:.\-]*\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex AttributeName();
}
