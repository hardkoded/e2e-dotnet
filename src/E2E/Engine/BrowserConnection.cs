// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>A browser the engine launches (upstream <c>BrowserName</c>).</summary>
public enum BrowserName
{
    /// <summary>Chromium, the default.</summary>
    Chromium,

    /// <summary>Firefox.</summary>
    Firefox,

    /// <summary>WebKit.</summary>
    Webkit,
}

/// <summary>A CDP connection endpoint and its handshake headers, resolved together (upstream <c>CdpTarget</c>). A bare endpoint converts implicitly.</summary>
public sealed record CdpTarget
{
    /// <summary>The <c>ws://</c>, <c>wss://</c>, or <c>http://</c> DevTools URL.</summary>
    public required string Endpoint { get; init; }

    /// <summary>Headers sent with the CDP handshake only, never with the page's own requests.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>Wraps an endpoint that needs no handshake headers.</summary>
    public static implicit operator CdpTarget(string endpoint) => new() { Endpoint = endpoint };
}

/// <summary>What a feature adds to the launch of a browser (upstream <c>BrowserLaunchOptions</c>).</summary>
internal sealed record BrowserLaunchOptions
{
    /// <summary>Command-line arguments, after the browser's own.</summary>
    public IReadOnlyList<string>? Args { get; init; }

    /// <summary>Firefox preferences, as <c>about:config</c> names them: a string, a number, or a boolean.</summary>
    public IReadOnlyDictionary<string, object>? Preferences { get; init; }
}

/// <summary>What <see cref="BrowserConnection.AcquireAsync"/> launches or attaches to (upstream <c>BrowserAcquireOptions</c>).</summary>
internal sealed record BrowserAcquireOptions
{
    /// <summary>Which browser to launch.</summary>
    public BrowserName Name { get; init; } = BrowserName.Chromium;

    /// <summary>Whether the browser opens headed.</summary>
    public bool Headed { get; init; }

    /// <summary>How long a local launch may take (upstream <c>timeoutMs</c>).</summary>
    public required TimeSpan Timeout { get; init; }

    /// <summary>Whether a Chromium launch keeps its OS sandbox on; other browsers ignore it.</summary>
    public bool ChromiumSandbox { get; init; }

    /// <summary>
    /// The window scale of a sized Chromium launch (upstream <c>deviceScaleFactor</c>); <see langword="null"/> without a viewport.
    /// A headed window at another scale than the context's makes input inside nested cross-site iframes miss its target.
    /// </summary>
    public double? DeviceScaleFactor { get; init; }

    /// <summary>What the engine's options add to a launch; a browser <see cref="Connect"/> attaches to was started elsewhere and takes none (upstream <c>launch</c>).</summary>
    public BrowserLaunchOptions? Launch { get; init; }

    /// <summary>Attaches to a remote browser in place of a local launch; it runs again on a relaunch (upstream <c>connect</c>).</summary>
    public Func<Task<IBrowser>>? Connect { get; init; }
}

/// <summary>
/// The browser connection, as upstream <c>browser-connection.ts</c>: every attach goes through one bounded dial, and an instance
/// holds one launched browser, launching it on the first <see cref="AcquireAsync"/> and again when it crashed or disconnected.
/// </summary>
internal sealed partial class BrowserConnection(
    IPlaywright playwright,
    Func<IPlaywright, BrowserAcquireOptions, Task<IBrowser>>? launchLocal = null
)
{
    /// <summary>What a failed connection with handshake headers says, in place of an error that may echo them.</summary>
    internal const string CdpConnectionFailed =
        "CDP connection failed; check the endpoint, handshake headers, and connection timeout";

    /// <summary>Every browser Playwright installs, in the order the CLI lists them (upstream <c>BROWSER_NAMES</c>). The engine launches each of them.</summary>
    public static readonly IReadOnlyList<string> BrowserNames = ["chromium", "firefox", "webkit"];

    private readonly object _gate = new();
    private Task<IBrowser>? _pending;
    private bool _selectorsRegistered;

    /// <summary>Whether <paramref name="name"/> is a browser Playwright installs (upstream <c>isBrowserName</c>).</summary>
    public static bool IsBrowserName(string name)
    {
        return BrowserNames.Contains(name);
    }

    /// <summary>The <see cref="BrowserName"/> of a name <see cref="IsBrowserName"/> accepts.</summary>
    public static BrowserName BrowserNameOf(string name) =>
        name switch
        {
            "firefox" => BrowserName.Firefox,
            "webkit" => BrowserName.Webkit,
            _ => BrowserName.Chromium,
        };

    /// <summary>The name <c>playwright install</c> and upstream's <c>BROWSER_NAMES</c> use for <paramref name="name"/>.</summary>
    public static string NameOf(BrowserName name)
    {
        return name switch
        {
            BrowserName.Firefox => "firefox",
            BrowserName.Webkit => "webkit",
            _ => "chromium",
        };
    }

    /// <summary>
    /// Chromium's sandbox is on where it starts out of the box (upstream <c>defaultChromiumSandbox</c>). On Linux it needs
    /// unprivileged user namespaces, which root, most containers, and Ubuntu 23.10+ refuse, so there it is opt-in.
    /// </summary>
    public static bool DefaultChromiumSandbox(OSPlatform? platform = null) =>
        (platform ?? CurrentPlatform()) != OSPlatform.Linux;

    /// <summary>The host platform of this process (upstream's <c>process.platform</c>), as an <see cref="OSPlatform"/>.</summary>
    internal static OSPlatform CurrentPlatform() =>
        OperatingSystem.IsLinux() ? OSPlatform.Linux
        : OperatingSystem.IsWindows() ? OSPlatform.Windows
        : OSPlatform.OSX;

    /// <summary>The real user id of this process (<c>getuid</c>), or null on Windows or where libc has none (upstream's <c>process.getuid?.()</c>).</summary>
    internal static int? CurrentUid()
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return (int)GetUserId();
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [DllImport("libc", EntryPoint = "getuid")]
    private static extern uint GetUserId();

    /// <summary>What a launch says when Chromium's sandbox cannot start (upstream's <c>CHROMIUM_SANDBOX_PROBLEM</c>).</summary>
    internal const string ChromiumSandboxProblem =
        "Chromium failed to launch because its sandbox cannot start on this host. Set WebEngineOptions.ChromiumSandbox to false to launch without the sandbox.";

    /// <summary>What Chromium prints when its sandbox cannot start (upstream's <c>CHROMIUM_SANDBOX_FAILURE</c>).</summary>
    [GeneratedRegex(
        "Chromium sandboxing failed!|No usable sandbox|Running as root without --no-sandbox|Failed to move to new namespace|namespace.*Operation not permitted",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000
    )]
    internal static partial Regex ChromiumSandboxFailure();

    /// <summary>
    /// Launches the browser locally (upstream <c>launchLocal</c>). A launch this host cannot run fails with <c>UNSUPPORTED_CAPABILITY</c> before
    /// Playwright starts a browser. A sandbox that cannot start fails with Playwright's whole launch call log; the engine error names the option instead.
    /// </summary>
    internal static async Task<IBrowser> LaunchLocalAsync(IPlaywright playwright, BrowserAcquireOptions options)
    {
        if (WebEngineAdapter.LaunchSupportProblem(options.Name, options.Headed) is { } problem)
        {
            throw new ConfigurationException(EngineErrorCodes.UnsupportedCapability, problem);
        }

        // Upstream's `RUNNER_OWNS_SIGNALS`: a Ctrl-C must not close the browser under a run that is still tearing down.
        var launch = new BrowserTypeLaunchOptions
        {
            Headless = !options.Headed,
            Timeout = (float)options.Timeout.TotalMilliseconds,
            HandleSIGINT = false,
            HandleSIGTERM = false,
            HandleSIGHUP = false,
        };
        if (options.Name == BrowserName.Chromium)
        {
            launch.ChromiumSandbox = options.ChromiumSandbox;
        }

        // A headless launch is Playwright's headless shell, never the full build.
        launch.Args = ChromiumArgs(options, fullBuild: false);

        if (options.Launch?.Preferences is { } preferences)
        {
            launch.FirefoxUserPrefs = new Dictionary<string, object>(preferences);
        }

        try
        {
            return await BrowserType(playwright, options.Name).LaunchAsync(launch).ConfigureAwait(false);
        }
        catch (PlaywrightException cause)
            when (options.Name == BrowserName.Chromium
                && options.ChromiumSandbox
                && ChromiumSandboxFailure().IsMatch(cause.Message)
            )
        {
            // No inner exception: the runner follows the chain into the surfaced message, which would put the call log back.
            throw new EngineException(EngineErrorCodes.EngineFailure, ChromiumSandboxProblem, retryable: false);
        }
    }

    /// <summary>
    /// The arguments a launch adds to Playwright's own (upstream <c>chromiumArgs</c>): the feature's arguments, and the window scale
    /// for a headed or full-build Chromium, which the headless shell does not need.
    /// </summary>
    internal static string[] ChromiumArgs(BrowserAcquireOptions options, bool fullBuild)
    {
        List<string> args = [.. options.Launch?.Args ?? []];
        if (
            options.Name == BrowserName.Chromium
            && options.DeviceScaleFactor is { } deviceScaleFactor
            && (options.Headed || fullBuild)
        )
        {
            args.Add(string.Create(CultureInfo.InvariantCulture, $"--force-device-scale-factor={deviceScaleFactor}"));
        }

        return [.. args];
    }

    /// <summary>
    /// Registers the engine's selector engines before any context exists, so every context the driver creates carries them. Every
    /// locator needs them (upstream <c>registerSelectorEngines</c>). On Chromium each engine runs in Playwright's
    /// utility world (a content script), as upstream runs its engine scripts in an isolated world there (e2e-inc/e2e#3954); on Firefox
    /// and WebKit they stay in the page's main world, as upstream keeps them there.
    /// </summary>
    internal static async Task RegisterSelectorEnginesAsync(
        IPlaywright playwright,
        BrowserName browser = BrowserName.Chromium
    )
    {
        var isolated = browser == BrowserName.Chromium;
        foreach (var (name, source, contentScript) in SelectorEngines.All)
        {
            await playwright
                .Selectors.RegisterAsync(
                    name,
                    new SelectorsRegisterOptions
                    {
                        Script = "(" + source + ")()",
                        ContentScript = isolated || contentScript,
                    }
                )
                .ConfigureAwait(false);
        }

        foreach (var (name, source) in SelectorEngines.ContentScripts)
        {
            await playwright
                .Selectors.RegisterAsync(
                    name,
                    new SelectorsRegisterOptions { Script = "(" + source + ")()", ContentScript = true }
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>Maps a browser name to its Playwright <see cref="IBrowserType"/> (upstream <c>browserType</c>).</summary>
    public static IBrowserType BrowserType(IPlaywright playwright, BrowserName name)
    {
        return name switch
        {
            BrowserName.Firefox => playwright.Firefox,
            BrowserName.Webkit => playwright.Webkit,
            _ => playwright.Chromium,
        };
    }

    /// <summary>
    /// Attaches to a Chromium over CDP, failing once <paramref name="timeout"/> passes
    /// without an answer instead of holding the caller.
    /// </summary>
    public static async Task<IBrowser> ConnectCdpAsync(
        IPlaywright playwright,
        CdpTarget target,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        // Upstream registers its Playwright selector engines first; the port reads the page with its own script and registers none.
        cancellationToken.ThrowIfCancellationRequested();
        var options = new BrowserTypeConnectOverCDPOptions { Timeout = (float)timeout.TotalMilliseconds };
        if (target.Headers is { } headers)
        {
            options.Headers = [.. headers];
        }

        try
        {
            return await playwright.Chromium.ConnectOverCDPAsync(target.Endpoint, options).ConfigureAwait(false);
        }
        catch (Exception cause) when (target.Headers is not null && cause is not OperationCanceledException)
        {
            // Connection errors can echo credentials in altered forms, so retain only their type.
            throw cause is TimeoutException
                ? new TimeoutException(CdpConnectionFailed)
                : new PlaywrightException(CdpConnectionFailed);
        }
    }

    /// <summary>
    /// Attaches to a Playwright server, or a grid that hosts one, with Playwright's own protocol, under the same bound as
    /// <see cref="ConnectCdpAsync"/>. .NET-only. The browser has no context yet: the caller opens its own.
    /// </summary>
    public static Task<IBrowser> ConnectPlaywrightAsync(
        IPlaywright playwright,
        string endpoint,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return playwright.Chromium.ConnectAsync(
            endpoint,
            new BrowserTypeConnectOptions { Timeout = (float)timeout.TotalMilliseconds }
        );
    }

    /// <summary>
    /// Returns a connected browser, launching or relaunching as needed (upstream <c>acquire</c>). A caller that finds a launch in flight
    /// waits for it, and goes through the acquire again if it failed or its browser is gone.
    /// </summary>
    public async Task<IBrowser> AcquireAsync(BrowserAcquireOptions options)
    {
        while (true)
        {
            Task<IBrowser>? cached;
            Task<IBrowser>? launching = null;
            lock (_gate)
            {
                cached = _pending;
                if (cached is null)
                {
                    // Set before anything awaits: a dispose that arrives meanwhile closes the browser this launch produces,
                    // and a second caller waits for it instead of launching another.
                    launching = _pending = LaunchAsync(options);
                }
            }

            if (launching is not null)
            {
                try
                {
                    return await launching.ConfigureAwait(false);
                }
                catch
                {
                    lock (_gate)
                    {
                        if (_pending == launching)
                        {
                            _pending = null;
                        }
                    }

                    throw;
                }
            }

            await ((Task)cached!).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (cached.IsCompletedSuccessfully && cached.Result.IsConnected)
            {
                return cached.Result;
            }

            lock (_gate)
            {
                if (_pending == cached)
                {
                    _pending = null;
                }
            }
        }
    }

    /// <summary>Closes the connection, including a launch still in flight; idempotent and best-effort (upstream <c>dispose</c>).</summary>
    public async Task DisposeAsync()
    {
        Task<IBrowser>? pending;
        lock (_gate)
        {
            pending = _pending;
            _pending = null;
        }

        if (pending is null)
        {
            return;
        }

        if (!pending.IsCompleted)
        {
            // A launch still in flight may wait on a provider that answers only after this dispose returns: close what it produces
            // when it lands, instead of holding the dispose (and the lease release after it) on it.
            _ = pending.ContinueWith(
                static done => CloseQuietlyAsync(done.Result),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default
            );
            return;
        }

        if (pending.IsCompletedSuccessfully)
        {
            await CloseQuietlyAsync(pending.Result).ConfigureAwait(false);
        }
    }

    private static async Task CloseQuietlyAsync(IBrowser browser)
    {
        try
        {
            await browser.CloseAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Disposal is best-effort: a browser that is already gone is as closed as the close would leave it.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Nothing is left to close.
            return;
        }
    }

    private async Task<IBrowser> LaunchAsync(BrowserAcquireOptions options)
    {
        // Upstream registers its selector engines here, once per process; the port's driver belongs to one connection.
        if (!_selectorsRegistered)
        {
            await RegisterSelectorEnginesAsync(playwright, options.Name).ConfigureAwait(false);
            _selectorsRegistered = true;
        }

        return options.Connect is { } connect
            ? await connect().ConfigureAwait(false)
            : await (launchLocal ?? LaunchLocalAsync)(playwright, options).ConfigureAwait(false);
    }
}
