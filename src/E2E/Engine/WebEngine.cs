// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>A page size in CSS pixels.</summary>
public sealed record WebViewport(int Width, int Height)
{
    /// <summary>The size every attempt's page starts with unless the options say otherwise: 1280 by 720.</summary>
    public static WebViewport Default { get; } = new(1280, 720);
}

/// <summary>
/// How the engine's own screencast of the page records an attempt that records video: the frame size and the JPEG quality
/// of the frames it encodes. Which attempts record is the config's <c>video</c>, not an engine option. Upstream's
/// <c>WebScreencastOptions</c>.
/// </summary>
public sealed record WebScreencastOptions
{
    /// <summary>The frame size in whole pixels. Defaults to the page's viewport size when the segment starts.</summary>
    public WebViewport? Size { get; init; }

    /// <summary>The JPEG quality of the frames, 0 through 100. Defaults to Playwright's.</summary>
    public int? Quality { get; init; }
}

/// <summary>
/// A script every document runs before the page's own, in every tab and
/// frame: JavaScript source, a file of it, or a function source the page
/// calls. A string converts to source.
/// </summary>
public sealed class WebInitScript
{
    private WebInitScript(string? source, string? path, string? function)
    {
        Source = source;
        Path = path;
        Function = function;
    }

    /// <summary>The JavaScript source, or <see langword="null"/> for a file or a function.</summary>
    public string? Source { get; }

    /// <summary>The file of JavaScript source, relative to the project root, or <see langword="null"/> for source or a function.</summary>
    public string? Path { get; }

    /// <summary>
    /// The source of a function the page calls, such as <c>() =&gt; { ... }</c>,
    /// or <see langword="null"/> for source or a file. It cannot close over test
    /// variables; <c>Browser.AddInitScriptAsync</c> passes it one JSON argument.
    /// </summary>
    public string? Function { get; }

    public static WebInitScript FromSource(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new WebInitScript(source, null, null);
    }

    public static WebInitScript FromPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new WebInitScript(null, path, null);
    }

    public static WebInitScript FromFunction(string function)
    {
        ArgumentNullException.ThrowIfNull(function);
        return new WebInitScript(null, null, function);
    }

    public static implicit operator WebInitScript(string source) => FromSource(source);

    /// <summary>The step label of this script (upstream's <c>initScriptLabel</c>): the file a path names, else its kind, never its source.</summary>
    internal string Label() => Path ?? (Function is null ? "source" : "function");

    /// <summary>Why this script cannot run, or <see langword="null"/>.</summary>
    internal string? Problem() => Path is { Length: 0 } ? "path must be a non-empty string" : null;

    /// <summary>
    /// The page source: the source itself, a function called with its JSON
    /// <paramref name="argument"/> written as a literal (<c>undefined</c> when none is given), or the file's
    /// text with a <c>sourceURL</c>, so a stack trace in the page names it. A
    /// file that cannot be read throws what <paramref name="fail"/> makes of the problem.
    /// </summary>
    internal async Task<string> ReadAsync(
        string? argument,
        string projectRoot,
        Func<string, Exception, Exception> fail,
        CancellationToken cancellationToken
    )
    {
        if (Source is not null)
        {
            return Source;
        }

        if (Function is not null)
        {
            return "(" + Function + "\n)(" + (argument is null ? "undefined" : JsonLiteral(argument)) + ");";
        }

        var file = Path!;
        try
        {
            file = System.IO.Path.GetFullPath(file, projectRoot);
            return await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false)
                + "\n//# sourceURL="
                + file.ReplaceLineEndings("");
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            var cause = ex is FileNotFoundException or DirectoryNotFoundException ? "ENOENT" : ex.Message;
            throw fail("path cannot be read: " + file + " (" + cause + ")", ex);
        }
    }

    /// <summary>
    /// The argument as a JavaScript literal (upstream's <c>jsonLiteral</c>), so a page that replaced <c>JSON.parse</c> cannot change it.
    /// An own <c>__proto__</c> key is computed, since a plain one would set the prototype.
    /// </summary>
    private static string JsonLiteral(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var literal = new System.Text.StringBuilder(json.Length);
        Write(document.RootElement);
        return literal.ToString();

        void Write(System.Text.Json.JsonElement value)
        {
            switch (value.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Array:
                    literal.Append('[');
                    var index = 0;
                    foreach (var item in value.EnumerateArray())
                    {
                        literal.Append(index++ == 0 ? "" : ",");
                        Write(item);
                    }

                    literal.Append(']');
                    break;
                case System.Text.Json.JsonValueKind.Object:
                    literal.Append('{');
                    var member = 0;
                    foreach (var property in value.EnumerateObject())
                    {
                        // The name as written: System.Text.Json cannot decode one that holds a lone surrogate.
                        var name = System.Text.Encoding.UTF8.GetString(
                            System.Runtime.InteropServices.JsonMarshal.GetRawUtf8PropertyName(property)
                        );
                        var proto =
                            !LoneSurrogateJavaScriptEncoder.HoldsLoneSurrogateEscape(name)
                            && property.NameEquals("__proto__");
                        literal
                            .Append(member++ == 0 ? "" : ",")
                            .Append(proto ? "[\"" + name + "\"]" : "\"" + name + "\"")
                            .Append(':');
                        Write(property.Value);
                    }

                    literal.Append('}');
                    break;
                default:
                    literal.Append(value.GetRawText());
                    break;
            }
        }
    }
}

/// <summary>
/// Attach to a remote Chromium over CDP instead of launching one. Supplying
/// <see cref="ReconnectEndpoint"/> opts into a persistent context instead.
/// </summary>
public sealed class WebConnectOptions
{
    /// <summary>
    /// Resolves the CDP endpoint (a <c>ws://</c>, <c>wss://</c>, or <c>http://</c> DevTools URL), or a <see cref="CdpTarget"/>
    /// that carries the handshake headers it needs with it.
    /// Called when each attempt starts, so a hosted endpoint provisioned per run can be used.
    /// With <see cref="ReconnectEndpoint"/>, each call must provision a fresh, dedicated browser.
    /// </summary>
    public required Func<CancellationToken, Task<CdpTarget>> CdpEndpoint { get; init; }

    /// <summary>
    /// Opts into a dedicated persistent remote context. <see cref="CdpEndpoint"/> provisions
    /// a fresh browser at each attempt start; this resolver reconnects to that
    /// same browser after a transport drop. Called once before the next
    /// operation, within its budget. The original browser and page must survive.
    /// Dispatched operations are never retried. The host owns browser cleanup.
    /// Context replacement, headers, the app's basicAuth, userAgent, locale, and timezoneId are unavailable in this mode.
    /// </summary>
    public Func<CancellationToken, Task<CdpTarget>>? ReconnectEndpoint { get; init; }
}

/// <summary>Options of the browser engine: how it drives the app.</summary>
public sealed class WebEngineOptions
{
    /// <summary>Runs Chromium without a window. When unset, <c>E2E_HEADLESS=0</c> or <c>false</c> shows the window; headless otherwise.</summary>
    public bool? Headless { get; init; }

    /// <summary>
    /// Whether a locally launched Chromium runs with its OS sandbox on; default <see langword="true"/> on macOS and Windows,
    /// <see langword="false"/> on Linux. A browser reached through <see cref="Connect"/> or <see cref="Browser"/> is launched by its host,
    /// and Firefox and WebKit have no such option, so none of them read it.
    /// </summary>
    public bool? ChromiumSandbox { get; init; }

    /// <summary>
    /// Whether every client launches a browser of its own instead of sharing the worker's, closed with its client; default
    /// <see langword="false"/>. A client can ask for the opposite for itself with <see cref="WebLaunchOptions.DedicatedProcess"/>. Needs a browser the
    /// engine launches: <see cref="Connect"/> and <see cref="Browser"/> refuse it (<c>INVALID_CONFIG</c>). Upstream's <c>dedicatedProcess</c>.
    /// </summary>
    public bool DedicatedProcess { get; init; }

    /// <summary>
    /// Initial viewport of every attempt's page; default 1280 by 720. <see langword="null"/>
    /// emulates no size: the page fills the browser window, whatever size it has. A side below 1 is <c>INVALID_CONFIG</c>.
    /// On a high-density display, giving a headed <see langword="null"/>-viewport Chromium window a size later, through
    /// <see cref="WebContext.SetViewportAsync(int, int, CancellationToken)"/> or a shared browser's <see cref="WebLaunchOptions.Viewport"/>,
    /// can make actions inside nested cross-site iframes miss their target. Set the size here instead, or launch the client with
    /// <see cref="WebLaunchOptions.DedicatedProcess"/> and a size.
    /// </summary>
    public WebViewport? Viewport { get; init; } = WebViewport.Default;

    /// <summary>
    /// How many device pixels draw one CSS pixel, such as <c>2</c> for a Retina display; default <c>1</c>. <c>screen.screenshot()</c>
    /// is then that many times the viewport on each side, while an observation's pixels stay in CSS pixels. The factor outlives a
    /// state reset and a session restore. Must be a number above 0 and needs a <see cref="Viewport"/> size: <c>Viewport = null</c> leaves
    /// the window at its own scale. A persistent context
    /// (<c>Connect.ReconnectEndpoint</c>, or a provider with <c>Scope = Attempt</c>) refuses it. A headed Chromium window the engine
    /// launches for a set viewport opens at this factor, so the default <c>1</c> looks less sharp on a high-density display such as
    /// Retina; <c>2</c> makes it sharp and doubles each side of saved screenshots.
    /// </summary>
    public double? DeviceScaleFactor { get; init; }

    /// <summary>The attribute that carries an element's test id: what <c>GetByTestId</c> resolves and <see cref="SemanticNode.TestId"/> reports.</summary>
    public string TestIdAttribute { get; init; } = "data-testid";

    /// <summary>
    /// Emulates a touchscreen in every attempt's context. Defaults to <see langword="false"/>.
    /// <para>
    /// Touch operations (<c>tap()</c>, <c>doubleTap()</c>, <c>check()</c>, <c>uncheck()</c>, <c>longPress()</c>, <c>dragTo()</c>, <c>swipe()</c>,
    /// <c>screen.tapAt()</c>, <c>screen.doubleTapAt()</c>, <c>screen.swipe()</c>, and file-chooser taps) dispatch touch input. <c>click()</c>,
    /// <c>dblclick()</c>, <c>hover()</c>, <c>secondaryTap()</c>, and <c>screen.mouse</c> stay mouse input.
    /// </para>
    /// <para>
    /// Chromium only: on Firefox or WebKit the config fails to load with <c>UNSUPPORTED_CAPABILITY</c>. <see langword="true"/> throws
    /// <c>INVALID_CONFIG</c> on a persistent context (<see cref="WebConnectOptions.ReconnectEndpoint"/>, or a provider with
    /// <see cref="BrowserProviderScope.Attempt"/>). Upstream's <c>touchscreen</c>.
    /// </para>
    /// </summary>
    public bool? Touchscreen { get; init; }

    /// <summary>
    /// Headers added to every request the browser sends to the app's origin (the
    /// scheme, host, and port of the session's base URL) or one in
    /// <see cref="CredentialOrigins"/>. A request to any other origin (another port
    /// on the same host, a sibling subdomain, a CDN) goes without them. Each redirect is
    /// checked again, so a redirect from the app to an identity provider does not carry
    /// them there; add a redirect target that needs them to <see cref="CredentialOrigins"/>.
    /// The check is enforced on Chromium; Firefox and WebKit cannot enforce it.
    /// Names are case-insensitive and replace a header the page already sends under the same name.
    /// Routing every request turns the browser's HTTP cache off.
    /// A header the browser sets itself, such as Cookie, Referer, Origin, Host, Proxy-*, or Sec-*, is rejected
    /// (<c>INVALID_CONFIG</c>); Sec-GPC and Accept-Encoding are allowed.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>
    /// More origins that receive <see cref="Headers"/> and the app's <c>basicAuth</c> (see <see cref="EngineStartOptions.BasicAuth"/>),
    /// beyond the app's own: an API host or a redirect target behind the same gate. Exact origins, such as
    /// <c>https://api.example.com</c>; requires <see cref="Headers"/>, or <c>basicAuth</c> on the target's <c>app</c>.
    /// </summary>
    public IReadOnlyList<string>? CredentialOrigins { get; init; }

    /// <summary>The <c>User-Agent</c> the browser sends and <c>navigator.userAgent</c> reports. Defaults to the browser's own.</summary>
    public string? UserAgent { get; init; }

    /// <summary>
    /// The locale every attempt's context runs in, a BCP 47 tag such as <c>de-DE</c>:
    /// what <c>navigator.language</c>, <c>Intl</c> formatting, and the <c>Accept-Language</c>
    /// header report. Defaults to the browser's own. An <c>accept-language</c> entry in
    /// <see cref="Headers"/> beside it is <c>INVALID_CONFIG</c>.
    /// </summary>
    public string? Locale { get; init; }

    /// <summary>
    /// The IANA time zone every attempt's context runs in, such as <c>Europe/Berlin</c>:
    /// what <c>Date</c> and <c>Intl</c> resolve local time against. Defaults to the machine's.
    /// </summary>
    public string? TimezoneId { get; init; }

    /// <summary>
    /// The <c>prefers-color-scheme</c> every page reports from its first paint, to its <c>@media</c> rules and
    /// to <c>matchMedia</c>, as Playwright's own <c>colorScheme</c> context option sets it. Defaults to the
    /// browser's own. <c>Browser.EmulateMediaAsync</c> changes it for the rest of one attempt.
    /// </summary>
    public WebColorScheme? ColorScheme { get; init; }

    /// <summary>
    /// The <c>prefers-reduced-motion</c> every page reports from its first paint, as Playwright's own
    /// <c>reducedMotion</c> context option sets it: <see cref="WebReducedMotion.Reduce"/> lets an app's own rule
    /// turn its animations off, so none races an assertion. Defaults to the browser's own.
    /// <c>Browser.EmulateMediaAsync</c> changes it for the rest of one attempt.
    /// </summary>
    public WebReducedMotion? ReducedMotion { get; init; }

    /// <summary>Scripts every document runs before the page's own, in every tab and frame, in order.</summary>
    public IReadOnlyList<WebInitScript>? InitScripts { get; init; }

    /// <summary>
    /// Launches the browser with WebMCP, the experimental browser API a page registers tools through (<c>--enable-features=WebMCP</c> on
    /// Chromium, two <c>dom.modelcontext</c> preferences on Firefox), so <see cref="WebMcp"/> can list and call them. Off by default:
    /// the API is experimental, and a page that finds it may behave differently. A launch setting, so it is refused with
    /// <see cref="Connect"/> or a <see cref="Browser"/> provider, which start the browser elsewhere (start it with
    /// <c>--enable-features=WebMCP</c> instead), and on WebKit, which has no WebMCP.
    /// </summary>
    public bool WebMcp { get; init; }

    /// <summary>
    /// How the engine's own screencast records an attempt that records video, when the browser provider does not record
    /// it. Which attempts record is the config's <c>video</c>.
    /// </summary>
    public WebScreencastOptions? Screencast { get; init; }

    /// <summary>
    /// The browser the engine launches: Chromium (the default), Firefox, or WebKit. .NET-only split of upstream's
    /// <c>browser</c> option, which is a name or a provider: the name is here and the provider is <see cref="Browser"/>.
    /// <see cref="Connect"/> and a provider attach over CDP, so they need Chromium. A value the enum does not define is <c>INVALID_CONFIG</c>.
    /// </summary>
    public BrowserName BrowserName { get; init; } = BrowserName.Chromium;

    /// <summary>
    /// Attach to a remote Chromium over CDP instead of launching a local one. The engine cannot set the window scale of a Chromium it
    /// connects to, so a window at another scale than <see cref="DeviceScaleFactor"/> (default 1) can make actions inside nested
    /// cross-site iframes miss their target. Start that Chromium with <c>--force-device-scale-factor</c> set to the same value.
    /// </summary>
    public WebConnectOptions? Connect { get; init; }

    /// <summary>
    /// Leases hosted browsers from a provider instead of launching one: the engine attaches over CDP the way
    /// <see cref="Connect"/> does, and adds the lifecycle <see cref="Connect"/> lacks. It asks the provider for a browser
    /// when one is needed and gives it back when its scope ends, on every exit path. A provider implies Chromium and
    /// cannot be combined with <see cref="Connect"/>. With <see cref="BrowserProviderScope.Attempt"/> scope the attempt
    /// rides a persistent context, with the limits of <see cref="WebConnectOptions.ReconnectEndpoint"/>.
    /// </summary>
    public IBrowserProvider? Browser { get; init; }
}

/// <summary>
/// The live Playwright surface of a Firefox or WebKit web context (<see cref="WebEngineAdapter.SurfaceOf(object)"/>), for test code that needs the
/// driver itself. Direct Playwright calls bypass action authorization and replay. Upstream's <c>PlaywrightLiveSurface</c> (<c>web/engine.ts</c>).
/// </summary>
public sealed class PlaywrightLiveSurface
{
    private readonly Func<IPage> _page;
    private readonly Func<IBrowserContext> _context;

    internal PlaywrightLiveSurface(Func<IPage> page, Func<IBrowserContext> context)
    {
        _page = page;
        _context = context;
    }

    /// <summary>The active page of the context. Fails with <c>INVALID_STATE</c> once the context is closed or while no page is open.</summary>
    public IPage Page() => _page();

    /// <summary>The context's <see cref="IBrowserContext"/>. Fails with <c>INVALID_STATE</c> once the context is closed.</summary>
    public IBrowserContext Context() => _context();
}

/// <summary>
/// Browser engine for the web target. It drives Chromium, Firefox, or WebKit through Playwright,
/// reads a semantic tree (role, name, text, test id, state), and performs the
/// same node actions the document engine does. Install browsers once with
/// <c>playwright.ps1 install chromium</c> (or <c>firefox</c>, <c>webkit</c>) from this project's build output.
/// </summary>
public sealed partial class WebEngineAdapter : IEngine, IEngine<WebFixtures>
{
    /// <summary>
    /// The live Playwright surface bound to a Firefox or WebKit web context, a test's own or one <c>launch</c> opened. Null for a Chromium
    /// context, whose upstream counterpart drives the browser without Playwright, and for every other value. Passing the engine itself
    /// is an error. Upstream's <c>surfaceOf</c> (<c>web/engine.ts</c>).
    /// </summary>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c>: <paramref name="context"/> is a web engine.</exception>
    public static PlaywrightLiveSurface? SurfaceOf(object? context)
    {
        var bound = context switch
        {
            WebContext web => web.Browser.Session,
            IEngineSession open => EngineSession.Unwrap(open),
            _ => null,
        };
        if (bound is WebSession session)
        {
            return session.LiveSurface();
        }

        if (
            context
            is IEngine { Name: "web", Platform: "web" }
                or EngineHandle { Name: "web", Platform: "web" }
                or Engine<WebResource> { Name: "web", Platform: "web" }
        )
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "Use SurfaceOf(context) instead of SurfaceOf(engine). One WebEngineAdapter can serve multiple contexts."
            );
        }

        return null;
    }

    private static readonly string[] s_webActionKinds =
    [
        .. EngineActionKinds.Locator,
        "blur",
        "setInputFilePayloads",
        "multiTap",
        "scrollTo",
    ];

    internal static IReadOnlyCollection<string> WebActionKinds => s_webActionKinds;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> ActionKinds => s_webActionKinds;

    /// <summary>A page takes every pointer action of the contract at a bare point too.</summary>
    public IReadOnlyCollection<string> PointerActionKinds => EngineActionKinds.Pointer;

    /// <summary>The fixtures of a session on this engine: its <c>Browser</c> and its <c>App</c> with the base URL set. A web target always declares <c>app.url</c>, so a session with none is a <c>WORKER_PROTOCOL</c> failure.</summary>
    public WebFixtures CreateFixtures(IEngineSession session, Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new WebFixtures(
            context.App as WebApp
                ?? throw new EngineException("WORKER_PROTOCOL", "a web target always declares app.url")
        );
    }

    public const string EngineVersion = "1.1.0";

    internal const string SkipInstallVariable = "E2E_SKIP_BROWSER_INSTALL";

    internal const string SkipBrowserGcVariable = "PLAYWRIGHT_SKIP_BROWSER_GC";

    // Playwright's install is a no-op when the build is already there; one run per mode serves every session in the process.
    // One install per browser and window mode for the process: a download is never charged against a launch timeout or run twice.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        (BrowserName Name, bool Headed, string? Cache),
        Lazy<Task>
    > BrowserInstalls = new();

    private readonly WebEngineOptions _options;
    private readonly bool _headless;

    /// <summary>The configured headers, names lower-cased so they replace the browser's own; null when none are set.</summary>
    private readonly Dictionary<string, string>? _configuredHeaders;

    // The default contexts earlier attempts rode, so a cdpEndpoint that hands one back is refused.
    // Process-wide: a test fixture creates an engine for each attempt, retries included.
    private static readonly HashSet<string> UsedContexts = new(StringComparer.Ordinal);

    public WebEngineAdapter(bool? headless = null)
        : this(new WebEngineOptions { Headless = headless }) { }

    public WebEngineAdapter(WebEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Validate(options);
        _options = options;
        _leases = options.Browser is { } provider ? new LeasedBrowsers(provider) : null;
        _configuredHeaders = options.Headers is { Count: > 0 } headers
            ? headers.ToDictionary(pair => pair.Key.ToLowerInvariant(), pair => pair.Value, StringComparer.Ordinal)
            : null;
        if (options.Headless is bool chosen)
        {
            _headless = chosen;
        }
        else
        {
            var env = Environment.GetEnvironmentVariable("E2E_HEADLESS");
            _headless =
                !string.Equals(env, "0", StringComparison.Ordinal)
                && !string.Equals(env, "false", StringComparison.OrdinalIgnoreCase);
        }
    }

    public string Platform => "web";

    /// <inheritdoc/>
    public string? FixtureName => "browser";

    /// <summary>No secret: the app's <c>basicAuth</c> password is the target's to declare and the harness's to resolve, not an engine option's.</summary>
    public IReadOnlyList<Secret> Secrets => [];

    /// <summary>Attaches to a CDP endpoint; tests replace it to stand in for the remote browser.</summary>
    internal Func<IPlaywright, CdpTarget, TimeSpan, CancellationToken, Task<IBrowser>> ConnectCdp { get; init; } =
        BrowserConnection.ConnectCdpAsync;

    /// <summary>Installs the browser before a launch (upstream <c>ensureBrowsersInstalled</c>); tests replace it so a launch needs no download.</summary>
    internal Func<BrowserName, bool, CancellationToken, Task> EnsureBrowser { get; init; } = EnsureBrowserAsync;

    /// <summary>.NET-only test seam: the host platform the local-launch support check reads, where upstream's tests patch <c>process.platform</c>. Null reads the real platform.</summary>
    internal OSPlatform? HostPlatform { get; init; }

    /// <summary>.NET-only test seam: the user id the local-launch support check reads, where upstream's tests patch <c>process.getuid</c>. Null reads the real user id.</summary>
    internal int? HostUid { get; init; }

    /// <summary>Launches the browser locally (upstream <c>launchLocal</c>); tests replace it to see the launch options without a browser.</summary>
    internal Func<IPlaywright, BrowserAcquireOptions, Task<IBrowser>> LaunchLocal { get; init; } =
        BrowserConnection.LaunchLocalAsync;

    /// <summary>Registers the selector engines in a CDP default context (upstream <c>registerCdpSelectors</c>); .NET-only seam, so tests that stand in for the remote browser with a fake context replace it.</summary>
    internal Func<IBrowserContext, TimeSpan, CancellationToken, Task> RegisterCdpSelectors { get; init; } =
        CdpSelectors.RegisterCdpSelectorsAsync;

    /// <summary>Grants permission names on a context (.NET-only seam); tests replace it to stand in for an older browser that refuses a name as unknown.</summary>
    internal Func<IBrowserContext, IReadOnlyList<string>, Task> GrantContextPermissions { get; init; } =
        static (context, names) => context.GrantPermissionsAsync(names);

    /// <summary>Attaches to a Playwright-protocol endpoint (.NET-only); tests replace it to stand in for the remote browser.</summary>
    internal Func<IPlaywright, string, TimeSpan, CancellationToken, Task<IBrowser>> ConnectPlaywright { get; init; } =
        BrowserConnection.ConnectPlaywrightAsync;

    /// <summary>Starts the Playwright driver; tests replace it so a fake remote needs no driver process.</summary>
    internal Func<Task<IPlaywright>> CreatePlaywright { get; init; } =
        () =>
        {
            ConsoleLocks.KeepErrorWriter();
            return Playwright.CreateAsync();
        };

    /// <summary>The clock operation budgets read; tests replace it to control elapsed time.</summary>
    internal TimeProvider Clock
    {
        get;
        init
        {
            field = value;
            _leases?.Clock = value;
        }
    } = TimeProvider.System;

    /// <summary>What reads a route's upstream response; tests replace it to hand the harness a response whose body is gone.</summary>
    internal Func<IRoute, RouteFetchOptions, Task<IAPIResponse>> FetchRoute { get; init; } =
        static (route, options) => route.FetchAsync(options);

    /// <summary>What captures the page for an artifact screenshot; tests replace it as upstream's tests spy on <c>page.screenshot</c>.</summary>
    internal Func<IPage, PageScreenshotOptions, Task<byte[]>> CapturePage { get; init; } =
        static (page, options) => page.ScreenshotAsync(options);

    /// <summary>What compiles the page's reader in a frame (upstream's <c>host.evaluateHandle(readerSource)</c> in <c>document-reader.ts</c>); .NET-only seam, so tests that count or fail a compilation replace it as upstream's spy on <c>page.evaluateHandle</c>.</summary>
    internal Func<IFrame, Task<IJSHandle>> CompileReader { get; init; } = DocumentReader.CompileAsync;

    /// <summary>What runs a frame's compiled reader on its document (upstream's <c>reader.evaluateHandle</c>, which its tests intercept per host with <c>interceptDocumentReads</c>); .NET-only seam, so tests that stall or fail the semantic read replace it.</summary>
    internal Func<IFrame, IJSHandle, object, Task<IJSHandle>> ReadFrame { get; init; } =
        static (_, reader, arguments) => DocumentReader.RunAsync(reader, arguments);

    /// <summary>What names the URL the browser shows for a frame (upstream's <c>frame.url()</c>); .NET-only seam, so tests make a frame show another URL as upstream's tests replace <c>frame.url</c>.</summary>
    internal Func<IFrame, string> FrameUrl { get; init; } = static frame => frame.Url;

    public string Version => EngineVersion;

    /// <summary>
    /// The browser, viewport, locale, timezone, touchscreen, color scheme, and reduced motion of this engine, which change what the agent sees,
    /// so a replay recorded with one never serves another. Null for the default settings. Upstream's <c>replayProfile</c> of
    /// <c>defineWebEngine</c>.
    /// </summary>
    public JsonObject? ReplayProfile(object? overrides = null)
    {
        var settings = ContextSettings(_options, overrides);
        var viewport = settings.Viewport;
        var colorScheme = _options.ColorScheme;
        var reducedMotion = _options.ReducedMotion;
        var defaultSize = viewport is { Width: 1280, Height: 720 };
        var defaultBrowser = _options.BrowserName == BrowserName.Chromium && _options.Touchscreen != true;
        var defaultMedia = colorScheme is null && reducedMotion is null;
        if (defaultBrowser && defaultSize && defaultMedia && settings.Locale is null && settings.TimezoneId is null)
        {
            return null;
        }

        var profile = new JsonObject { ["browser"] = BrowserConnection.NameOf(_options.BrowserName) };
        if (viewport is not null)
        {
            profile["viewport"] = new JsonObject { ["width"] = viewport.Width, ["height"] = viewport.Height };
        }

        if (settings.Locale is { } locale)
        {
            profile["locale"] = locale;
        }

        if (settings.TimezoneId is { } timezoneId)
        {
            profile["timezoneId"] = CanonicalTimeZone(timezoneId) ?? timezoneId;
        }

        if (_options.Touchscreen == true)
        {
            profile["touchscreen"] = true;
        }

        if (colorScheme is { } scheme)
        {
            profile["colorScheme"] = scheme switch
            {
                WebColorScheme.Light => "light",
                WebColorScheme.Dark => "dark",
                _ => "no-preference",
            };
        }

        if (reducedMotion is { } motion)
        {
            profile["reducedMotion"] = motion switch
            {
                WebReducedMotion.Reduce => "reduce",
                _ => "no-preference",
            };
        }

        return profile;
    }

    // Upstream's STATE_FORMAT (web/src/surface.ts): the format of the state a web session captures.
    private const string StateFormat = "playwright-storage-state";

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | EngineCapabilities.Scroll
        | EngineCapabilities.History
        | EngineCapabilities.Screenshot
        | EngineCapabilities.TapModifiers
        | EngineCapabilities.Video
        | EngineCapabilities.Resize
        | EngineCapabilities.SwitchTab
        | EngineCapabilities.CloseTab
        | EngineCapabilities.ViewportIntersection
        | EngineCapabilities.Upload
        | EngineCapabilities.State
        | EngineCapabilities.Logs
        | EngineCapabilities.Errors
        | EngineCapabilities.DomClasses;

    /// <inheritdoc />
    bool IEngine.AddressesScreens => true;

    /// <inheritdoc />
    bool IEngine.OpensScreens => true;

    // Playwright captures the whole page.

    /// <summary>
    /// A file app is read by the browser, off the disk of the machine it runs on, and the harness checks every file navigation against its
    /// own disk. So the browser has to be one this engine launches here: a provider's runs elsewhere, and <c>Connect</c> attaches to one that
    /// may. A file has no origin either, and <c>Headers</c> always go to the app's. Upstream's <c>validateFileApp</c>.
    /// </summary>
    private void ValidateFileApp()
    {
        var where = "opens a file app.url";
        if (_options.Browser is { } provider)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where}, which browser provider \"{provider.Name}\" cannot read: its browsers run on another machine; serve the app over http(s), or launch the browser locally"
            );
        }

        if (_options.Connect is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where}, and web({{ connect }}) attaches to a browser that may run on another machine, with another disk; serve the app over http(s), or let the engine launch the browser"
            );
        }

        if (_options.Headers is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where}, and web({{ headers }}) always goes to the app's origin, which a file does not have; remove the option, or serve the app over http(s)"
            );
        }
    }

    /// <summary>
    /// The app's URL as origin and base path, a <c>file:</c> app's path from the project root (its URL when the file is outside the project),
    /// or <c>service:&lt;name&gt;</c> for a served app; upstream's <c>appIdentity</c> in <c>web/src/definition.ts</c>. A declaration with
    /// neither a URL nor a service, which <c>validate</c> refuses, names the engine.
    /// </summary>
    string IEngine.AppIdentity(EngineAppDeclaration app, string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(app);
        return WebDefinition.AppIdentityOf(app.Url, app.Service, projectRoot) ?? Platform;
    }

    /// <summary>
    /// A web target opens the app at <c>app.url</c>, so the URL is required, and the fields that describe an installed device app
    /// (<c>bundleId</c>, <c>appPath</c>, <c>launchArguments</c>) have nothing to act on. <c>app.permissions</c> must be ones the browser
    /// grants, and only grants. A provider or a CDP attach speaks CDP, so it takes Chromium's names. Upstream's <c>validate</c> in
    /// <c>web/src/engine.ts</c>.
    /// </summary>
    void IEngine.Validate(EngineAppDeclaration app, EngineValidateOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        ContextSettings(_options, options.Overrides);
        foreach (
            var (key, declared) in new[]
            {
                ("bundleId", app.BundleId is not null),
                ("appPath", app.AppPath is not null),
                ("launchArguments", app.LaunchArguments is not null || app.LaunchArgumentValues is not null),
                ("linkBase", app.LinkBase is not null),
            }
        )
        {
            if (declared)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"declares app.{key}, which describes an installed device app; a web() target opens app.url"
                );
            }
        }

        if (app.Url is null && app.Service is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "needs app.url or app.service: web() opens the app at a URL, such as app: { url: 'http://localhost:3000' }"
            );
        }

        if (app.Service is { } service && (app.Url is not null || string.IsNullOrWhiteSpace(service)))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                app.Url is null
                    ? "app.service must be a non-empty string"
                    : "needs exactly one of app.url or app.service"
            );
        }

        if (options.FileApp)
        {
            ValidateFileApp();
        }

        if (_options.CredentialOrigins is not null && _options.Headers is null && app.BasicAuth is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "web({ credentialOrigins }) requires web({ headers }) or the app's basicAuth: it lists more origins that receive them"
            );
        }

        var persistent =
            _options.Connect?.ReconnectEndpoint is not null ? "connect.reconnectEndpoint"
            : _options.Browser?.Scope == BrowserProviderScope.Attempt ? PersistentMode(_options.Browser)
            : null;
        if (persistent is not null && app.BasicAuth is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{persistent} uses a persistent context; app.basicAuth requires a newly created context"
            );
        }

        if (app.Permissions is { } permissions)
        {
            WebPermissions.ValidatePermissions(PermissionBrowser(_options.Connect), permissions);
        }
    }

    /// <summary>The web engine grants <c>app.permissions: 'all'</c>: each permission its browser takes (<see cref="WebPermissions.GrantedPermissions"/>).</summary>
    public bool GrantsAllPermissions => true;

    // A provider or a CDP attach speaks CDP, so it takes Chromium's names.
    private BrowserName PermissionBrowser(WebConnectOptions? connect) =>
        connect is null && _options.Browser is null ? _options.BrowserName : BrowserName.Chromium;

    // Upstream's `members` of the web worker: the handles open on it, in the order they began, from the moment they start opening until their session is disposed.
    private readonly object _attemptGate = new();
    private readonly List<object> _members = [];

    // Upstream's `handles` and `disposed` of the web worker. The engine can start again after a dispose, so it counts them.
    private readonly HashSet<WebSession> _handles = [];
    private int _disposals;

    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        // The client's own settings are checked before anything is leased or launched, as upstream's worker start does.
        var settings = ContextSettings(_options, options.Overrides);

        // Refused before anything is leased or launched, so the attempt that is running keeps its browser.
        var handle = Begin();
        var disposals = Volatile.Read(ref _disposals);
        try
        {
            IEngineSession session;
            if (_leases is null)
            {
                session = await StartSessionAsync(
                        options,
                        settings,
                        _options.Connect,
                        UsedContexts,
                        null,
                        handle,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            else
            {
                // A leased browser is given back on every path: here when the start fails, and by the session when it ends.
                var lease = await OpenLeaseAsync(options, cancellationToken).ConfigureAwait(false);
                try
                {
                    session = await StartSessionAsync(
                            options,
                            settings,
                            lease.Connect,
                            lease.UsedContexts,
                            lease,
                            handle,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                }
                catch
                {
                    await lease.CloseAsync(connected: false).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    throw;
                }
            }

            // The attempt holds the engine until its session is disposed.
            if (session is WebSession web)
            {
                web.Retired = () => Forget(handle, web);
                web.BaseUrl = options.BaseUrl;

                // Nobody owns the dispose of an engine a caller started on its own, so its last attempt closes what the connection holds.
                web.ReleaseShared = ReleaseSharedAsync;

                bool disposed;
                lock (_attemptGate)
                {
                    disposed = _disposals != disposals;
                    if (!disposed)
                    {
                        _handles.Add(web);
                    }
                }

                if (disposed)
                {
                    await web.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        "the worker was disposed while a handle opened",
                        retryable: false
                    );
                }
            }

            return session;
        }
        catch
        {
            Forget(handle);
            throw;
        }
    }

    /// <summary>Adds a handle to the worker's open set when it starts opening. Upstream's <c>begin</c> of the web worker.</summary>
    private object Begin()
    {
        lock (_attemptGate)
        {
            // `reconnectEndpoint(signal)` cannot say which of two persistent browsers dropped: one live handle at a time.
            if (_options.Connect?.ReconnectEndpoint is not null && _members.Count > 0)
            {
                throw new EngineException(
                    EngineErrorCodes.UnsupportedCapability,
                    "web({ connect: { reconnectEndpoint } }) drives one persistent browser per worker, and a handle is already open on it: close it before opening another context",
                    retryable: false
                );
            }

            var handle = new object();
            _members.Add(handle);
            return handle;
        }
    }

    /// <summary>Whether another handle was open before this one, so it shares the worker's browser instead of holding its own. Upstream's <c>shares</c> of the web worker.</summary>
    private bool Shares(object handle)
    {
        lock (_attemptGate)
        {
            return _members.Count > 0 && !ReferenceEquals(_members[0], handle);
        }
    }

    /// <summary>Closes what the connection holds when the ending handle is the engine's last and nobody owns the engine's dispose.</summary>
    private Task ReleaseSharedAsync() =>
        DisposeOwned || HasOtherOpenAttempts() ? Task.CompletedTask : CloseSharedAsync();

    /// <summary>Whether a handle other than the one ending is still open on this engine, which keeps the shared browser.</summary>
    private bool HasOtherOpenAttempts()
    {
        lock (_attemptGate)
        {
            return _members.Count > 1;
        }
    }

    /// <summary>Forgets a handle that disposed itself. Upstream's <c>forget</c> of the web worker.</summary>
    private void Forget(object handle, WebSession? session = null)
    {
        lock (_attemptGate)
        {
            _members.Remove(handle);
            if (session is not null)
            {
                _handles.Remove(session);
            }
        }
    }

    private async Task<IEngineSession> StartSessionAsync(
        EngineStartOptions options,
        WebEngineOptions settings,
        WebConnectOptions? connect,
        HashSet<string> usedContexts,
        LeaseScope? lease,
        object handle,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var documentSetup = await ReadInitScriptsAsync(options.ProjectRoot, cancellationToken)
                .ConfigureAwait(false);

            // A provider or a CDP attach speaks CDP, so it takes Chromium's names.
            if (options.Permissions is { } permissions)
            {
                WebPermissions.ValidatePermissions(PermissionBrowser(connect), permissions);
            }

            var app = Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var parsed) ? parsed : null;
            var origins = ProtectedApp.CredentialOrigins(ProtectedApp.OriginOf(app), _options.CredentialOrigins);

            // Without the app's origin the credentials would go nowhere; fail rather than send them nowhere (upstream's `init` check).
            if (origins.Count == 0 && (_options.Headers is not null || options.BasicAuth is not null))
            {
                throw new EngineException(
                    "INVALID_CONFIG",
                    "web({ headers }) or app.basicAuth needs the app's origin: declare the target's app.url"
                );
            }

            if (connect is null)
            {
                var launchingHeaded = options.Headed || !_headless;
                if (LaunchSupportProblem(_options.BrowserName, launchingHeaded, HostPlatform, HostUid) is { } problem)
                {
                    throw new ConfigurationException(EngineErrorCodes.UnsupportedCapability, problem);
                }

                await EnsureBrowser(_options.BrowserName, launchingHeaded, cancellationToken).ConfigureAwait(false);
            }

            // Upstream's surface owns one connection for the whole worker. A leased or persistent attempt's browser belongs to its lease, so only those keep a driver of their own.
            // A worker-scope lease shares the connection too (upstream's `connection.acquire` with a connector); an attempt-scope lease or a run of its own does not outlive its attempt.
            // A dedicated client launches a browser of its own on a driver of its own, closed with it (upstream's `dedicated` connection).
            var dedicated = settings.DedicatedProcess;
            var shared =
                !dedicated
                && connect is not { ReconnectEndpoint: not null }
                && (lease is null || lease.SharesConnection);
            BrowserConnection? connection = null;
            IPlaywright playwright;
            if (shared)
            {
                (playwright, connection) = await SharedConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                playwright = await CreatePlaywright().ConfigureAwait(false);
                if (dedicated)
                {
                    connection = new BrowserConnection(playwright, LaunchLocal);
                }
            }

            var seams = new SessionSeams(
                Clock,
                ConnectCdp,
                RegisterCdpSelectors,
                FetchRoute,
                CapturePage,
                CompileReader,
                ReadFrame,
                FrameUrl
            );
            if (connect is { ReconnectEndpoint: { } reconnect } persistent)
            {
                var persistentSession = await WebSession
                    .StartPersistentAsync(
                        playwright,
                        new PersistentConnect(persistent.CdpEndpoint, reconnect, usedContexts, _options.Browser),
                        options.ActionTimeout,
                        settings,
                        options,
                        documentSetup,
                        context => SetUpContextAsync(context, origins, options, connect),
                        url => ConfiguredHeadersFor(url, origins),
                        SiteOf(app),
                        seams,
                        lease,
                        VideoSetupOf(options, lease, handle),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return persistentSession;
            }

            // The shared browser outlives the attempt's `launch()` overrides, so it takes the engine's own size (upstream's worker-level `viewport`).
            var sized = dedicated ? settings : _options;
            Task<IBrowser> AcquireBrowserAsync(CancellationToken signal) =>
                connection!
                    .AcquireAsync(
                        new BrowserAcquireOptions
                        {
                            Name = _options.BrowserName,
                            Headed = !(_headless && !options.Headed),
                            Timeout = E2EDefaults.LaunchTimeout,
                            ChromiumSandbox = _options.ChromiumSandbox ?? BrowserConnection.DefaultChromiumSandbox(),
                            DeviceScaleFactor = sized.Viewport is null ? null : sized.DeviceScaleFactor ?? 1,
                            Launch = _options.WebMcp ? WebMcp.Launch(_options.BrowserName) : null,
                            Connect = connect is null
                                ? null
                                : async () =>
                                {
                                    var target = await ResolveEndpointAsync(connect, signal).ConfigureAwait(false);

                                    // As upstream, a connect that never answers is bounded by the browser launch budget.
                                    var attached =
                                        lease?.Protocol == BrowserProtocol.Playwright
                                            ? await ConnectPlaywright(
                                                    playwright,
                                                    target.Endpoint,
                                                    E2EDefaults.LaunchTimeout,
                                                    signal
                                                )
                                                .ConfigureAwait(false)
                                            : await ConnectCdp(playwright, target, E2EDefaults.LaunchTimeout, signal)
                                                .ConfigureAwait(false);
                                    return attached;
                                },
                        }
                    )
                    .WaitAsync(signal);

            IBrowser? browser = null;
            WebSession? session = null;
            try
            {
                // The connection's acquire registers them for a shared browser.
                if (connect is not null && !shared)
                {
                    await BrowserConnection
                        .RegisterSelectorEnginesAsync(playwright, _options.BrowserName)
                        .ConfigureAwait(false);
                }

                var credentials = options.BasicAuth is { } basicAuth
                    ? HttpCredentials(basicAuth, origins, _options.BrowserName)
                    : null;
                if (connection is not null)
                {
                    // The engine owns the browser and the driver; the connection relaunches or reattaches one that dropped.
                    browser = await AcquireBrowserAsync(cancellationToken).ConfigureAwait(false);

                    // A cached browser skips the connector, so the lease learns of the attach here: it must hear when the browser drops.
                    lease?.Attached();
                }
                else
                {
                    var target = await ResolveEndpointAsync(connect!, cancellationToken).ConfigureAwait(false);

                    // As upstream, a connect that never answers is bounded by the browser launch budget.
                    browser =
                        lease?.Protocol == BrowserProtocol.Playwright
                            ? await ConnectPlaywright(
                                    playwright,
                                    target.Endpoint,
                                    E2EDefaults.LaunchTimeout,
                                    cancellationToken
                                )
                                .ConfigureAwait(false)
                            : await ConnectCdp(playwright, target, E2EDefaults.LaunchTimeout, cancellationToken)
                                .ConfigureAwait(false);
                }

                session = new WebSession(
                    playwright,
                    browser,
                    options.ActionTimeout,
                    settings,
                    documentSetup,
                    context => SetUpContextAsync(context, origins, options, connect),
                    url => ConfiguredHeadersFor(url, origins),
                    seams,
                    credentials: credentials,
                    lease: lease
                )
                {
                    OwnsBrowser = !shared,
                    Dedicated = dedicated ? connection : null,
                    AcquireLocalBrowser = connect is null ? AcquireBrowserAsync : null,
                    Video = VideoSetupOf(options, lease, handle),
                    ArtifactsDir = options.ArtifactsDir,
                    Site = SiteOf(app),
                };
                session.TraceTo(options);

                // Set before the context starts, so a failed start closes the connection of an engine no host disposes.
                session.ReleaseShared = ReleaseSharedAsync;
                await session.NewContextAsync().ConfigureAwait(false);

                return session;
            }
            catch
            {
                // Without a session nothing owns the browser or the driver yet, so release them before the start fails.
                if (session is not null)
                {
                    await session.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    throw;
                }

                // The engine's connection keeps its browser and driver for the next attempt.
                if (shared)
                {
                    if (!DisposeOwned && !HasOtherOpenAttempts())
                    {
                        await CloseSharedAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    }

                    throw;
                }

                if (dedicated && connection is not null)
                {
                    // Closes a launch still in flight too, which `browser` does not hold yet.
                    await connection.DisposeAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }

                if (browser is not null)
                {
                    await browser.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }

                try
                {
                    playwright.Dispose();
                }
#pragma warning disable CA1031 // A driver that fails to stop must not hide why the start failed.
                catch (Exception stopping)
#pragma warning restore CA1031
                {
                    // Already failing: the start's own error is the one the caller needs.
                    _ = stopping;
                }

                throw;
            }
        }
        catch (PlaywrightException ex)
            when (ex.Message.Contains("Executable doesn't exist", StringComparison.Ordinal)
                || ex.Message.Contains("browserType.launch", StringComparison.Ordinal)
            )
        {
            throw new EngineException(
                "ENVIRONMENT_UNAVAILABLE",
                _options.BrowserName
                    + " is not installed for Playwright. Unset "
                    + SkipInstallVariable
                    + " to install it on launch, or from the build output run: playwright.ps1 install "
                    + BrowserConnection.NameOf(_options.BrowserName),
                ex
            );
        }
        catch (Exception ex) when (WebErrors.IsPlaywright(ex))
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "browser launch failed: " + WebErrors.Message(ex),
                ex
            );
        }
    }

    /// <summary>
    /// Asks <c>connect.cdpEndpoint</c> for the endpoint to attach to. A resolver that is still pending when
    /// <paramref name="cancellationToken"/> fires is abandoned; one that throws or yields nothing fails the start.
    /// </summary>
    private static async Task<CdpTarget> ResolveEndpointAsync(
        WebConnectOptions connect,
        CancellationToken cancellationToken
    )
    {
        CdpTarget? target;
        try
        {
            target = await connect.CdpEndpoint(cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or E2EException))
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "browser launch failed: connect.cdpEndpoint failed: " + ex.Message,
                ex
            );
        }

        return string.IsNullOrWhiteSpace(target?.Endpoint)
            ? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "connect.cdpEndpoint resolved to an empty CDP endpoint"
            )
            : target;
    }

    /// <summary>The app's site: the registrable domain of its URL's host, as upstream's <c>app.site</c>. Null without an app URL, and for a file, which has no site.</summary>
    internal static string? SiteOf(Uri? app) => app is null || app.Host.Length == 0 ? null : Urls.SiteOf(app.Host);

    /// <summary>
    /// True when a child frame's document is on the app's site (upstream's <c>isOnSiteFrame</c>). <c>about:blank</c> and <c>srcdoc</c>
    /// documents inherit their parent's origin, so they are the app's own content and always admitted. A <c>data:</c> document is not,
    /// since its origin is opaque. Without a site no other frame is admitted.
    /// </summary>
    internal static bool IsOnSiteFrame(string url, string? site)
    {
        if (url is "" or "about:blank" or "about:srcdoc")
            return true;
        if (site is null)
            return false;
        return Uri.TryCreate(url, UriKind.Absolute, out var target)
            && target.Scheme != Uri.UriSchemeFile
            && target.Scheme != "data"
            && Urls.SameSite(url, site);
    }

    /// <summary>
    /// Where the main document was when it was read (upstream's <c>observedLocation</c>): the browser's URL <paramref name="shown"/>, unless a file
    /// app's read walked a local file the browser no longer shows. Then it names that file, so the app's directory bound judges what was read; a
    /// page on a site never reads a file. When the browser shows another file, the read cannot say which one it walked.
    /// </summary>
    internal static string ObservedLocation(string href, string shown, string? site)
    {
        if (
            site is not null
            || !href.StartsWith("file:", StringComparison.Ordinal)
            || DocumentOf(href) == DocumentOf(shown)
        )
        {
            return shown;
        }

        return shown.StartsWith("file:", StringComparison.Ordinal)
            ? throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the page moved to another file while it was read",
                retryable: true
            )
            : href;
    }

    /// <summary>
    /// True when the document a frame's read walked is the app's own (upstream's <c>admitsFrame</c>): on its site, or the main document again, as a
    /// blank frame the page wrote into is. The browser's URL for the frame is held to <see cref="IsOnSiteFrame"/> alone, so a frame showing a file
    /// is never admitted by it.
    /// </summary>
    internal static bool AdmitsFrame(string url, string? site, string mainDocument) =>
        IsOnSiteFrame(url, site) || DocumentOf(url) == mainDocument;

    /// <summary>
    /// The part of a URL that names its document (upstream's <c>documentOf</c>): without the fragment, and for a local file without the query too,
    /// since a file app's bound judges the file's path alone and the page can change its query without a navigation.
    /// </summary>
    internal static string DocumentOf(string url)
    {
        var end = url.StartsWith("file:", StringComparison.Ordinal) ? url.IndexOfAny(['?', '#']) : url.IndexOf('#');
        return end == -1 ? url : url[..end];
    }

    /// <summary>The <c>playwright install</c> arguments for Chromium: <c>--only-shell</c> on a headless run, which launches the headless shell.</summary>
    internal static string[] InstallArgs(bool headed)
    {
        return InstallArgs([BrowserName.Chromium], headed);
    }

    /// <summary>The <c>playwright install</c> arguments for <paramref name="names"/> (upstream <c>installArgs</c>): <c>--only-shell</c> on a headless run that installs Chromium.</summary>
    internal static string[] InstallArgs(IReadOnlyList<BrowserName> names, bool headed)
    {
        var browsers = names.Select(BrowserConnection.NameOf);
        return headed || !names.Contains(BrowserName.Chromium) ? [.. browsers] : ["--only-shell", .. browsers];
    }

    /// <summary>
    /// Runs <paramref name="install"/> with the Chromium install arguments and <c>PLAYWRIGHT_SKIP_BROWSER_GC=1</c>
    /// unless the user set it, so the install keeps other tools' browsers.
    /// </summary>
    internal static int RunChromiumInstall(bool headed, Func<string[], int> install)
    {
        return RunBrowserInstall(BrowserName.Chromium, headed, install);
    }

    /// <summary>Runs <paramref name="install"/> with the install arguments for <paramref name="name"/>, as <see cref="RunChromiumInstall"/> does for Chromium.</summary>
    internal static int RunBrowserInstall(BrowserName name, bool headed, Func<string[], int> install)
    {
        return WebEngine.RunPlaywrightCli(["install", .. InstallArgs([name], headed)], install);
    }

    internal static Task EnsureChromiumAsync(bool headed, CancellationToken cancellationToken)
    {
        return EnsureBrowserAsync(BrowserName.Chromium, headed, cancellationToken);
    }

    /// <summary>Installs <paramref name="name"/> once per process unless <see cref="SkipInstallVariable"/> is set (upstream <c>ensureBrowsersInstalled</c>).</summary>
    internal static Task EnsureBrowserAsync(BrowserName name, bool headed, CancellationToken cancellationToken) =>
        EnsureBrowserAsync(name, headed, static key => InstallBrowserAsync(key), cancellationToken);

    /// <summary><see cref="EnsureBrowserAsync(BrowserName, bool, CancellationToken)"/> with the install as a test seam. One install per browser cache.</summary>
    internal static async Task EnsureBrowserAsync(
        BrowserName name,
        bool headed,
        Func<(BrowserName Name, bool Headed), Task> installBrowser,
        CancellationToken cancellationToken
    )
    {
        var skip = Environment.GetEnvironmentVariable(SkipInstallVariable);
        if (
            string.Equals(skip, "1", StringComparison.Ordinal)
            || string.Equals(skip, "true", StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        var install = BrowserInstalls.GetOrAdd(InstallKey((name, headed)), _ => new Lazy<Task>(() =>
            installBrowser((name, headed))
        ));
        await install.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs the install behind <see cref="BrowserInstalls"/>, and throws <c>BROWSER_INSTALL_FAILED</c> when it fails. A failed
    /// install removes its own entry here, not in a waiter, so it is not cached even when every waiter was cancelled before it
    /// finished: a later session retries it. <paramref name="playwright"/> is a test seam.
    /// </summary>
    internal static async Task InstallBrowserAsync(
        (BrowserName Name, bool Headed) key,
        Func<string[], StringBuilder, int>? playwright = null
    )
    {
        // Read before the first await: another project may move the variable while this install runs.
        var entry = InstallKey(key);
        var failed = true;
        var output = new StringBuilder();
        try
        {
            var run = playwright ?? RunPlaywrightCapturing;
            var exitCode = await Task.Run(() => RunBrowserInstall(key.Name, key.Headed, args => run(args, output)))
                .ConfigureAwait(false);
            if (exitCode != 0)
            {
                throw new EngineException(
                    "BROWSER_INSTALL_FAILED",
                    InstallFailure(key.Name, exitCode, output.ToString(), Environment.GetEnvironmentVariable)
                );
            }

            failed = false;
        }
        finally
        {
            if (failed)
            {
                BrowserInstalls.TryRemove(entry, out _);
            }
        }
    }

    private static (BrowserName Name, bool Headed, string? Cache) InstallKey((BrowserName Name, bool Headed) key) =>
        (key.Name, key.Headed, Environment.GetEnvironmentVariable(BrowsersPathVariable));

    private static void Validate(WebEngineOptions options)
    {
        ResolveBrowser(options.BrowserName);
        if (options.Browser is { } browser)
        {
            ValidateProvider(browser, options.Connect);
        }

        if ((options.Connect is not null || options.Browser is not null) && options.BrowserName != BrowserName.Chromium)
        {
            var source = options.Connect is not null ? "WebEngineOptions.Connect" : "WebEngineOptions.Browser";
            throw new EngineException(
                "INVALID_CONFIG",
                source
                    + " requires the chromium browser; CDP attach is chromium-only, got \""
                    + BrowserConnection.NameOf(options.BrowserName)
                    + "\"."
            );
        }

        if (options.DedicatedProcess && (options.Connect is not null || options.Browser is not null))
        {
            throw new EngineException("INVALID_CONFIG", "web({ dedicatedProcess }) requires a local browser");
        }

        if (options.Touchscreen == true && options.BrowserName != BrowserName.Chromium)
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                "web({ touchscreen: true }) is only supported on Chromium, got \""
                    + BrowserConnection.NameOf(options.BrowserName)
                    + "\". Use browser: 'chromium'"
            );
        }

        if (!AttributeNamePattern().IsMatch(options.TestIdAttribute ?? ""))
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "testIdAttribute must be an attribute name such as \"data-testid\", got \""
                    + options.TestIdAttribute
                    + "\"."
            );
        }

        if (options.Viewport is { } viewport)
        {
            ValidatePixelSize("web({ Viewport })", viewport);
        }

        if (options.DeviceScaleFactor is { } deviceScaleFactor)
        {
            ValidateDeviceScaleFactor(deviceScaleFactor, options.Viewport);
        }

        foreach (var (name, value) in options.Headers ?? new Dictionary<string, string>())
        {
            if (!ProtectedApp.HeaderNamePattern().IsMatch(name))
            {
                throw new EngineException("INVALID_CONFIG", "headers has an invalid header name: \"" + name + "\".");
            }

            if (ProtectedApp.FieldValueControlPattern().IsMatch(value))
            {
                throw new EngineException(
                    "INVALID_CONFIG",
                    "headers: header \"" + name + "\" must not contain a control character."
                );
            }

            if (
                ProtectedApp.BrowserOwned(name.ToLowerInvariant())
                && !string.Equals(name, "accept-encoding", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new EngineException(
                    "INVALID_CONFIG",
                    "app.headers cannot set \""
                        + name
                        + "\": the browser sets it on each request and drops a configured value"
                );
            }
        }

        if (options.CredentialOrigins is { } credentialOrigins)
        {
            for (var index = 0; index < credentialOrigins.Count; index++)
            {
                if (ProtectedApp.OriginProblem(credentialOrigins[index]) is { } problem)
                {
                    throw new EngineException("INVALID_CONFIG", "web({ CredentialOrigins })[" + index + "] " + problem);
                }
            }
        }

        if (options.UserAgent is { } userAgent)
        {
            if (userAgent.Length == 0)
            {
                throw new EngineException("INVALID_CONFIG", "userAgent must be a non-empty string.");
            }

            if (ProtectedApp.FieldValueControlPattern().IsMatch(userAgent))
            {
                throw new EngineException("INVALID_CONFIG", "userAgent must not contain a control character.");
            }

            if (
                options.Headers is { } headers
                && headers.Keys.Any(name => string.Equals(name, "user-agent", StringComparison.OrdinalIgnoreCase))
            )
            {
                throw new EngineException(
                    "INVALID_CONFIG",
                    "userAgent and a user-agent header in headers conflict; set userAgent only."
                );
            }
        }

        if (options.Locale is { } locale)
        {
            ValidateLocale(locale, options.Headers);
        }

        if (options.TimezoneId is { } timezoneId && !IsTimeZone(timezoneId))
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "timezoneId must be an IANA time zone such as \"Europe/Berlin\", got \"" + timezoneId + "\"."
            );
        }

        ValidateMedia(options);
        ValidateWebMcp(options);
        ValidateScreencast(options.Screencast);

        for (var index = 0; index < (options.InitScripts?.Count ?? 0); index++)
        {
            var script = options.InitScripts![index];
            if (
                (
                    script is null
                        ? "must be a string of source, a { path }, or a function, got null"
                        : script.Problem()
                ) is
                { } problem
            )
            {
                throw new EngineException("INVALID_CONFIG", InitScriptAt(index) + problem + ".");
            }
        }

        // The options applied when the engine creates a browser context, which a persistent context never is.
        if (PersistentCreationProblem(options) is { } persistentProblem)
        {
            throw new EngineException("INVALID_CONFIG", persistentProblem);
        }
    }

    /// <summary>
    /// <c>web({ WebMcp })</c> changes how the browser is launched, so it needs a browser the engine launches, and one that has WebMCP:
    /// WebKit does not (upstream <c>validateWebMcp</c>).
    /// </summary>
    private static void ValidateWebMcp(WebEngineOptions options)
    {
        if (!options.WebMcp)
        {
            return;
        }

        var elsewhere =
            options.Browser is { } provider ? "browser provider \"" + provider.Name + "\""
            : options.Connect is not null ? "connect"
            : null;
        if (elsewhere is not null)
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "web({ WebMcp }) is a launch setting, and with "
                    + elsewhere
                    + " the engine does not launch the browser; start that browser with --enable-features=WebMCP and remove WebMcp"
            );
        }

        if (options.BrowserName == BrowserName.Webkit)
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "web({ WebMcp }) requires the chromium or firefox browser; WebKit does not implement WebMCP"
            );
        }
    }

    /// <summary>
    /// <c>web({ Browser })</c> (upstream <c>resolveBrowser</c>): a name the engine launches passes, and anything else is refused,
    /// since <c>browserType</c> reads any other value as Chromium. A provider is checked by <see cref="ValidateProvider"/>.
    /// </summary>
    private static void ResolveBrowser(BrowserName browser)
    {
        if (!Enum.IsDefined(browser))
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "web({ Browser }) must be one of "
                    + string.Join(", ", BrowserConnection.BrowserNames)
                    + ", or a browser provider, got "
                    + ((int)browser).ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        }
    }

    /// <summary><c>web({ DeviceScaleFactor })</c>: a number above 0, beside a viewport size the browser can scale (upstream <c>validateDeviceScaleFactor</c>).</summary>
    private static void ValidateDeviceScaleFactor(double factor, WebViewport? viewport)
    {
        if (!double.IsFinite(factor) || factor <= 0)
        {
            throw new EngineException("INVALID_CONFIG", "web({ deviceScaleFactor }) must be a number above 0");
        }

        if (viewport is null)
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "web({ deviceScaleFactor }) needs a viewport size; viewport: null leaves the window at its own scale"
            );
        }
    }

    /// <summary>A <c>{ Width, Height }</c> size in whole pixels, each at least 1 (upstream <c>validatePixelSize</c>); <paramref name="option"/> names it in the message.</summary>
    private static void ValidatePixelSize(string option, WebViewport size)
    {
        if (size.Width < 1 || size.Height < 1)
        {
            throw new EngineException(
                "INVALID_CONFIG",
                option + " must be { Width, Height } in whole pixels, each at least 1"
            );
        }
    }

    /// <summary><c>web({ Screencast })</c>: a whole-pixel frame size of at least 1 and a 0-100 JPEG quality, each optional.</summary>
    private static void ValidateScreencast(WebScreencastOptions? screencast)
    {
        if (screencast?.Size is { } size)
        {
            ValidatePixelSize("web({ Screencast: { Size } })", size);
        }

        if (screencast?.Quality is < 0 or > 100)
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "web({ Screencast: { Quality } }) must be an integer from 0 through 100"
            );
        }
    }

    /// <summary>What puts an attempt on a persistent context, as an error message names it.</summary>
    private static string PersistentMode(IBrowserProvider? provider) =>
        provider is null ? "connect.reconnectEndpoint" : $"browser provider \"{provider.Name}\" with scope \"attempt\"";

    /// <summary>Refuses a provider the engine could not lease from, at config load: what an interface cannot say for itself.</summary>
    private static void ValidateProvider(IBrowserProvider provider, WebConnectOptions? connect)
    {
        if (string.IsNullOrWhiteSpace(provider.Name))
        {
            throw new EngineException("INVALID_CONFIG", "a browser provider needs a non-empty Name.");
        }

        if (connect is not null)
        {
            throw new EngineException(
                "INVALID_CONFIG",
                $"Browser and Connect name two browser sources; browser provider \"{provider.Name}\" leases its own browsers, so remove Connect."
            );
        }

        if (!Enum.IsDefined(provider.Scope))
        {
            throw new EngineException(
                "INVALID_CONFIG",
                $"browser provider \"{provider.Name}\" has scope {(int)provider.Scope}; use Worker or Attempt."
            );
        }

        if (provider.Downloads is { } downloads)
        {
            if (string.IsNullOrWhiteSpace(downloads.Dir) || downloads.ReadAsync is null)
            {
                throw new EngineException(
                    "INVALID_CONFIG",
                    $"browser provider \"{provider.Name}\" has downloads that are not a Dir and a ReadAsync."
                );
            }

            // The browser's own machine may be POSIX or Windows, whatever the runner's is.
            if (!IsAbsoluteOnEitherSystem(downloads.Dir))
            {
                throw new EngineException(
                    "INVALID_CONFIG",
                    $"browser provider \"{provider.Name}\" has Downloads.Dir \"{downloads.Dir}\"; name an absolute path on the browser's machine."
                );
            }
        }
    }

    private static bool IsAbsoluteOnEitherSystem(string path) =>
        path.StartsWith('/')
        || path.StartsWith('\\')
        || (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '/' or '\\');

    // Refuses a media feature value the browser does not emulate, at config load rather than at the first page.
    // A persistent context takes these too: they are set on each page, not only on a context the engine creates.
    private static void ValidateMedia(WebEngineOptions options)
    {
        if (
            WebMedia.Problem(
                name => "web({ " + name + " })",
                new WebMedia { ColorScheme = options.ColorScheme, ReducedMotion = options.ReducedMotion }
            ) is
            { } problem
        )
        {
            throw new EngineException("INVALID_CONFIG", problem);
        }
    }

    private static string InitScriptAt(int index) =>
        "initScripts[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "] ";

    // The configured init scripts as page source, read before the browser
    // launches, so a missing file fails the attempt with nothing to close.
    private async Task<List<DocumentSetup>> ReadInitScriptsAsync(
        string? projectRoot,
        CancellationToken cancellationToken
    )
    {
        var sources = new List<DocumentSetup>();
        var scripts = _options.InitScripts ?? [];
        for (var index = 0; index < scripts.Count; index++)
        {
            var at = InitScriptAt(index);
            var root = System.IO.Path.GetFullPath(
                string.IsNullOrEmpty(projectRoot) ? Directory.GetCurrentDirectory() : projectRoot
            );
            sources.Add(
                new DocumentSetup(
                    await scripts[index]
                        .ReadAsync(
                            null,
                            root,
                            (message, cause) => new EngineException("INVALID_CONFIG", at + message, cause),
                            cancellationToken
                        )
                        .ConfigureAwait(false),
                    null
                )
            );
        }

        return sources;
    }

    /// <summary>The live page and context behind a web session, for tests that drive the browser out of band; null for any other session.</summary>
    internal static LiveSurface? SurfaceOf(IEngineSession session) =>
        EngineSession.Unwrap(session) is WebSession web
            ? new LiveSurface(() => web.LivePage, () => web.LiveContext, web.ArtifactPath)
            : null;

    /// <summary>What each screen of a web session adds: <c>goto</c>, <c>url</c>, <c>evaluate</c>, <c>locator</c>, and <c>frameLocator</c>, on the screen's tab. Upstream's <c>members.screen</c>.</summary>
    Func<IEngineSession, EngineFixtureContext, object>? IEngine.ScreenMembers =>
        (session, context) => new WebScreenMembers(PageMembersOrThrow(session), context);

    /// <summary>What the <c>context</c> of a web session adds: <c>goto</c>, <c>url</c>, and <c>evaluate</c>, on the tab shown. Upstream's <c>members.context</c>.</summary>
    Func<IEngineSession, EngineFixtureContext, object>? IEngine.ContextMembers =>
        (session, context) => new PageMembers(PageMembersOrThrow(session), context, "context");

    /// <summary>Upstream's web surface <c>openApp</c>: foregrounds the first tab or opens the configured URL, replacing all tabs on restart.</summary>
    Func<IEngineSession, object?, OperationContext, Task>? IEngine.OpenApp =>
        (session, options, operation) =>
            ((WebSession)EngineSession.Unwrap(session)).OpenAppAsync(options, operation, operation.Signal);

    /// <summary>
    /// What this engine adds over an attempt: <c>goto</c>, <c>url</c>, and <c>evaluate</c> on <c>context</c> and each screen, each screen's
    /// queries (<see cref="WebScreenMembers"/>), and its <c>screen.Keyboard</c> as a <see cref="WebKeyboard"/>, whose <c>TypeAsync</c> takes
    /// <see cref="WebTypeOptions.Delay"/> and types paced on the test's budget. Upstream's <c>extend</c> (<c>chromium/surface.ts</c>).
    /// </summary>
    Func<IEngineSession, EngineStepFactory, Screen, EngineExtension>? IEngine.Extend =>
        (session, step, screen) =>
        {
            var web =
                EngineSession.Unwrap(session) as WebSession
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "a web engine builds its extension from the web session it started"
                );
            // .NET-only: the in-tree path's `ContextMembers` and `ScreenMembers` win over these until the hosts open the v2 handle (#4533).
            static EngineFixtureContext FixtureOf(Screen root, string? screenId) =>
                new(root, () => OperationContext.Test with { Timeout = root.Engine.ActionTimeout, Screen = screenId });
            return new EngineExtension
            {
                Context = new PageMembers(web, FixtureOf(screen, null), "context", step),
                Screen = (own, info, screenStep) => new WebScreenMembers(web, FixtureOf(own, info.Id), screenStep),
                Keyboard = (core, _, screenStep) =>
                    WebKeyboard.Create(
                        core,
                        screenStep,
                        new WebTabKeyboard(
                            web.TabPressAsync,
                            web.TabDownAsync,
                            web.TabUpAsync,
                            web.TabInsertTextAsync,
                            (text, delay, operation, token) => web.TypeTextAsync(text, false, delay, operation, token)
                        )
                    ),
            };
        };

    private static IPageMembers PageMembersOrThrow(IEngineSession session) =>
        PageMembersOf(session)
        ?? throw new EngineException(
            "WORKER_PROTOCOL",
            "a web engine builds its members from the web session it started"
        );

    /// <summary>The page members of a web session (<c>goto</c>, <c>url</c>, <c>evaluate</c> on the tab a call names); null for any other session.</summary>
    internal static IPageMembers? PageMembersOf(IEngineSession session) =>
        EngineSession.Unwrap(session) as IPageMembers;

    /// <summary>The device scale factor a web session's viewport has (upstream's <c>surface.settings.deviceScaleFactor ?? 1</c>).</summary>
    internal static double DeviceScaleFactorOf(IEngineSession session) =>
        ((WebSession)EngineSession.Unwrap(session)).DeviceScaleFactor;

    /// <summary>Whether what a page logs is left out of the attempt (upstream's <c>AttemptSession.isLeftOut</c>), for tests.</summary>
    internal static bool IsLeftOut(IEngineSession session, IPage page) =>
        ((WebSession)EngineSession.Unwrap(session)).IsLeftOut(page);

    /// <summary>The tabs of a web session (upstream's <c>AttemptSession.tabs</c>), for tests.</summary>
    internal static TabSet TabsOf(IEngineSession session) => ((WebSession)EngineSession.Unwrap(session)).TabSet;

    /// <summary>Whether a failed navigation reads as offline on a web session (upstream's <c>AttemptSession.navigatedOffline</c>), for tests.</summary>
    internal static bool NavigatedOffline(IEngineSession session) =>
        ((WebSession)EngineSession.Unwrap(session)).NavigatedOffline();

    /// <summary>Sets the recording a web session reports its pages to (upstream's tests spy <c>VideoRecorder.prototype.pageOpened</c>); for tests.</summary>
    internal static void SetVideo(IEngineSession session, IAttemptVideo video) =>
        ((WebSession)EngineSession.Unwrap(session)).SetVideo(video);

    /// <summary>Opens the active page of a web session (upstream's <c>AttemptSession.ensurePage(first, signal)</c>); for tests.</summary>
    internal static Task<IPage> EnsurePageAsync(
        IEngineSession session,
        bool first = false,
        CancellationToken cancellationToken = default
    ) => ((WebSession)EngineSession.Unwrap(session)).EnsurePageAsync(first, cancellationToken);

    /// <summary>Settles once every tab change queued on a web session has finished (upstream's <c>AttemptSession.tabsSettled</c>); for tests.</summary>
    internal static Task TabsSettledAsync(IEngineSession session) =>
        ((WebSession)EngineSession.Unwrap(session)).TabsSettledAsync();

    /// <summary>
    /// One <c>captureObservation</c> of a web session, outside the observe turn, so a test can run two at once on one page (upstream's
    /// <c>captureObservation(page, refs, settings, operation, options)</c> called directly); for tests.
    /// </summary>
    internal static Task<Observation> CaptureObservationAsync(
        IEngineSession session,
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => ((WebSession)EngineSession.Unwrap(session)).CaptureObservationAsync(options, timeout, cancellationToken);

    /// <summary>The ref registry of a web session, for tests that wrap its lookup (upstream's <c>RefRegistry.prototype.lookup</c> spy).</summary>
    internal static RefRegistry RefsOf(IEngineSession session) => ((WebSession)EngineSession.Unwrap(session)).Refs;

    /// <summary>Runs <paramref name="work"/> through the operation entry of a web session (upstream's <c>surface.guard</c>); for tests.</summary>
    internal static Task<T> Guard<T>(
        IEngineSession session,
        string label,
        CancellationToken cancellationToken,
        Func<Task<T>> work
    ) => ((WebSession)EngineSession.Unwrap(session)).GuardAsync(label, cancellationToken, work);

    // Refuses a locale that is not a BCP 47 tag, and one an accept-language
    // header would override on the app's origin while navigator.language kept
    // reporting it.
    private static void ValidateLocale(string locale, IReadOnlyDictionary<string, string>? headers)
    {
        if (
            LanguageTagPattern().Match(locale) is not { Success: true } tag
            || string.Equals(tag.Groups["language"].Value, "und", StringComparison.OrdinalIgnoreCase)
        )
        {
            // "und" (undetermined) parses, but Chromium refuses it at context creation.
            throw new EngineException(
                "INVALID_CONFIG",
                "locale must be a BCP 47 language tag such as \"de-DE\", got \"" + locale + "\"."
            );
        }

        if (
            headers is not null
            && headers.Keys.Any(name => string.Equals(name, "accept-language", StringComparison.OrdinalIgnoreCase))
        )
        {
            throw new EngineException(
                "INVALID_CONFIG",
                "locale and an accept-language header in headers conflict; set locale only."
            );
        }
    }

    private static bool IsTimeZone(string timezoneId) => CanonicalTimeZone(timezoneId) is not null;

    // The IANA time zone a name matches in any case, spelled as the database spells it, or null: upstream's canonicalTimeZone, which
    // asks Node's Intl. Chromium refuses a miscased name (europe/berlin), so the context takes this spelling. The browser itself
    // runs an alias (US/Pacific) as its canonical zone.
    internal static string? CanonicalTimeZone(string timezoneId)
    {
        if (IsSpelledTimeZone(timezoneId))
        {
            return timezoneId;
        }

        return TimeZoneSpellings.Value.TryGetValue(timezoneId, out var spelled) && IsSpelledTimeZone(spelled)
            ? spelled
            : null;
    }

    // True when the name is an IANA time zone spelled with its own case. The runtime lookup ignores case, so the spelling must
    // also be one ICU knows or a tz database file. Links (US/Eastern, GMT) are both.
    private static bool IsSpelledTimeZone(string timezoneId)
    {
        return TimeZoneLinks.Contains(timezoneId)
            || (
                TimeZoneInfo.TryFindSystemTimeZoneById(timezoneId, out var zone)
                && zone.HasIanaId
                && (TimeZoneInfo.TryConvertIanaIdToWindowsId(timezoneId, out _) || IsZoneInfoName(timezoneId))
            );
    }

    // The link names of the tz database (its "backward" file: US/Eastern,
    // Asia/Calcutta, GMT). Distributions split them into a legacy package
    // (tzdata-legacy on Ubuntu 26.04), so the host directory may lack them,
    // while Chromium, which carries its own ICU data, still takes them.
    // The last row is the names tzdata 2024b turned into links (EST, MST, HST,
    // the EST5EDT family, CET, EET, MET, WET); a host built from the IANA
    // source may lack their files, while 2026e as Debian ships it keeps them
    // as zones.
    // .NET-only: upstream asks Node's Intl, which embeds this data.
    private static readonly FrozenSet<string> TimeZoneLinks = new[]
    {
        "Africa/Asmera",
        "Africa/Timbuktu",
        "America/Argentina/ComodRivadavia",
        "America/Atka",
        "America/Buenos_Aires",
        "America/Catamarca",
        "America/Coral_Harbour",
        "America/Cordoba",
        "America/Ensenada",
        "America/Fort_Wayne",
        "America/Godthab",
        "America/Indianapolis",
        "America/Jujuy",
        "America/Knox_IN",
        "America/Kralendijk",
        "America/Louisville",
        "America/Lower_Princes",
        "America/Marigot",
        "America/Mendoza",
        "America/Montreal",
        "America/Nipigon",
        "America/Pangnirtung",
        "America/Porto_Acre",
        "America/Rainy_River",
        "America/Rosario",
        "America/Santa_Isabel",
        "America/Shiprock",
        "America/St_Barthelemy",
        "America/Thunder_Bay",
        "America/Virgin",
        "America/Yellowknife",
        "Antarctica/South_Pole",
        "Arctic/Longyearbyen",
        "Asia/Ashkhabad",
        "Asia/Calcutta",
        "Asia/Choibalsan",
        "Asia/Chongqing",
        "Asia/Chungking",
        "Asia/Dacca",
        "Asia/Harbin",
        "Asia/Istanbul",
        "Asia/Kashgar",
        "Asia/Katmandu",
        "Asia/Macao",
        "Asia/Rangoon",
        "Asia/Saigon",
        "Asia/Tel_Aviv",
        "Asia/Thimbu",
        "Asia/Ujung_Pandang",
        "Asia/Ulan_Bator",
        "Atlantic/Faeroe",
        "Atlantic/Jan_Mayen",
        "Australia/ACT",
        "Australia/Canberra",
        "Australia/Currie",
        "Australia/LHI",
        "Australia/NSW",
        "Australia/North",
        "Australia/Queensland",
        "Australia/South",
        "Australia/Tasmania",
        "Australia/Victoria",
        "Australia/West",
        "Australia/Yancowinna",
        "Brazil/Acre",
        "Brazil/DeNoronha",
        "Brazil/East",
        "Brazil/West",
        "Canada/Atlantic",
        "Canada/Central",
        "Canada/Eastern",
        "Canada/Mountain",
        "Canada/Newfoundland",
        "Canada/Pacific",
        "Canada/Saskatchewan",
        "Canada/Yukon",
        "Chile/Continental",
        "Chile/EasterIsland",
        "Cuba",
        "Egypt",
        "Eire",
        "Etc/GMT+0",
        "Etc/GMT-0",
        "Etc/GMT0",
        "Etc/Greenwich",
        "Etc/UCT",
        "Etc/Universal",
        "Etc/Zulu",
        "Europe/Belfast",
        "Europe/Bratislava",
        "Europe/Busingen",
        "Europe/Kiev",
        "Europe/Mariehamn",
        "Europe/Nicosia",
        "Europe/Podgorica",
        "Europe/San_Marino",
        "Europe/Tiraspol",
        "Europe/Uzhgorod",
        "Europe/Vatican",
        "Europe/Zaporozhye",
        "GB",
        "GB-Eire",
        "GMT",
        "GMT+0",
        "GMT-0",
        "GMT0",
        "Greenwich",
        "Hongkong",
        "Iceland",
        "Iran",
        "Israel",
        "Jamaica",
        "Japan",
        "Kwajalein",
        "Libya",
        "Mexico/BajaNorte",
        "Mexico/BajaSur",
        "Mexico/General",
        "NZ",
        "NZ-CHAT",
        "Navajo",
        "PRC",
        "Pacific/Enderbury",
        "Pacific/Johnston",
        "Pacific/Ponape",
        "Pacific/Samoa",
        "Pacific/Truk",
        "Pacific/Yap",
        "Poland",
        "Portugal",
        "ROC",
        "ROK",
        "Singapore",
        "Turkey",
        "UCT",
        "US/Alaska",
        "US/Aleutian",
        "US/Arizona",
        "US/Central",
        "US/East-Indiana",
        "US/Eastern",
        "US/Hawaii",
        "US/Indiana-Starke",
        "US/Michigan",
        "US/Mountain",
        "US/Pacific",
        "US/Samoa",
        "UTC",
        "Universal",
        "W-SU",
        "Zulu",
        "CET",
        "CST6CDT",
        "EET",
        "EST",
        "EST5EDT",
        "HST",
        "MET",
        "MST",
        "MST7MDT",
        "PST8PDT",
        "WET",
    }.ToFrozenSet(StringComparer.Ordinal);

    // .NET-only: every spelling the host and TimeZoneLinks know, looked up without case. Built once, for a miscased name.
    private static readonly Lazy<FrozenDictionary<string, string>> TimeZoneSpellings = new(() =>
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name) => names.TryAdd(name, name);
        foreach (var link in TimeZoneLinks)
        {
            Add(link);
        }

        Add("UTC");
        Add("Etc/UTC");
        var regions = CultureInfo
            .GetCultures(CultureTypes.SpecificCultures)
            .Select(culture => culture.Name.Split('-')[^1])
            .Where(region => region.Length == 2)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        foreach (var zone in TimeZoneInfo.GetSystemTimeZones())
        {
            if (zone.HasIanaId)
            {
                Add(zone.Id);
                continue;
            }

            // Windows lists its own ids.
            foreach (var region in regions)
            {
                if (TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, region, out var iana))
                {
                    Add(iana);
                }
            }
        }

        foreach (var name in ZoneInfoNames())
        {
            Add(name);
        }

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    });

    // True when each segment of the name is an entry of the tz database
    // directory the runtime reads on Unix, matched with its own case. ICU
    // misses a few zones (EST5EDT), and is absent in invariant globalization.
    private static bool IsZoneInfoName(string timezoneId)
    {
        var directory = ZoneInfoDirectory();
        var caseSensitive = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseSensitive,
            MatchType = MatchType.Simple,
        };
        foreach (var segment in timezoneId.Split('/'))
        {
            if (
                !Directory.Exists(directory)
                || !Directory.EnumerateFileSystemEntries(directory, segment, caseSensitive).Any()
            )
            {
                return false;
            }

            directory = Path.Combine(directory, segment);
        }

        return true;
    }

    // The names of the tz database files on this host, relative to its directory.
    private static IEnumerable<string> ZoneInfoNames()
    {
        var directory = ZoneInfoDirectory();
        return Directory.Exists(directory)
            ? Directory
                .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
            : [];
    }

    private static string ZoneInfoDirectory() =>
        Environment.GetEnvironmentVariable("TZDIR") is { Length: > 0 } tzdir ? tzdir : "/usr/share/zoneinfo";

    // An attribute name an element could carry, so a test id query can match something.
    [GeneratedRegex(@"^[A-Za-z_:][A-Za-z0-9_:.-]*\z")]
    private static partial Regex AttributeNamePattern();

    // A Unicode locale identifier, as Intl.Locale parses one: language, then
    // optional script, region, variants, extensions, and private use.
    [GeneratedRegex(
        @"^(?<language>[a-z]{2,3}|[a-z]{5,8})(-[a-z]{4})?(-([a-z]{2}|[0-9]{3}))?(-([a-z0-9]{5,8}|[0-9][a-z0-9]{3}))*(-[0-9a-wyz](-[a-z0-9]{2,8})+)*(-x(-[a-z0-9]{1,8})+)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex LanguageTagPattern();

    /// <summary>
    /// The basic-auth credentials a context answers a challenge with: one Playwright <c>HttpCredentials</c> entry per origin
    /// in <paramref name="origins"/>, so a <c>401</c> from any other origin goes unanswered. WebKit is the exception: it never
    /// matches a scoped credential to an origin on its scheme's default port or with an IPv6 host, so when one of
    /// <paramref name="origins"/> is such an origin, WebKit gets one unscoped credential that answers every origin, as
    /// Playwright's own default does. The credential is resolved, as the harness hands it to the start: a password that is
    /// still a <see cref="Secret"/> handle was never resolved, and reaching the engine with one is <c>INVALID_CONFIG</c>.
    /// </summary>
    internal static IReadOnlyList<HttpCredentials> HttpCredentials(
        EngineBasicAuth basicAuth,
        IReadOnlySet<string> origins,
        BrowserName browser
    )
    {
        var username = basicAuth.Username;
        var plaintext = basicAuth.Password is string password
            ? password
            : throw new EngineException(
                "INVALID_CONFIG",
                "app.basicAuth.password reached the web engine unresolved: the harness resolves a secrets.get() handle before the start"
            );
        if (browser == BrowserName.Webkit && origins.Any(ProtectedApp.WebkitCannotScope))
        {
            return [new HttpCredentials { Username = username, Password = plaintext }];
        }

        return
        [
            .. origins.Select(origin => new HttpCredentials
            {
                Username = username,
                Password = plaintext,
                Origin = origin,
            }),
        ];
    }

    // A clean context: the viewport the session holds now (setViewport
    // outlives restart and context.storage.clear), or no emulation when there is none.
    private static BrowserNewContextOptions ContextOptions(
        WebEngineOptions options,
        ViewportSize? viewport,
        IReadOnlyList<HttpCredentials>? credentials
    )
    {
        var context = new BrowserNewContextOptions
        {
            ViewportSize = viewport ?? ViewportSize.NoViewport,
            Locale = options.Locale,
            TimezoneId = options.TimezoneId is { } timezoneId ? CanonicalTimeZone(timezoneId) : null,
        };

        // Playwright enables touch emulation for every document of the context when it has touch (`web({ touchscreen: true })`).
        if (options.Touchscreen == true)
        {
            context.HasTouch = true;
        }

        // A device scale only rides a viewport size: a null viewport leaves the window at its own scale.
        if (options.DeviceScaleFactor is { } deviceScaleFactor && viewport is not null)
        {
            context.DeviceScaleFactor = (float)deviceScaleFactor;
        }

        // On the context too, so a tab the app opens itself starts with the configured values before the session reaches it.
        ConfiguredMedia(options).ApplyTo(context);
        if (options.UserAgent is not null)
        {
            context.UserAgent = options.UserAgent;
        }

        context.HttpCredentialsList = credentials is null ? null : [.. credentials];

        // Routing never sees a service worker's requests, so a worker would skip the headers.
        if (options.Headers is not null)
        {
            context.ServiceWorkers = ServiceWorkerPolicy.Block;
        }

        return context;
    }

    private static WebMedia ConfiguredMedia(WebEngineOptions options) =>
        new() { ColorScheme = options.ColorScheme, ReducedMotion = options.ReducedMotion };

    /// <summary>
    /// The configured headers, names lower-cased, that a request to <paramref name="url"/>
    /// carries: all of them when its origin is one of the allowed origins, none otherwise.
    /// </summary>
    private IReadOnlyDictionary<string, string>? ConfiguredHeadersFor(string url, IReadOnlySet<string> origins)
    {
        return ProtectedApp.ConfiguredHeadersFor(url, origins, _configuredHeaders);
    }

    /// <summary>
    /// What every context of the attempt is set up with before its first page: the configured headers, then the permissions the target
    /// grants (upstream's <c>setUpContext</c> hook).
    /// </summary>
    private async Task SetUpContextAsync(
        IBrowserContext context,
        IReadOnlySet<string> origins,
        EngineStartOptions options,
        WebConnectOptions? connect
    )
    {
        await InstallConfiguredHeadersAsync(context, origins).ConfigureAwait(false);

        // ValidatePermissions admitted only grants. For 'all' a name an older browser refuses as unknown is left out.
        var granted = WebPermissions.GrantedPermissions(
            PermissionBrowser(connect),
            options.Permissions,
            options.AllPermissions
        );
        if (granted.Count > 0)
        {
            await WebPermissions
                .GrantPermissionsAsync(context, granted, options.AllPermissions, GrantContextPermissions)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Adds the configured headers to every request bound for an allowed origin, through a
    /// context route that falls back to the network. Registered before any test route,
    /// so it runs last: a test route's fallback reaches it, and a continue, which skips
    /// it, merges the same headers itself. Each redirect hop is checked again, so a redirect that leaves the
    /// allowed origins does not carry them there. The hop check is enforced on Chromium, where the listener edits
    /// the hops; Firefox and WebKit cannot enforce it.
    /// </summary>
    private async Task InstallConfiguredHeadersAsync(IBrowserContext context, IReadOnlySet<string> origins)
    {
        if (_configuredHeaders is not { } headers || origins.Count == 0)
        {
            return;
        }

        await Network.RedirectHeaders.AttachAsync(context, headers, origins).ConfigureAwait(false);
        await context
            .RouteAsync(
                url => ProtectedApp.ConfiguredHeadersFor(url, origins, headers) is not null,
                async route =>
                {
                    var merged = new Dictionary<string, string>(route.Request.Headers, StringComparer.Ordinal);
                    foreach (var (name, value) in headers)
                    {
                        merged[name] = value;
                    }

                    Network.RedirectHeaders.Continued(
                        context,
                        route.Request,
                        route.Request.Url,
                        route.Request.Method,
                        merged,
                        headers
                    );
                    try
                    {
                        await route.FallbackAsync(new RouteFallbackOptions { Headers = merged }).ConfigureAwait(false);
                    }
                    catch (PlaywrightException)
                    {
                        // The page closed under the request; nothing waits for it.
                        return;
                    }
                }
            )
            .ConfigureAwait(false);
    }

    private sealed partial class WebSession : IBrowserSession, ITabHost, IPageMembers
    {
        private readonly IPlaywright _playwright;
        private readonly TimeSpan _actionTimeout;
        private readonly string _testIdAttribute;
        private readonly IReadOnlyList<HttpCredentials>? _credentials;
        private readonly WebEngineOptions _options;
        private readonly Func<IBrowserContext, Task> _setUpContext;
        private readonly Func<string, IReadOnlyDictionary<string, string>?> _configuredHeaders;
        private readonly SessionSeams _seams;
        private readonly PersistentConnect? _persistent;

        // The browser lease the session rides, given back once its connection closes.
        private readonly LeaseScope? _lease;
        private readonly CancellationTokenSource _lifetime = new();
        private readonly Lock _recoveryLock = new();

        // When an operation that reconnected first began: its budget, which every page call in it shares, started then.
        private readonly AsyncLocal<long?> _operationStart = new();

        // Attempt-scoped routes, registered on the context so they cover every page,
        // and registered again on each context context.storage.clear replaces or a reconnect attaches.
        private readonly List<(
            Func<string, bool> Matches,
            Func<IRoute, Task> PlaywrightHandler,
            Func<IBrowserRoute, Task> Handler
        )> _routes = [];

        // What every document of the attempt runs before the page's own scripts, in the order it was added: the configured init scripts,
        // then the test's init scripts and successful clock calls. Each context the attempt opens applies it, so a replacement context
        // gives its documents the same order (upstream's documentSetup).
        private readonly List<DocumentSetup> _documentSetup;

        // Whether the attempt called browser.clock, even a call that failed after Playwright installed it (upstream's clockState).
        private readonly ClockState _clockState = new();

        // The time the attempt's clock calls add up to, for a pauseAt before any page is open (upstream's clockState = clockModel()).
        private readonly ClockModel _clockModel = new();
        private IBrowserContext? _context;

        // The handlers nobody awaits (dialog routing, route handlers): what they fail with reaches the engine's event sink as an error event,
        // which core throws from the next step that enters the session.
        private readonly BackgroundHandlers _handlers;

        // The requests `waitForRequest` read (upstream's requestViews), which a later route.continue changes.
        private readonly ConditionalWeakTable<IRequest, WebRequest> _requestViews = [];
        private readonly DialogRouter _dialogs;

        private int _artifactCounter;
        private readonly object _downloadGate = new();
        private string? _downloadScratch;

        /// <summary>The attempt's artifact directory (<see cref="EngineStartOptions.ArtifactsDir"/>); null when the session started without one.</summary>
        public string? ArtifactsDir { get; init; }

        /// <summary>The app's site (its registrable domain). A child frame off it is left out of the observation; null admits no child frame (upstream's <c>app.site</c>).</summary>
        public string? Site { get; init; }
        private IPage? _page;
        private readonly object _pageLock = new();
        private readonly SemaphoreSlim _windowBoundsGate = new(1, 1);
        private readonly ConditionalWeakTable<IPage, ViewportRevision> _viewportRevisions = new();
        private static readonly TimeSpan MaxSizeWindowWait = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan HistoryCommitWait = TimeSpan.FromMilliseconds(250);

        // Upstream's ATTACH_TIMEOUT_MS: the budget the browser's own first tab gets to reach about:blank before a new tab replaces it,
        // never the test's action timeout, which a short one would otherwise spend here.
        private const float AttachTimeoutMs = 10_000;

        // The page being opened, with the signal of the call that opens it: a call that joins it opens its own once that one gave up.
        private (Task<IPage> Work, CancellationToken Signal)? _pendingPage;
        private ViewportSize? _viewport;

        // Upstream's viewportRequests and viewportSaved: setViewport calls in the order made, and the latest one the browser took.
        private int _viewportRequests;
        private int _viewportSaved;
        private readonly double? _captureDeviceScaleFactor;

        internal double DeviceScaleFactor => _captureDeviceScaleFactor ?? 1;

        // The media features every page the attempt opens emulates: the configured ones, until EmulateMediaAsync changes them.
        private WebMedia _media;

        // Whether a test took the attempt's browser offline (upstream's AttemptSession.offline).
        private volatile bool _offline;

        // Orders network state changes with context publication, so a restore, reset, or reconnect never publishes a context configured before a toggle.
        private readonly SemaphoreSlim _networkGate = new(1, 1);

        // Pages whose latest failed navigation's chrome-error:// commit may still be in flight when the next one starts, each with the
        // error pages it had committed before that navigation (upstream's pendingErrorNavigation.beforeCommit).
        private readonly System.Collections.Concurrent.ConcurrentDictionary<IPage, int> _pendingErrorPages = new();

        // Upstream's `documents` of each page, counting the chrome-error:// ones.
        private readonly ConditionalWeakTable<IPage, ErrorDocuments> _errorDocuments = new();

        // The emulation each page got as it appeared, so the attempt's own page is ready before it shows.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, Task> _emulated = new();

        // One CDP session per page for history reads, kept for the page's life: detaching it while a test route holds a paused request
        // does not answer, and the traversal has to supersede that request.
        private readonly ConditionalWeakTable<IPage, Lazy<Task<ICDPSession>>> _historySessions = new();

        // The node ids of every tab, so no two tabs give one id.
        private readonly RefIds _ids = new();

        // The refs of a call before any tab is open: nothing is ever minted there, but a lookup finds it empty rather than failing.
        private readonly RefRegistry _noTabRefs;

        // Which screen each page's console messages and errors name (upstream's pageLogs).
        private readonly PageLogTracker _pageLogs;

        /// <summary>The refs of the tab the current call is on: the tab it names, else the tab shown (upstream's <c>TabTarget.refs</c>).</summary>
        internal RefRegistry Refs => (_scope.Value?.Tab ?? ShownTab())?.Refs ?? _noTabRefs;

        // Keyed by the ref id a locate returned; an observed node never has an entry, as ids are minted from one counter.
        private readonly StrictRefs _strict = new();
        private IBrowser _browser;

        // Persistent recovery: the remote default context and page the attempt rides,
        // the shared reconnect in flight, the failure that ended the attempt, and
        // whether an observation was captured since the last reconnect.
        private string? _contextId;
        private TargetIdentity? _target;
        private Task? _recovery;
        private Exception? _failure;
        private bool _firstPage = true;
        private bool _reopening;
        private bool _disposed;

        // Upstream's `disposing`: the close in flight, which every caller waits on.
        private readonly object _disposeGate = new();
        private Task? _disposing;

        // Replaced each time another tab is shown, so a call that named none can tell its tab was left.
        private volatile object _shownEpoch = new();
        private object _generation = new();

        // The lifecycle queue of the surface (upstream's `mutate`): open, close, restart, reset and storage writes take turns.
        private readonly LifecycleQueue _lifecycle = new();

        public WebSession(
            IPlaywright playwright,
            IBrowser browser,
            TimeSpan actionTimeout,
            WebEngineOptions options,
            List<DocumentSetup> documentSetup,
            Func<IBrowserContext, Task> setUpContext,
            Func<string, IReadOnlyDictionary<string, string>?> configuredHeaders,
            SessionSeams seams,
            PersistentConnect? persistent = null,
            IReadOnlyList<HttpCredentials>? credentials = null,
            LeaseScope? lease = null
        )
        {
            _lease = lease;
            _noTabRefs = new RefRegistry(_ids);
            _handlers = new BackgroundHandlers(Report);
            _dialogs = new DialogRouter(_handlers);
            RequestTrackers = new RequestTrackerHub(_handlers);
            _playwright = playwright;
            _documentSetup = documentSetup;
            _browser = browser;
            _options = options;
            _setUpContext = setUpContext;
            _configuredHeaders = configuredHeaders;
            _seams = seams;
            _persistent = persistent;
            _testIdAttribute = options.TestIdAttribute;
            _credentials = credentials;
            _media = ConfiguredMedia(options);
            _captureDeviceScaleFactor = options.Viewport is null ? null : options.DeviceScaleFactor ?? 1;
            _viewport = options.Viewport is { } viewport
                ? new ViewportSize { Width = viewport.Width, Height = viewport.Height }
                : null;
            _actionTimeout = actionTimeout;
            _pageLogs = new PageLogTracker(page =>
                _persistent is not null && !_ownPages.TryGetValue(page, out _) && !_claimed.TryGetValue(page, out _)
            );
        }

        private IPage Page
        {
            get
            {
                return _scope.Value?.Page
                    ?? _page
                    ?? throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen);
            }
        }

        private float ActionMs => (float)_actionTimeout.TotalMilliseconds;

        internal IPage LivePage => Page;

        /// <summary>Whether what <paramref name="page"/> logs is left out: a tab a persistent browser had open beside its own or another client opened later, or its own tab until the attempt's first page moves it (upstream's <c>AttemptSession.isLeftOut</c>).</summary>
        internal bool IsLeftOut(IPage page) => _pageLogs.IsLeftOut(page);

        internal IBrowserContext LiveContext => RequireContext();

        /// <summary>This session's page and context for <see cref="SurfaceOf(object)"/>; null on Chromium.</summary>
        internal PlaywrightLiveSurface? LiveSurface() =>
            _browser.BrowserType.Name == BrowserConnection.NameOf(BrowserName.Chromium)
                ? null
                : new PlaywrightLiveSurface(
                    () =>
                    {
                        ThrowIfEnded();
                        return Page is { IsClosed: false } page
                            ? page
                            : throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen);
                    },
                    () =>
                    {
                        ThrowIfEnded();
                        return RequireContext();
                    }
                );

        private void ThrowIfEnded()
        {
            if (_disposed)
            {
                throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    "the attempt this browser belongs to has ended"
                );
            }
        }

        public string Route => Routes.LocationOf(Page.Url);

        public Task OpenAsync(string url, CancellationToken cancellationToken) =>
            OpenAsync(url, OperationContext.Test, cancellationToken);

        /// <summary>The app as the harness resolved it (<see cref="EngineStartOptions.BaseUrl"/>), normalized for <see cref="Urls.ResolveNavigationUrl"/>; null when the target declares no URL.</summary>
        internal NormalizedBaseUrl? AppBase => Urls.BaseOf(BaseUrl);

        // The operation's timeout bounds the navigation (upstream's open(url, operation)); a context with none leaves the action timeout.
        // The URL arrives as written: the engine resolves it against the app's base and enforces its scheme policy (upstream's `navigate`).
        public Task OpenAsync(string url, OperationContext operation, CancellationToken cancellationToken) =>
            OpenAsync(url, operation, null, cancellationToken);

        public Task OpenAsync(
            string url,
            OperationContext operation,
            GotoWaitUntil? waitUntil,
            CancellationToken cancellationToken
        )
        {
            var resolved = Urls.ResolveNavigationUrl(url, AppBase);
            // A navigation that can open the first page takes a turn in the lifecycle queue; one a named background tab owns runs directly.
            if (operation.Screen is null || operation.Screen == OperationContext.FirstScreen)
            {
                return MutateAsync("navigation", operation, cancellationToken, async (current, signal) =>
                {
                    await ReopenLocalContextAsync(signal).ConfigureAwait(false);
                    await OpenOnTabAsync(resolved, current, waitUntil, signal).ConfigureAwait(false);
                });
            }

            return OpenOnTabAsync(resolved, operation, waitUntil, cancellationToken);
        }

        private Task OpenOnTabAsync(
            string resolved,
            OperationContext operation,
            GotoWaitUntil? waitUntil,
            CancellationToken cancellationToken
        )
        {
            // Upstream's settleScripts: app.open and screen.navigate that name no waitUntil settle the page's async scripts after
            // DOMContentLoaded and leave the navigation to the app from then on.
            var settleScripts = waitUntil is null;
            return OnTabAsync(
                operation,
                () =>
                    ActedAsync(cancellationToken, () => GuardMutationAsync("navigation", cancellationToken, async () =>
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            try
                            {
                                var recovery = Budget("navigate to " + resolved, cancellationToken, operation.Timeout);
                                var replaced =
                                    await recovery
                                        .WithinAsync(ReplaceCrashedPageAsync(recovery, cancellationToken))
                                        .ConfigureAwait(false)
                                    is not null;
                                if (replaced)
                                {
                                    _scope.Value = _scope.Value?.OnNewPage();
                                }

                                await NavigatingAsync(
                                        async () =>
                                        {
                                            await EnsurePageAsync(first: false, cancellationToken: cancellationToken)
                                                .ConfigureAwait(false);

                                            // The budget is the navigation's: opening the first page does not spend it.
                                            var budget = Budget(
                                                "navigate to " + resolved,
                                                cancellationToken,
                                                operation.Timeout
                                            );
                                            await SettlePendingErrorAsync(Page, budget, cancellationToken)
                                                .ConfigureAwait(false);

                                            // A new document landed when its DOMContentLoaded fired, as upstream tells by the
                                            // navigation's loaderId; a same-document navigation skips settleScripts.
                                            var documentLoaded = false;
                                            // Upstream's navigationEvent: app.open and screen.navigate default to
                                            // DOMContentLoaded, so a stalled image does not hold them.
                                            var until = waitUntil switch
                                            {
                                                GotoWaitUntil.Load => WaitUntilState.Load,
                                                GotoWaitUntil.NetworkIdle => WaitUntilState.NetworkIdle,
                                                _ => WaitUntilState.DOMContentLoaded,
                                            };
                                            EventHandler<IPage>? onDocumentLoaded = (_, _) => documentLoaded = true;
                                            Page.DOMContentLoaded += onDocumentLoaded;
                                            try
                                            {
                                                await budget
                                                    .WithinAsync(
                                                        NavigationError.RaiseAsync(
                                                            () =>
                                                                UnlessDocumentFailsAsync(Page, resolved, page =>
                                                                    page.GotoAsync(
                                                                        resolved,
                                                                        new PageGotoOptions
                                                                        {
                                                                            WaitUntil = until,
                                                                            Timeout = budget.FullPlaywrightTimeout,
                                                                        }
                                                                    )
                                                                ),
                                                            Page,
                                                            resolved,
                                                            budget
                                                        )
                                                    )
                                                    .ConfigureAwait(false);
                                                if (replaced)
                                                {
                                                    await LoadStandInAsync(Page, until, budget).ConfigureAwait(false);
                                                }
                                            }
                                            finally
                                            {
                                                Page.DOMContentLoaded -= onDocumentLoaded;
                                            }

                                            if (settleScripts && documentLoaded)
                                            {
                                                await SettleScriptsAsync(Page, budget, cancellationToken)
                                                    .ConfigureAwait(false);
                                            }
                                        },
                                        openPage: true,
                                        settleScripts: settleScripts,
                                        cancellationToken: cancellationToken
                                    )
                                    .ConfigureAwait(false);
                            }
                            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
                            {
                                throw new EngineException(
                                    EngineErrorCodes.Cancelled,
                                    "navigate to " + resolved + " cancelled",
                                    retryable: false,
                                    ex
                                );
                            }
                            catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(Page))
                            {
                                throw WebErrors.CrashedDuring("navigation", ex);
                            }
                            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                            {
                                throw WebErrors.Translate(ex, "navigate to " + resolved);
                            }
                        })),
                openPage: true,
                cancellationToken: cancellationToken
            );
        }

        /// <summary>
        /// Runs a navigation, failing it when the body of the document that answered it fails to load, such as one that does not
        /// decode (upstream's <c>failedMainDocument</c> of <c>chromium/page.ts</c>). Playwright waits for a load event such a
        /// document never fires. A body the browser or a later navigation aborted is not a failure.
        /// </summary>
        private static async Task<IResponse?> UnlessDocumentFailsAsync(
            IPage page,
            string url,
            Func<IPage, Task<IResponse?>> navigate
        )
        {
            var answered = new System.Collections.Concurrent.ConcurrentDictionary<IRequest, bool>();
            var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            EventHandler<IResponse> onResponse = (_, response) =>
            {
                if (response.Request.IsNavigationRequest && ReferenceEquals(response.Frame, page.MainFrame))
                {
                    answered[response.Request] = true;
                }
            };
            EventHandler<IRequest> onRequestFailed = (_, request) =>
            {
                if (answered.ContainsKey(request) && request.Failure is { } error && !NetworkTrace.IsCancelled(error))
                {
                    failed.TrySetResult(error);
                }
            };
            page.Response += onResponse;
            page.RequestFailed += onRequestFailed;
            try
            {
                var navigation = navigate(page);
                await Task.WhenAny(navigation, failed.Task).ConfigureAwait(false);
                if (!failed.Task.IsCompleted)
                {
                    return await navigation.ConfigureAwait(false);
                }

                _ = navigation.ContinueWith(static task => task.Exception, TaskScheduler.Default);
                throw new PlaywrightException(await failed.Task.ConfigureAwait(false) + " at " + url);
            }
            finally
            {
                page.Response -= onResponse;
                page.RequestFailed -= onRequestFailed;
            }
        }

        /// <summary>
        /// Waits a moment for the async scripts a document is still starting after DOMContentLoaded (upstream's <c>settleScripts</c> of
        /// <c>chromium/page.ts</c>): none, a hidden page, or a document with no external async script returns at once. The allowance ends
        /// the wait, as upstream's <c>raceWait</c> races its deadline and ignores the timeout; a navigation that leaves the document ends
        /// it too.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "An allowance that runs out or a navigation that leaves the document leaves the page's scripts to settle on their own, as upstream ignores both"
        )]
        private static async Task SettleScriptsAsync(
            IPage page,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var allowance = Math.Min(200, budget.Left.TotalMilliseconds / 2);
            if (allowance <= 0)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var settle = PageWorld.FrameEvaluateAsync<JsonElement?>(page.MainFrame, PageScript.SettleScripts);
            _ = settle.ContinueWith(
                static abandoned => _ = abandoned.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            try
            {
                await settle.WaitAsync(TimeSpan.FromMilliseconds(allowance), cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The allowance ran out; the page's scripts settle on their own.
            }
            catch (PlaywrightException ex) when (WebErrors.IsNavigationRace(ex))
            {
                // The document the scripts were settling left for another: nothing is left to wait for.
            }
        }

        /// <summary>
        /// Upstream's web <c>openApp</c>: foregrounds the first tab or opens the configured URL, replacing all tabs on restart. A running
        /// app keeps its page and brings its first tab forward.
        /// </summary>
        public Task OpenAppAsync(object? options, OperationContext operation, CancellationToken cancellationToken) =>
            MutateAsync("app.open", operation, cancellationToken, (current, signal) =>
                GuardMutationAsync("app.open", signal, async () =>
                {
                    Internal.Options.RejectUnknownOptions("app.open", options, typeof(E2E.AppOpenOptions));
                    await ReopenLocalContextAsync(signal).ConfigureAwait(false);
                    var restart = options is AppOpenOptions { Restart: true };
                    var first = OpenTabs().FirstOrDefault(tab => IsFirst(tab) && IsOpen(tab));
                    if (!restart && first is { NeedsNavigation: false })
                    {
                        if (!ReferenceEquals(first, ShownTab()))
                        {
                            await GuardMutationAsync("tab", signal, () => ShowTabAsync(first)).ConfigureAwait(false);
                        }

                        return;
                    }

                    var url = AppBase?.Href ?? Urls.ResolveNavigationUrl("", AppBase);
                    var deadline = new OperationBudget(
                        current.Timeout ?? _actionTimeout,
                        "app.open",
                        signal,
                        _seams.Clock
                    );
                    if (restart)
                    {
                        await GuardMutationAsync("close", signal, () => CloseTabsAsync(signal)).ConfigureAwait(false);
                    }
                    else if (first is { NeedsNavigation: true })
                    {
                        await GuardMutationAsync("tab", signal, () => CloseTabAsync(first)).ConfigureAwait(false);
                    }

                    await OpenOnTabAsync(
                            url,
                            current with
                            {
                                Screen = OperationContext.FirstScreen,
                                Timeout = deadline.Left,
                            },
                            null,
                            signal
                        )
                        .ConfigureAwait(false);
                })
            );

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
            ObserveAsync(null, _actionTimeout, cancellationToken);

        public Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
            ObserveAsync(null, timeout, cancellationToken);

        public Task<Observation> ObserveAsync(OperationContext context, CancellationToken cancellationToken) =>
            ObserveAsync(null, context.Timeout ?? _actionTimeout, context, cancellationToken);

        public Task<Observation> ObserveAsync(
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ObserveAsync(null, timeout, context, cancellationToken);

        // The least a locate's read is given, so the last poll of a wait at its deadline still reads the page and the wait fails on what it saw.
        private static readonly TimeSpan MinLocateRead = TimeSpan.FromMilliseconds(500);

        // Leave time for a fresh screenshot after semantic capture expires (upstream's PIXEL_FALLBACK_RESERVE_MS).
        private static readonly TimeSpan PixelFallbackReserve = TimeSpan.FromSeconds(2);

        /// <summary>
        /// One atomic semantic observation (upstream's <c>observe</c> in <c>surface.ts</c>), within <paramref name="timeout"/>, the operation
        /// budget. With <see cref="ObserveOptions.Pixels"/>, viewport pixels are captured alongside the tree rather than after it, so
        /// the image and the node geometry describe the page as closely in time as two engine calls can.
        /// </summary>
        public Task<Observation> ObserveAsync(
            ObserveOptions? options,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => ObserveAsync(options, timeout, OperationContext.Test, cancellationToken);

        /// <summary><see cref="ObserveAsync(ObserveOptions?, TimeSpan, CancellationToken)"/> of the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown.</summary>
        public Task<Observation> ObserveAsync(
            ObserveOptions? options,
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        ) => OnTabAsync(context, () => GuardAsync("observe", cancellationToken, async () =>
                    {
                        var budget = Budget("observe", cancellationToken, timeout);
                        return await Scoped
                            .ObserveInTurnAsync(budget, () =>
                                ReadingTabAsync(() => CaptureInTurnAsync(options, budget), cancellationToken)
                            )
                            .ConfigureAwait(false);
                    }), cancellationToken: cancellationToken);

        /// <summary>One <see cref="CaptureObservationAsync(IPage, ObserveOptions?, OperationBudget)"/> outside the observe turn and unpublished; for tests.</summary>
        internal Task<Observation> CaptureObservationAsync(
            ObserveOptions? options,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => OnTabAsync(OperationContext.Test, () => GuardAsync("observe", cancellationToken, () =>
                    {
                        var budget = Budget("observe", cancellationToken, timeout);
                        return ReadingTabAsync(
                            async () =>
                            {
                                var (observation, walk) = await CaptureObservationAsync(Page, options, budget)
                                    .ConfigureAwait(false);
                                // Nothing publishes it (upstream's `RefRegistry.dispose(result.generation)`).
                                walk.Release();
                                return observation;
                            },
                            cancellationToken
                        );
                    }), cancellationToken: cancellationToken);

        /// <summary>
        /// One observation that holds its tab's turn: captured privately, then published only into the tab that requested it (upstream's
        /// <c>captureInTurn</c> in <c>surface.ts</c>).
        /// </summary>
        private async Task<Observation> CaptureInTurnAsync(ObserveOptions? options, OperationBudget budget)
        {
            var page = Page;
            var refs = Refs;
            var capture = refs.BeginCapture();
            var (observation, walk) = await ReadThroughPendingNavigationAsync(page, budget, () =>
                    CaptureObservationAsync(page, options, budget)
                )
                .ConfigureAwait(false);
            try
            {
                // A page replaced while the capture ran owns none of the refs it read (upstream's `requirePage() !== page` in `captureInTurn`).
                if (_scope.Value is { } scoped)
                {
                    scoped.Check();
                }
                else if (!ReferenceEquals(_page, page))
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "observation page was replaced",
                        retryable: true
                    );
                }

                refs.Publish(capture, new CapturedObservation(observation, walk.Generation));
                Scoped.Observed();
                return observation;
            }
            catch
            {
                walk.Release();
                throw;
            }
        }

        /// <summary>
        /// One observation transaction: semantic capture, pixels, and staged refs (upstream's <c>captureObservation</c> in
        /// <c>observation-capture.ts</c>, published as <c>captureInTurn</c> in <c>surface.ts</c> does). A screen whose semantic read timed
        /// out is answered with fresh pixels alone when <see cref="ObserveOptions.PixelFallback"/> allows it. Callers hold their turn
        /// (<see cref="TabTarget.ObserveInTurnAsync{T}"/>).
        /// </summary>
        private async Task<(Observation Observation, FrameWalk Walk)> CaptureObservationAsync(
            IPage page,
            ObserveOptions? options,
            OperationBudget budget
        )
        {
            ThrowIfCrashed(page);
            var walk = new FrameWalk { Site = Site };
            try
            {
                var fallback = options?.PixelFallback == true;
                var semantic = fallback
                    ? budget.WithTimeout(
                        budget.Left - TimeSpan.FromTicks(Math.Min(PixelFallbackReserve.Ticks, budget.Left.Ticks / 4))
                    )
                    : budget;

                // The initial image is independent of the reader. A fallback always takes a fresh one.
                var pixelCapture =
                    options?.Pixels == true
                        ? InitialPixelsAsync(page, semantic, options.FullPage, options?.Scale)
                        : Task.FromResult<EngineScreenshot?>(null);
                // A cancel that ends the image after the read failed has nobody awaiting it.
                _ = pixelCapture.ContinueWith(
                    static abandoned => _ = abandoned.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                Observation observation;
                try
                {
                    var roots = await CollectAsync(page.MainFrame, walk, semantic, framePath: []).ConfigureAwait(false)
                        ?? [];
                    var pixels = await pixelCapture.ConfigureAwait(false);
                    // The location the read decided (upstream's captured.location), not the page's URL after it.
                    var url = walk.Location ?? page.Url;
                    observation = new Observation
                    {
                        Route = Routes.LocationOf(url),
                        Location = url,
                        Tabs = TabsReport(),
                        Roots = roots.Select(node => ToNode(node, _testIdAttribute, located: false)).ToList(),
                        Truncated = walk.Truncated,
                        Viewport = walk.Viewport,
                        Pixels = pixels,
                    };
                }
                catch (EngineException cause) when (fallback && cause.Code == EngineErrorCodes.OperationTimeout)
                {
                    walk.Release();
                    await pixelCapture.ConfigureAwait(false);
                    var viewport = await WebSupport.CurrentViewportAsync(page, budget).ConfigureAwait(false);
                    var pixels = await WebObserve
                        .CapturePixelsAsync(
                            page,
                            budget,
                            viewport,
                            options?.FullPage == true,
                            options?.Scale,
                            CaptureForScreenshot,
                            _captureDeviceScaleFactor
                        )
                        .ConfigureAwait(false);
                    var url = page.Url;
                    observation = new Observation
                    {
                        Route = Routes.LocationOf(url),
                        Location = url,
                        Tabs = TabsReport(),
                        Roots = [],
                        Truncated = true,
                        TreeUnavailable = true,
                        Viewport = new TraceViewport(viewport.Width, viewport.Height),
                        Pixels = pixels,
                    };
                }

                return (observation, walk);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                walk.Release();
                throw WebErrors.NavigationStaleOr(ex, "observe");
            }
            catch
            {
                // A read that failed leaves no reachable ids behind.
                walk.Release();
                throw;
            }
        }

        // The pixels taken with the semantic read, best effort: a screenshot that cannot be taken costs the observation its image, not the
        // step (upstream's `.catch(() => undefined)`). A cancel is not swallowed: it surfaces when the capture awaits them.
        private async Task<EngineScreenshot?> InitialPixelsAsync(
            IPage page,
            OperationBudget budget,
            bool fullPage,
            ScreenshotScale? scale = null
        )
        {
            try
            {
                var viewport = await WebSupport.CurrentViewportAsync(page, budget).ConfigureAwait(false);
                return await WebObserve
                    .CapturePixelsAsync(
                        page,
                        budget,
                        viewport,
                        fullPage,
                        scale,
                        CaptureForScreenshot,
                        _captureDeviceScaleFactor
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !(fullPage && RefusedCapture(ex)))
            {
                return null;
            }
        }

        // Upstream's `refusedCapture`: a full page the browser will not paint fails the observation, so a caller can fall back to the viewport.
        private static bool RefusedCapture(Exception cause) =>
            cause is EngineException { Code: EngineErrorCodes.UnsupportedCapability };

        /// <summary>
        /// Resolves a locator against the page as it is now, in the engine: it projects the expression onto a Playwright locator over the
        /// selector engines (<see cref="WebLocators.ProjectExpression(IPage, LocatorExpression, ProjectionOptions)"/>) and reads every match, fully (upstream's <c>locate</c> in
        /// <c>surface.ts</c>). Each match is read by the <c>e2e-read</c> engine in the task that finds it (<see cref="ReadSelector"/>), so a
        /// page that replaces it a frame later cannot detach it before the read. On Chromium that engine runs in the engine world
        /// (<see cref="PageWorld.UsesEngineWorld(IPage)"/>), past getters the page defines. Elsewhere it runs in the page's main world, so where
        /// <see cref="ReadSelector.ReadsOffPage"/> allows it, Playwright matches in its utility world instead and the <c>e2e-collect</c> engine
        /// reads each match there in the same task (inside frame nodes too), unless the document has a closed shadow root out of that world's reach. A
        /// <c>displayValue</c> query
        /// is filtered here by the value each element reported, so no per-node calls are needed; any <c>first</c>/<c>last</c>/<c>nth</c>
        /// on such a query then selects among those matches, and a filter placed after a position is checked on the selected element. A
        /// <c>visible</c> query drops the candidates whose hidden state the same read reported before either of those, so a position is among
        /// shown matches. <paramref name="timeout"/> is the budget left for the wait: the read runs under it, or under the action timeout
        /// when that is shorter.
        /// </summary>
        public Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => LocateAsync(expression, timeout, OperationContext.Test, cancellationToken);

        /// <summary><see cref="LocateAsync(LocatorExpression, TimeSpan, CancellationToken)"/> on the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown.</summary>
        public Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => LocateOnTabAsync(expression, timeout, cancellationToken),
                cancellationToken: cancellationToken
            );

        private async Task<IReadOnlyList<SemanticNode>> LocateOnTabAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(expression);
            try
            {
                var located = await GuardAsync("locate", cancellationToken, () => ReadingTabAsync(
                            async () =>
                            {
                                var budget = LocateBudget(timeout, cancellationToken);
                                return FrameProbe.Of(expression) is { } probe
                                    ? await ProbeObservedAsync(probe, budget, cancellationToken).ConfigureAwait(false)
                                    : await LocateNowAsync(expression, budget, cancellationToken).ConfigureAwait(false);
                            },
                            cancellationToken
                        ))
                    .ConfigureAwait(false);
                return [.. located];
            }
            catch (EngineException ex)
                when (ex.Code == EngineErrorCodes.EngineFailure && ex.InnerException is PlaywrightException cause)
            {
                // Upstream's pageScriptFailure around locate: a page that replaced a built-in the in-page code needs fails the test, not the engine.
                var pageFailure = await WebErrors
                    .PageScriptFailureAsync(Page, cause, "locate", (float)timeout.TotalMilliseconds)
                    .ConfigureAwait(false);
                throw pageFailure is null ? ex : pageFailure;
            }
        }

        /// <summary>The body of <see cref="LocateAsync(LocatorExpression, TimeSpan, CancellationToken)"/>, inside its guard (upstream's <c>locateNow</c>).</summary>
        private async Task<IReadOnlyList<SemanticNode>> LocateNowAsync(
            LocatorExpression expression,
            OperationBudget budget,
            CancellationToken cancellationToken,
            ObservedScope? observed = null,
            bool? inUtilityWorld = null
        )
        {
            // Handles a predicate query pins, disposed on every path that hands none of them out.
            IReadOnlyList<IElementHandle>? handles = null;
            var handed = false;
            ThrowIfCrashed(Page);
            try
            {
                RefuseCaptures(expression);
                var frame = observed?.Frame
                    ?? await FrameOfAsync(WebLocators.FrameSelectors(expression), budget).ConfigureAwait(false);
                // A raw role= state filter is matched where Playwright's own locator matches it, away from the page's getters, and outside
                // the engine world `e2e-collect` reads its matches there.
                var nativeState = ReadSelector.FiltersNativeState(expression);
                // .NET-only: other expressions are matched there too, closed shadow roots included through the bridge, and read the same way.
                var locateFrame = frame.Frame ?? Page.MainFrame;
                var offPage =
                    !nativeState && observed is null && (inUtilityWorld ?? ReadSelector.ReadsOffPage(expression));
                var engineWorld = PageWorld.UsesEngineWorld(Page);
                // In the engine world (Chromium) `e2e-read` is a utility-world engine too, so it reads past the page's getters in the query
                // itself. Elsewhere it runs in the page's main world, so a match made away from that world is read by `e2e-collect`.
                var readApart = !engineWorld && (nativeState || offPage);
                var matching = readApart ? ReadSelector.WithoutLastCapture(expression) : expression;
                var projection = new ProjectionOptions(_testIdAttribute, frame.Hidden, expression.IncludeHidden)
                {
                    FrameUnrendered = frame.Unrendered,
                    OffPage = offPage,
                };
                var projected = WebLocators.ProjectExpression(Page, matching, projection);
                // Unless it is read apart, every match is read by the `e2e-read` selector engine in the task that finds it, so a page that replaces
                // it a frame later cannot detach it before the read. A predicate-filtered match is one element among many candidates (every input with a
                // value, every control the label engine kept). Re-resolving it by position at action time would act on a neighbor whenever
                // the page inserted or removed an element in between, so such matches are pinned to the handles of the elements the query
                // returned, and their reads are taken back from those very handles: what was read and what is acted on are one set of
                // elements by construction.
                var read = ReadSelector.Create(_testIdAttribute, ReadNode.SecureFieldSelector);
                var reading = readApart ? projected.Locator : projected.Locator.Locator(read.Selector);
                async Task<IReadOnlyList<IElementHandle>> MatchAsync()
                {
                    if (observed is not null)
                    {
                        return await ObservedFrame
                            .ProbeMatchesAsync(observed.Target, reading, budget)
                            .ConfigureAwait(false);
                    }

                    var group = engineWorld ? PageWorld.NewGroup() : null;
                    var query = (
                        group is null ? reading : reading.Locator(PageWorld.StashSelector(group))
                    ).ElementHandlesAsync();
                    IReadOnlyList<IElementHandle> matched;
                    try
                    {
                        matched = await budget.WithinAsync(query).ConfigureAwait(false);
                    }
                    catch
                    {
                        // The handles of a query the deadline or a cancel abandoned still arrive.
                        WebSupport.DisposeAllWhenSettled(query);
                        if (group is not null)
                        {
                            _ = PageWorld.ForgetGroupWhenSettledAsync(locateFrame, group, query);
                        }

                        throw;
                    }

                    if (group is not null)
                    {
                        for (var index = 0; index < matched.Count; index++)
                        {
                            PageWorld.Track(matched[index], locateFrame, group, index);
                        }

                        await PageWorld.CacheGroupAsync(locateFrame, group, matched).ConfigureAwait(false);
                    }

                    return matched;
                }

                System.Text.Json.JsonElement json = default;
                if (readApart)
                {
                    var token = Guid.NewGuid().ToString();
                    var take = ReadSelector.Collect(token, _testIdAttribute, take: true);
                    // In frame nodes, the query is made in the innermost frame as resolved above: a text read on a frame locator chain
                    // waits for a frame that is not there, while one on a detached frame fails at once.
                    var document = frame.InFrame ? frame.Frame : null;
                    var query = document is null
                        ? projected
                        : WebLocators.ProjectExpression(
                            document,
                            WebLocators.WithoutFrameScopes(matching, selectors: true),
                            projection
                        );
                    // Handles are needed where a predicate or a probe picks among the matches. A selector that enters a frame itself
                    // takes them too, since its text read would wait for that frame. Otherwise one call both matches and reads, and
                    // the matches are acted on through the locator.
                    var pinned =
                        observed is not null
                        || projected is not { DisplayValue: null, Name: null }
                        || (frame.InFrame && document is null)
                        || ObservedFrame.CompiledSelector(query.Locator)?.Contains("enter-frame") != false;
                    reading = (pinned ? projected : query).Locator.Locator(
                        ReadSelector.Collect(token, _testIdAttribute, keep: pinned)
                    );
                    if (pinned)
                    {
                        handles = await MatchAsync().ConfigureAwait(false);
                    }

                    var bridged = false;
                    var complete = true;
                    if (handles is not { Count: 0 })
                    {
                        var carrier =
                            handles is null ? reading.Or(document?.Locator(take) ?? Page.Locator(take))
                            : await budget.WithinAsync(PageWorld.OwnerFrameAsync(handles[0])).ConfigureAwait(false)
                                is { } owner
                                ? owner.Locator(take)
                            : Page.Locator(take);
                        string? text;
                        try
                        {
                            text = await budget
                                .WithinAsync(carrier.TextContentAsync(new() { Timeout = budget.PlaywrightTimeout }))
                                .ConfigureAwait(false);
                        }
                        catch (PlaywrightException) when (handles is null && document is { IsDetached: true })
                        {
                            // The frame went between its resolution and the read: resolve it again.
                            return await LocateNowAsync(expression, budget, cancellationToken, observed, inUtilityWorld)
                                .ConfigureAwait(false);
                        }

                        using var collected = System.Text.Json.JsonDocument.Parse(text!);
                        bridged = collected.RootElement.GetProperty("bridged").GetBoolean();
                        json = collected.RootElement.GetProperty("reads").Clone();
                        // The page took a new document between the query and the take of its reads.
                        complete = handles is null || json.GetArrayLength() == handles.Count;
                    }

                    // A document this world hears no closed shadow roots from, as one older than the bridge or a match of none, is
                    // asked for them; one that has some is located through the main-world engines. A raw state filter asks for none.
                    if (
                        !complete
                        || (
                            offPage
                            && !bridged
                            && await HasClosedShadowRootsAsync(expression, budget, locateFrame).ConfigureAwait(false)
                        )
                    )
                    {
                        // The finally below releases this attempt's handles.
                        return await LocateNowAsync(
                                expression,
                                budget,
                                cancellationToken,
                                observed,
                                inUtilityWorld: false
                            )
                            .ConfigureAwait(false);
                    }
                }
                else
                {
                    if (
                        observed is not null
                        || engineWorld
                        || projected.DisplayValue is not null
                        || projected.Name is not null
                    )
                    {
                        handles = await MatchAsync().ConfigureAwait(false);
                    }

                    var base64 = Transfer.PrefersBase64Transfer(_options.BrowserName);
                    // The reads are data: a missing one is a null in the array, which only a typed read turns into a node.
                    json =
                        handles is null
                            ? await budget
                                .WithinAsync(
                                    reading.EvaluateAllAsync<System.Text.Json.JsonElement>(
                                        ReadSelector.TakeReadsFunction,
                                        new { token = read.Token, base64 }
                                    )
                                )
                                .ConfigureAwait(false)
                        : handles.Count == 0 ? default
                        : await budget
                            .WithinAsync(
                                PageWorld.ElementsFunctionAsync<System.Text.Json.JsonElement>(
                                    handles,
                                    ReadSelector.TakeReadsFunction,
                                    () =>
                                        new
                                        {
                                            token = read.Token,
                                            testIdAttribute = _testIdAttribute,
                                            elements = handles,
                                            base64,
                                        },
                                    new
                                    {
                                        token = read.Token,
                                        testIdAttribute = _testIdAttribute,
                                        base64,
                                    }
                                )
                            )
                            .ConfigureAwait(false);
                }

                WebNode?[] taken = json.ValueKind
                    is System.Text.Json.JsonValueKind.Array
                        or System.Text.Json.JsonValueKind.String
                    ? Transfer.DecodeJsonTransfer<WebNode?[]>(json, JsonDefaults.ObservationOptions)!
                    : [];

                if (taken.Any(raw => raw is null))
                {
                    throw new TestException(
                        "INVALID_LOCATOR",
                        "a selector that captures with * (*css=article >> text=Hello) is not supported: use Filter(Locator) instead"
                    );
                }

                var reads = taken.Select(raw => raw!).ToList();
                // Outside a probe and a predicate, its matches are still acted on through the locator, as every other selector's are.
                if ((nativeState || offPage) && observed is null && projected is { DisplayValue: null, Name: null })
                {
                    foreach (var handle in handles ?? [])
                    {
                        WebSupport.DisposeQuietly(handle);
                    }

                    handles = null;
                }

                // As for an observation: only a structured answer is tagged, so a page attribute named `$id` stays in a JSON text one.
                DropReferenceTags(reads, json.ValueKind != System.Text.Json.JsonValueKind.String);
                foreach (var raw in reads)
                {
                    if (frame.Hidden)
                    {
                        raw.Hidden = true;
                    }

                    if (frame.InFrame)
                    {
                        // A node read in a frame is in the top-level viewport's space, as the observation tree reports it, the frame's scale included.
                        if (frame.Scale is { } scale)
                        {
                            ScaleBoxes([raw], scale);
                        }

                        Place([raw], frame.Content, frame.Bounds);
                    }
                }

                var nodes = reads.Select(raw => ToNode(raw, _testIdAttribute, located: true)).ToList();
                var candidates = nodes
                    .Select((node, index) => (Node: node, Index: index))
                    .Where(candidate => !(projected.Visible && !LocatorEngine.IsNodeVisible(candidate.Node)))
                    .ToList();

                // An exact label query matches any of the control's labels as the reader names them, so text a label marks aria-hidden (a
                // required-field marker) never hides a field, and an aria-label override or a second label does not either.
                Func<(SemanticNode Node, int Index), bool>? predicate = projected switch
                {
                    { DisplayValue: { } value } => candidate =>
                        value.Match.Matches(candidate.Node.Value ?? "", value.Exact),
                    // An off-page exact label query was already filtered by its engine in the utility world; the node read below runs in the
                    // page's main world, where a getter the page defines could disagree with what the engine matched.
                    { Name: { } name } when !offPage => candidate =>
                        reads[candidate.Index].Labels is { } labels
                        && labels.Any(label => name.Match.Matches(label, name.Exact)),
                    _ => null,
                };
                // A filter after a position runs on that one element alone.
                async Task<bool> PassesFilterAsync(
                    (SemanticNode Node, int Index) candidate,
                    LocatorFilterOptions options
                )
                {
                    var filtered = projected.Locator.Nth(candidate.Index).Filter(options);
                    if (observed is null)
                    {
                        return await budget.WithinAsync(filtered.CountAsync()).ConfigureAwait(false) > 0;
                    }

                    var hits = await ObservedFrame
                        .ProbeMatchesAsync(observed.Target, filtered, budget)
                        .ConfigureAwait(false);
                    try
                    {
                        return hits.Count == 1
                            && await budget
                                .WithinAsync(PageWorld.SameElementsAsync([hits[0]], [handles![candidate.Index]]))
                                .ConfigureAwait(false);
                    }
                    finally
                    {
                        foreach (var hit in hits)
                        {
                            WebSupport.DisposeQuietly(hit);
                        }
                    }
                }

                var matched = predicate is null ? candidates : candidates.Where(predicate).ToList();
                var matches =
                    predicate is null && projected.Steps.Count == 0
                        ? matched
                        : await WebLocators
                            .ApplyPostSteps(matched, projected.Steps, PassesFilterAsync)
                            .ConfigureAwait(false);
                if (observed is not null && handles is not null && matches.Count > 0)
                {
                    // The probe holds only if the observed element is among the matches; the finally releases every handle otherwise.
                    var elements = matches.Select(match => handles[match.Index]).ToList();
                    var found = await budget
                        .WithinAsync(PageWorld.ContainsElementAsync(observed.Target, elements))
                        .ConfigureAwait(false);
                    if (!found)
                    {
                        return [];
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (handles is not null)
                {
                    // Only the matches keep their handles; the rest would otherwise live until the page goes.
                    var kept = matches.Select(match => match.Index).ToHashSet();
                    for (var index = 0; index < handles.Count; index++)
                    {
                        if (!kept.Contains(index))
                        {
                            WebSupport.DisposeQuietly(handles[index]);
                        }
                    }
                }

                var located = new List<SemanticNode>(matches.Count);
                foreach (var (node, index) in matches)
                {
                    // A single match keeps the strict locator, so a ref that turns ambiguous between locate and perform is stale instead of
                    // acting on whichever element is first.
                    ActionTarget target = handles is not null
                        ? new ElementTarget(handles[index])
                        : new LocatorTarget(
                            reads.Count == 1 ? projected.Locator : projected.Locator.Nth(index),
                            locateFrame
                        );
                    var id = Refs.StoreLocated(target);
                    reads[index].Ref = id;
                    var stored = ToNode(reads[index], _testIdAttribute, located: true);
                    if (handles is null && reads.Count == 1)
                    {
                        _strict.Set(stored.Ref.Id, expression, offPage);
                    }

                    located.Add(stored);
                }

                handed = true;
                return located;
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                throw WebErrors.StaleOr(ex, "locate");
            }
            finally
            {
                if (!handed)
                {
                    foreach (var handle in handles ?? [])
                    {
                        WebSupport.DisposeQuietly(handle);
                    }
                }
            }
        }

        /// <summary>The budget of one locate: the wait's own time when it is shorter than the action timeout, floored at <see cref="MinLocateRead"/>.</summary>
        private OperationBudget LocateBudget(TimeSpan timeout, CancellationToken cancellationToken) =>
            Budget(
                "locate",
                cancellationToken,
                timeout < _actionTimeout
                    ? TimeSpan.FromMilliseconds(Math.Max(timeout.TotalMilliseconds, MinLocateRead.TotalMilliseconds))
                    : null
            );

        /// <summary>
        /// Runs the query of an <c>observedTarget</c> expression inside the document of the node an observation listed, when the path the
        /// observation read for it still holds; every other state answers no matches. Each match carries the observed frame path.
        /// </summary>
        private async Task<IReadOnlyList<SemanticNode>> ProbeObservedAsync(
            FrameProbeTarget probe,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            if (probe.Path.Any(selector => selector.Contains(" >>> ", StringComparison.Ordinal)))
            {
                return [];
            }

            var matches = await ObservedFrame
                .WithAsync<IReadOnlyList<SemanticNode>>(
                    Page,
                    Refs,
                    _seams.FrameUrl,
                    Site,
                    probe.Id,
                    probe.Selectors,
                    budget,
                    async (target, frames) =>
                    {
                        var hidden = false;
                        var unrendered = false;
                        foreach (var frame in frames)
                        {
                            var shown = await budget
                                .WithinAsync(frame.QuerySelectorAsync(ShownSelector.Selector))
                                .ConfigureAwait(false);
                            hidden |= shown is null;
                            if (shown is null && !unrendered)
                            {
                                unrendered = await budget
                                    .WithinAsync(
                                        PageWorld.ElementEvaluateAsync<bool>(frame, PageScript.IsUnrenderedFrame)
                                    )
                                    .ConfigureAwait(false);
                            }
                        }

                        var geometry = await FrameGeometryAsync(frames, hidden, budget).ConfigureAwait(false);
                        var scope = new ObservedScope(target, geometry with { Unrendered = unrendered });
                        var found = await LocateNowAsync(probe.Source, budget, cancellationToken, scope)
                            .ConfigureAwait(false);
                        return [.. found.Select(node => node with { FramePath = probe.Path })];
                    }
                )
                .ConfigureAwait(false);
            return matches ?? [];
        }

        /// <summary>What a probe reads inside: the observed element, and the frame it sits in, measured through the frame elements pinned for the probe.</summary>
        private sealed record ObservedScope(IElementHandle Target, FrameScope Frame);

        /// <summary>Refuses a <c>selector</c> that captures with <c>*</c>, wherever the expression holds one.</summary>
        private static void RefuseCaptures(LocatorExpression expression)
        {
            if (expression.Kind == "custom" && WebLocators.WebNode(expression) is ("selector", var selector))
            {
                WebLocators.RefuseCapture(selector);
            }

            foreach (
                var inner in new[]
                {
                    expression.Parent,
                    expression.Source,
                    expression.Left,
                    expression.Right,
                    expression.Has,
                    expression.HasNot,
                }
            )
            {
                if (inner is not null)
                {
                    RefuseCaptures(inner);
                }
            }
        }

        /// <summary>
        /// Checks that every frame selector along <paramref name="frames"/> matches exactly one element, each counted inside the frame
        /// before it (upstream's <c>frameOf</c>; a frame-scoped count is 0 until that frame's document has loaded, which is what makes
        /// <c>FRAME_NOT_FOUND</c> worth retrying). A selector that matches one element that is not an <c>iframe</c> or a frameset's
        /// <c>frame</c> fails at once with <c>INVALID_LOCATOR</c> (e2e-inc/e2e#3683). It returns whether a frame along the chain is hidden: a frame element's own hidden state,
        /// read in the document around it, so a cross-origin frame reads too. Every node in a hidden frame is hidden, and so are the frames
        /// under it. Also returns the innermost frame's content box in the top-level viewport, where its document's viewport starts (null for
        /// a frame with no box); <see cref="FrameScope.InFrame"/> is false for an expression in the main document.
        /// </summary>
        private async Task<FrameScope> FrameOfAsync(IReadOnlyList<string> frames, OperationBudget budget)
        {
            ILocator? element = null;
            IFrameLocator? scope = null;
            var hidden = false;
            var unrendered = false;
            var frameElements = new List<ILocator>();
            var parentFrame = Page.MainFrame;
            foreach (var selector in frames)
            {
                element = scope is null ? Page.Locator(selector) : scope.Locator(selector);
                var count = await budget.WithinAsync(element.CountAsync()).ConfigureAwait(false);
                if (count == 0)
                {
                    throw NoFrame(selector);
                }

                if (count > 1)
                {
                    throw new EngineException(
                        EngineErrorCodes.FrameAmbiguous,
                        $"{count} frames match {selector}",
                        retryable: false
                    );
                }

                // A selector counts one element; only an iframe or a frameset's frame is a frame boundary. Read without waiting for the element: an iframe that went since the count is no frame, not an element to wait for.
                var owners = await budget
                    .WithinAsync(PageWorld.QueryHandlesAsync(element, parentFrame))
                    .ConfigureAwait(false);
                bool isFrame;
                try
                {
                    if (owners.Count == 0)
                    {
                        throw NoFrame(selector);
                    }

                    try
                    {
                        isFrame = await budget
                            .WithinAsync(PageWorld.ElementEvaluateAsync<bool>(owners[0], PageScript.IsFrameElement))
                            .ConfigureAwait(false);
                    }
                    catch (EngineException ex) when (ex.Code == EngineErrorCodes.NodeStale)
                    {
                        throw NoFrame(selector);
                    }
                    if (isFrame)
                    {
                        parentFrame = await budget.WithinAsync(owners[0].ContentFrameAsync()).ConfigureAwait(false)
                            ?? parentFrame;
                        if (!hidden)
                        {
                            hidden =
                                await budget
                                    .WithinAsync(element.Locator(ShownSelector.Selector).CountAsync())
                                    .ConfigureAwait(false) == 0;
                        }

                        // A frame that is not shown may still render, as one with no size does: a role query reads into it.
                        if (hidden && !unrendered)
                        {
                            unrendered = await budget
                                .WithinAsync(
                                    PageWorld.ElementEvaluateAsync<bool>(owners[0], PageScript.IsUnrenderedFrame)
                                )
                                .ConfigureAwait(false);
                        }
                    }
                }
                finally
                {
                    foreach (var owner in owners)
                    {
                        WebSupport.DisposeQuietly(owner);
                    }
                }

                if (!isFrame)
                {
                    throw new TestException(
                        "INVALID_LOCATOR",
                        $"the frame selector {selector} matches an element that is not an <iframe>"
                    );
                }

                frameElements.Add(element);
                scope = scope is null ? Page.FrameLocator(selector) : scope.FrameLocator(selector);
            }

            if (element is null)
            {
                return new FrameScope(
                    Hidden: false,
                    InFrame: false,
                    Content: null,
                    Bounds: null,
                    Frame: Page.MainFrame
                );
            }

            // Read every frame element in the chain, as upstream's frameOf does: a frame with no box shows nothing of the frames inside it.
            var handles = new List<IElementHandle>();
            try
            {
                var currentFrame = Page.MainFrame;
                foreach (var frameElement in frameElements)
                {
                    var elementHandles = await budget
                        .WithinAsync(PageWorld.QueryHandlesAsync(frameElement, currentFrame))
                        .ConfigureAwait(false);
                    if (elementHandles.Count != 1)
                    {
                        foreach (var extra in elementHandles)
                        {
                            WebSupport.DisposeQuietly(extra);
                        }

                        return new FrameScope(hidden, InFrame: true, Content: null, Bounds: null)
                        {
                            Unrendered = unrendered,
                        };
                    }

                    handles.Add(elementHandles[0]);
                    currentFrame = await budget.WithinAsync(elementHandles[0].ContentFrameAsync()).ConfigureAwait(false)
                        ?? currentFrame;
                }

                var geometry = await FrameGeometryAsync(handles, hidden, budget).ConfigureAwait(false);
                return geometry with { Unrendered = unrendered };
            }
            finally
            {
                foreach (var handle in handles)
                {
                    WebSupport.DisposeQuietly(handle);
                }
            }
        }

        /// <summary>
        /// What <see cref="FrameTransform.ReadFrame"/> reads of an iframe element. Chromium also draws a frame upright through a transform
        /// that is more than a move and a scale (a 3D one, a perspective): such a frame is scaled by its drawn size over its laid-out size
        /// (upstream's <c>frameGeometry</c> in <c>chromium/page.ts</c>).
        /// </summary>
        private async Task<FrameRead> ReadFrameElementAsync(IElementHandle element, OperationBudget budget)
        {
            var read = await budget
                .WithinAsync(PageWorld.ElementEvaluateAsync<FrameRead>(element, FrameTransform.ReadFrame))
                .ConfigureAwait(false);
            if (
                read.Scale is not null
                || read.Box is null
                || Page.Context.Browser?.BrowserType.Name != "chromium"
                || !await FrameUpright.IsDrawnUprightAsync(Page, element, budget).ConfigureAwait(false)
            )
            {
                return read;
            }

            read.Scale = new FrameScale
            {
                X = FrameTransform.DrawnRatio(read.Box.Width, read.Width),
                Y = FrameTransform.DrawnRatio(read.Box.Height, read.Height),
            };
            return read;
        }

        /// <summary>
        /// Where the innermost of the iframe elements in <paramref name="frames"/> (outermost first) draws its document in the top-level
        /// viewport, through the transform each of them has. Each frame is read in the document around it; the origin and scale of
        /// the frames before it carry its box into the top-level viewport, and the clip is the part of every frame's content box showing.
        /// A frame with no box, or one a transform does more to than move and scale, shows nothing of its document. Upstream's <c>frameGeometry</c>.
        /// </summary>
        private async Task<FrameScope> FrameGeometryAsync(
            IReadOnlyList<IElementHandle> frames,
            bool hidden,
            OperationBudget budget
        )
        {
            IFrame? inner = Page.MainFrame;
            if (frames.Count > 0)
            {
                try
                {
                    inner = await frames[^1].ContentFrameAsync().ConfigureAwait(false);
                }
                catch (PlaywrightException)
                {
                    inner = null;
                }
            }
            var scale = new FrameScale();
            var origin = new FrameRect();
            WebRect? bounds = null;
            WebRect? content = null;
            var first = true;
            var clipped = false;
            foreach (var handle in frames)
            {
                var read = await ReadFrameElementAsync(handle, budget).ConfigureAwait(false);
                if (read.Box is null || read.Scale is null)
                {
                    return new FrameScope(hidden, InFrame: true, Content: null, Bounds: null, Frame: inner);
                }

                var border = new FrameRect
                {
                    X = origin.X + (read.Box.X * scale.X),
                    Y = origin.Y + (read.Box.Y * scale.Y),
                    Width = read.Box.Width * scale.X,
                    Height = read.Box.Height * scale.Y,
                };
                scale = new FrameScale { X = scale.X * read.Scale.X, Y = scale.Y * read.Scale.Y };
                var inset = FrameTransform.ScaleRect(read.Inset, scale);
                origin = new FrameRect { X = border.X + inset.X, Y = border.Y + inset.Y };
                content = new WebRect
                {
                    X = border.X + inset.X,
                    Y = border.Y + inset.Y,
                    Width = inset.Width,
                    Height = inset.Height,
                };
                if (!clipped)
                {
                    bounds = first ? content : IntersectRect(bounds!, content);
                    clipped = bounds is null;
                }

                first = false;
            }

            return content is null
                ? new FrameScope(hidden, InFrame: true, Content: null, Bounds: null, Frame: inner)
                : new FrameScope(hidden, InFrame: true, content, bounds, scale, inner);
        }

        /// <summary>What <see cref="FrameOfAsync"/> found: whether a frame on the way is hidden, and the content box of the innermost one (null for a frame with no box), with <see cref="Bounds"/> the part of every frame's content box showing, where a located node's box is clipped.</summary>
        private sealed record FrameScope(
            bool Hidden,
            bool InFrame,
            WebRect? Content,
            WebRect? Bounds,
            FrameScale? Scale = null,
            IFrame? Frame = null
        )
        {
            /// <summary>A frame on the way renders nothing (upstream's <c>frameHidden</c>), so a role query matches nothing in it.</summary>
            public bool Unrendered { get; init; }
        }

        /// <summary>Intersects two rects, keeping the part inside both; null when they share no area.</summary>
        private static WebRect? IntersectRect(WebRect a, WebRect b)
        {
            var x = Math.Max(a.X, b.X);
            var y = Math.Max(a.Y, b.Y);
            var width = Math.Min(a.X + a.Width, b.X + b.Width) - x;
            var height = Math.Min(a.Y + a.Height, b.Y + b.Height) - y;
            return width > 0 && height > 0
                ? new WebRect
                {
                    X = x,
                    Y = y,
                    Width = width,
                    Height = height,
                }
                : null;
        }

        private static EngineException NoFrame(string selector) =>
            new(EngineErrorCodes.FrameNotFound, $"no frame matches {selector}", retryable: true);

        public bool MeasuresViewport => true;

        /// <summary>
        /// Measures how much of a located or observed element is inside the viewport with the page's <c>IntersectionObserver</c>, the check
        /// Playwright's <c>toBeInViewport</c> makes, so scrolling, overflow ancestors and frames clip it. An element with no box, or an empty
        /// one, is outside. It runs in the page's own world, so an app that replaces <c>IntersectionObserver</c>
        /// changes what it reads; Chromium measures in an isolated world when that world gets no answer (see <see cref="ViewportMeasure"/>).
        /// Upstream's <c>viewportIntersection</c>.
        /// </summary>
        public Task<ViewportIntersection> ViewportIntersectionAsync(
            SemanticNode node,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => ViewportIntersectionOnTabAsync(node, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task<ViewportIntersection> ViewportIntersectionOnTabAsync(
            SemanticNode node,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(context);
            return GuardAsync("measure viewport intersection", cancellationToken, () => ReadingTabAsync(
                    async () =>
                    {
                        var budget = Budget("viewportintersection", cancellationToken, context.Timeout);
                        var lookup = Refs.LookupPinnedAsync(node.Ref.Id);
                        ActionTarget target;
                        IDisposable pin;
                        try
                        {
                            (target, pin) = await budget.WithinAsync(lookup).ConfigureAwait(false);
                        }
                        catch
                        {
                            // A lookup the deadline or a cancel abandoned still pins its list when it settles.
                            WebSupport.DisposePinWhenSettled(lookup);
                            throw;
                        }

                        using (pin)
                        {
                            IElementHandle? element = null;
                            var owned = false;
                            try
                            {
                                if (target is ElementTarget held)
                                {
                                    element = held.Element;
                                }
                                else
                                {
                                    // A strict locator that matches anything but one element no longer names the node it located.
                                    var located = (LocatorTarget)target;
                                    var handles = await budget
                                        .WithinAsync(
                                            PageWorld.QueryHandlesAsync(
                                                located.Locator,
                                                located.Frame ?? Page.MainFrame
                                            )
                                        )
                                        .ConfigureAwait(false);
                                    if (handles.Count != 1)
                                    {
                                        foreach (var handle in handles)
                                        {
                                            WebSupport.DisposeQuietly(handle);
                                        }

                                        throw new EngineException(
                                            EngineErrorCodes.NodeStale,
                                            $"node reference {node.Ref.Id} no longer matches one element",
                                            retryable: true
                                        );
                                    }

                                    element = handles[0];
                                    owned = true;
                                }

                                cancellationToken.ThrowIfCancellationRequested();
                                var measured = await ViewportMeasure
                                    .MeasureViewportIntersectionAsync(Page, element, budget)
                                    .ConfigureAwait(false);
                                if (measured.ValueKind == JsonValueKind.String)
                                {
                                    throw measured.GetString() == "detached"
                                        ? new EngineException(
                                            EngineErrorCodes.NodeStale,
                                            "node is detached; locate it again",
                                            retryable: true
                                        )
                                        : new EngineException(
                                            EngineErrorCodes.UnsupportedCapability,
                                            "the browser has no IntersectionObserver to measure the viewport with",
                                            retryable: false
                                        );
                                }

                                return new ViewportIntersection(
                                    measured.GetProperty("intersects").GetBoolean(),
                                    measured.GetProperty("ratio").GetDouble()
                                );
                            }
                            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                            {
                                throw WebErrors.NavigationStaleOr(ex, "measure viewport intersection");
                            }
                            finally
                            {
                                if (owned && element is not null)
                                {
                                    WebSupport.DisposeQuietly(element);
                                }
                            }
                        }
                    },
                    cancellationToken
                ));
        }

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            PerformAsync(node, action, OperationContext.Test, cancellationToken);

        /// <summary>
        /// <see cref="PerformAsync(SemanticNode, LocatorAction, CancellationToken)"/> within <paramref name="context"/>'s timeout, the Playwright
        /// <c>timeout</c> of the action (upstream's <c>operation.timeoutMs</c> in <c>actions.ts</c>); the action timeout when it carries none.
        /// </summary>
        public Task PerformAsync(
            SemanticNode node,
            LocatorAction action,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => PerformOnTabAsync(node, action, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        [SlopwatchSuppress("SW003", "Input that closed its own tab succeeded, as upstream catches and ignores")]
        private Task PerformOnTabAsync(
            SemanticNode node,
            LocatorAction action,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ActedAsync(cancellationToken, () => GuardAsync("perform", cancellationToken, async () =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    ArgumentNullException.ThrowIfNull(node);
                    ArgumentNullException.ThrowIfNull(action);
                    ThrowIfCrashed(Page);

                    // An action on a node needs no observation after a recovery, as upstream's: a ref from before it is retired, and one a locate
                    // stored after it names an element of the page now.
                    var budget = Budget(action.GetType().Name.ToLowerInvariant(), cancellationToken, context.Timeout);
                    var character = action is LocatorAction.Press typed
                        ? CharacterPressing.RequireCharacterPress(typed.Key, _options.BrowserName)
                        : null;
                    budget.HoldInput();
                    await RequireNoNewTwinAsync(node.Ref, budget).ConfigureAwait(false);
                    if (action is LocatorAction.ScrollTo scrollTo)
                    {
                        await ScrollNodeToAsync(node, scrollTo, budget).ConfigureAwait(false);
                        return;
                    }

                    var (element, pin, locator) = await FindElementAsync(node.Ref, action, budget)
                        .ConfigureAwait(false);

                    // The lists behind both nodes stay alive until the action ends, whatever observation publishes meanwhile.
                    using var keepElement = pin;
                    var shown = Page;
                    try
                    {
                        if (action is LocatorAction.DragTo drag)
                        {
                            // The drop target is a node of the same observation, found like the source. As upstream's locator drag resolves its
                            // target after the press, the twin check of a located target runs after it, in DragAsync.
                            var (drop, dropPin, dropLocator) = await FindElementAsync(drag.Target, action, budget)
                                .ConfigureAwait(false);
                            using var keepDrop = dropPin;
                            using var shownSource = await ElementInShownFrameAsync(
                                    element,
                                    locator,
                                    "the element cannot take the action",
                                    budget
                                )
                                .ConfigureAwait(false);
                            element = shownSource?.Element ?? element;
                            budget.Send();
                            if (_options.Touchscreen == true)
                            {
                                await UnlessCrashedAsync(
                                        shown,
                                        budget.WithinAsync(
                                            WebTouch.DragToNodeAsync(
                                                Page,
                                                element,
                                                drop,
                                                () => RequireNoNewTwinAsync(drag.Target, budget),
                                                budget,
                                                () => _dialogs.HasOpenDialog
                                            )
                                        ),
                                        "dragto"
                                    )
                                    .ConfigureAwait(false);
                                return;
                            }

                            await UnlessCrashedAsync(
                                    shown,
                                    budget.WithinAsync(
                                        DragAsync(
                                            element,
                                            drop,
                                            locator is null ? null : dropLocator,
                                            drag.Target,
                                            budget
                                        )
                                    ),
                                    "dragto"
                                )
                                .ConfigureAwait(false);
                            return;
                        }

                        // Upstream's FRAME_SHOWN_ACTIONS (dragTo waits above): these wait until every frame around the element is visible.
                        using var shownElement = action switch
                        {
                            // A check follows the control the locator matches once the frame shows (upstream's `elementInShownFrame`).
                            LocatorAction.Check => await ElementInShownFrameAsync(
                                    element,
                                    locator,
                                    "check",
                                    budget,
                                    sameMatch: false
                                )
                                .ConfigureAwait(false),
                            LocatorAction.Uncheck => await ElementInShownFrameAsync(
                                    element,
                                    locator,
                                    "uncheck",
                                    budget,
                                    sameMatch: false
                                )
                                .ConfigureAwait(false),
                            LocatorAction.Tap
                            or LocatorAction.DoubleTap
                            or LocatorAction.SecondaryTap
                            or LocatorAction.MultiTap
                            or LocatorAction.LongPress
                            or LocatorAction.Hover => await ElementInShownFrameAsync(
                                    element,
                                    locator,
                                    "the element cannot take the action",
                                    budget
                                )
                                .ConfigureAwait(false),
                            _ => null,
                        };
                        element = shownElement?.Element ?? element;
                        if (!SendsByTouch(action))
                        {
                            budget.Send();
                        }

                        await UnlessCrashedAsync(
                                shown,
                                budget.WithinAsync(
                                    character is null
                                        ? DispatchAsync(element, action, budget)
                                        : CharacterPressing.PressCharacterOnAsync(
                                            new ElementTarget(element),
                                            shown,
                                            character,
                                            budget,
                                            Checkpoint(budget, cancellationToken)
                                        )
                                ),
                                action.GetType().Name.ToLowerInvariant()
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex)
                        when (action is not (LocatorAction.Check or LocatorAction.Uncheck)
                            && WebErrors.IsPlaywright(ex)
                            && WebErrors.DispatchedInput(ex)
                            && TabClosed(shown)
                        )
                    {
                        // The input went out and its own tab closed: closing was what it did.
                    }
                    catch (Exception ex) when (Crashed(shown) && WebErrors.IsPlaywright(ex))
                    {
                        // A click's call log tells whether it got to send its input; any other action may have.
                        throw action
                            is LocatorAction.Tap
                                or LocatorAction.DoubleTap
                                or LocatorAction.SecondaryTap
                                or LocatorAction.Hover
                                or LocatorAction.Check
                                or LocatorAction.Uncheck
                        && !WebErrors.DispatchedInput(ex)
                            ? WebErrors.PageCrashed()
                            : WebErrors.PageCrashedWhileSent(action.GetType().Name.ToLowerInvariant(), ex);
                    }
                    catch (Exception ex)
                        when (WebErrors.IsPlaywright(ex)
                            || ex is EngineException { Code: EngineErrorCodes.OperationTimeout }
                        )
                    {
                        throw WebErrors.ClassifyAction(ex, action, Page.Frames.Count > 1, sent: budget.Sent);
                    }

                    if (Crashed(shown))
                    {
                        throw WebErrors.PageCrashedWhileSent(action.GetType().Name.ToLowerInvariant());
                    }
                }));

        /// <summary>
        /// <see cref="LocatorAction.ScrollTo"/> on a located or observed node, through its locator or element as upstream's
        /// <c>dispatchLocatorAction</c> hands <c>scrollToEdge</c> the target. It bounds its own page calls, so its failure names why the budget ran
        /// out rather than that it did.
        /// </summary>
        private async Task ScrollNodeToAsync(SemanticNode node, LocatorAction.ScrollTo action, OperationBudget budget)
        {
            var lookup = Refs.LookupPinnedAsync(node.Ref.Id);
            try
            {
                var (target, pin) = await budget.WithinAsync(lookup).ConfigureAwait(false);
                using var keep = pin;
                await WebScrollTo.ScrollToEdgeAsync(Page, target, action.Edge, budget).ConfigureAwait(false);
            }
            catch (Exception ex)
                when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.OperationTimeout })
            {
                // A lookup the deadline abandoned still pins its list when it settles.
                WebSupport.DisposePinWhenSettled(lookup);
                throw WebErrors.ClassifyAction(ex, action, Page.Frames.Count > 1, sent: budget.Sent);
            }
        }

        /// <summary>
        /// The page's element for a located or observed node, or <c>NODE_STALE</c> when the page no longer has it. The list that made an
        /// observed one owns the handle: it stays valid until the next observation replaces the generation. A located node's locator is
        /// resolved now (upstream's <c>dispatchLocatorAction</c> acts through it), and its handle is released with the pin.
        /// </summary>
        private async Task<(IElementHandle Element, IDisposable Pin, ILocator? Locator)> FindElementAsync(
            NodeRef node,
            LocatorAction action,
            OperationBudget budget
        )
        {
            var lookup = Refs.LookupPinnedAsync(node.Id);
            try
            {
                var (target, pin) = await budget.WithinAsync(lookup).ConfigureAwait(false);
                if (target is LocatorTarget located)
                {
                    var resolving = PageWorld.LocatorElementHandleAsync(
                        located.Locator,
                        located.Frame ?? Page.MainFrame,
                        budget.PlaywrightTimeout
                    );
                    try
                    {
                        var handle = await budget.WithinAsync(resolving).ConfigureAwait(false);
                        return (handle, new HandlePin(handle), located.Locator);
                    }
                    catch (Exception ex)
                        when (WebErrors.IsPlaywright(ex)
                            || ex is EngineException { Code: EngineErrorCodes.OperationTimeout }
                        )
                    {
                        WebSupport.DisposeWhenSettled(resolving);
                        throw WebErrors.ClassifyAction(ex, action, Page.Frames.Count > 1, sent: budget.Sent);
                    }
                    catch
                    {
                        WebSupport.DisposeWhenSettled(resolving);
                        throw;
                    }
                }

                return (((ElementTarget)target).Element, pin, null);
            }
            catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout)
            {
                // A lookup the deadline abandoned still pins its list when it settles.
                WebSupport.DisposePinWhenSettled(lookup);

                // As upstream, the deadline cutting off any part of an action is the action's cut-off.
                throw WebErrors.ClassifyAction(ex, action, Page.Frames.Count > 1, sent: budget.Sent);
            }
            catch
            {
                WebSupport.DisposePinWhenSettled(lookup);
                throw;
            }
        }

        /// <summary>
        /// The element an action acts on once every frame around it is visible, so a control its app sets up before it shows the frame is read
        /// after that (upstream's <c>elementInShownFrame</c> and <c>waitFrameShown</c>). A located node in a child frame is resolved again once its frame shows,
        /// so the action follows the control the locator matches then. With <paramref name="sameMatch"/>, a locator that picks another element
        /// by then is a retryable <c>NODE_STALE</c> (upstream's <c>verifyUnique</c> inside <c>waitFrameShown</c>). Null when
        /// <paramref name="element"/> itself is the one to act on.
        /// </summary>
        private static async Task<ShownElement?> ElementInShownFrameAsync(
            IElementHandle element,
            ILocator? locator,
            string verb,
            OperationBudget budget,
            bool sameMatch = true
        )
        {
            var frame = await budget.WithinAsync(PageWorld.OwnerFrameAsync(element)).ConfigureAwait(false);
            if (frame?.ParentFrame is null)
            {
                return null;
            }

            async Task<IElementHandle?> InShownFrameAsync()
            {
                var resolved = locator is null
                    ? element
                    : await PageWorld
                        .LocatorElementHandleAsync(locator, frame, budget.PlaywrightTimeout)
                        .ConfigureAwait(false);
                var shown = false;
                try
                {
                    shown = await FrameShownAsync(resolved).ConfigureAwait(false);
                }
                finally
                {
                    if (!shown && locator is not null)
                    {
                        WebSupport.DisposeQuietly(resolved);
                    }
                }

                return shown ? resolved : null;
            }

            while (true)
            {
                var found = await ShownWithinAsync().ConfigureAwait(false);
                if (found is not null && locator is not null)
                {
                    // Resolved once more, as the frame may have shown between the resolution and the read of its visibility.
                    WebSupport.DisposeQuietly(found);
                    found = await ShownWithinAsync().ConfigureAwait(false);
                }

                if (found is not null)
                {
                    if (locator is null)
                    {
                        return null;
                    }

                    var shownElement = new ShownElement(found);
                    try
                    {
                        if (sameMatch)
                        {
                            await budget.WithinAsync(RequireSameMatchAsync(found)).ConfigureAwait(false);
                        }
                    }
                    catch
                    {
                        shownElement.Dispose();
                        throw;
                    }

                    return shownElement;
                }

                var left = budget.PollWindowLeft;
                if (left <= TimeSpan.Zero)
                {
                    throw new EngineException(
                        EngineErrorCodes.NotActionable,
                        verb + ": the frame it is in is not visible",
                        retryable: false
                    );
                }

                var wait = TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds));
                await budget.DelayAsync(wait < CheckPollInterval ? wait : CheckPollInterval).ConfigureAwait(false);
            }

            // A wait the deadline or a cancel cuts off still releases the handle the resolution later returns.
            async Task<IElementHandle?> ShownWithinAsync()
            {
                var resolving = InShownFrameAsync();
                try
                {
                    return await budget.WithinAsync(resolving).ConfigureAwait(false);
                }
                catch
                {
                    if (locator is not null)
                    {
                        _ = resolving.ContinueWith(
                            static done =>
                            {
                                if (done.IsCompletedSuccessfully && done.Result is { } late)
                                {
                                    WebSupport.DisposeQuietly(late);
                                }
                                else
                                {
                                    _ = done.Exception;
                                }
                            },
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        );
                    }

                    throw;
                }
            }

            async Task RequireSameMatchAsync(IElementHandle found)
            {
                var same =
                    await PageWorld.OwnerFrameAsync(found).ConfigureAwait(false) == frame
                    && await PageWorld.SameElementsAsync([found], [element]).ConfigureAwait(false);
                if (!same)
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        verb + ": the locator matches another element now",
                        retryable: true
                    );
                }
            }
        }

        /// <summary>Whether every frame element around <paramref name="element"/> is visible (upstream's <c>frameShown</c>).</summary>
        private static async Task<bool> FrameShownAsync(IElementHandle element)
        {
            var frame = await PageWorld.OwnerFrameAsync(element).ConfigureAwait(false);
            while (frame?.ParentFrame is not null)
            {
                var owner = await frame.FrameElementAsync().ConfigureAwait(false);
                try
                {
                    if (!await owner.IsVisibleAsync().ConfigureAwait(false))
                    {
                        return false;
                    }
                }
                finally
                {
                    WebSupport.DisposeQuietly(owner);
                }

                frame = frame.ParentFrame;
            }

            return true;
        }

        /// <summary>An element <see cref="ElementInShownFrameAsync"/> resolved again, released when the action ends.</summary>
        private sealed class ShownElement(IElementHandle element) : IDisposable
        {
            public IElementHandle Element { get; } = element;

            public void Dispose() => WebSupport.DisposeQuietly(Element);
        }

        /// <summary>Releases the element handle a located node's locator resolved to, when the action that used it ends. .NET-only: upstream's locator actions hold no handle.</summary>
        private sealed class HandlePin(IElementHandle handle) : IDisposable
        {
            public void Dispose() => WebSupport.DisposeQuietly(handle);
        }

        /// <summary>
        /// A pointer drag between two elements (upstream's <c>dragTo</c>): move onto the source, press, move to the target, release. A located
        /// target is found again through <paramref name="targetLocator"/> after the press, so an app that renders it again as the drag starts
        /// still takes the drop.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A release after a failed drag is best effort: the drag's own failure stays the error"
        )]
        private async Task DragAsync(
            IElementHandle source,
            IElementHandle target,
            ILocator? targetLocator,
            NodeRef dropNode,
            OperationBudget budget
        )
        {
            var from = await WebTouch
                .ActionableTargetAsync(Page, source, budget, enabled: false, scroll: true, () => _dialogs.HasOpenDialog)
                .ConfigureAwait(false);
            await Page.Mouse.MoveAsync((float)from.Point.X, (float)from.Point.Y).ConfigureAwait(false);
            if (await budget.WithinAsync(target.IsVisibleAsync()).ConfigureAwait(false))
            {
                // Upstream's dragTo brings a shown target into view before the press, then finds the source again where the scroll left it.
                await WebTouch
                    .DropTargetAsync(
                        Page,
                        target,
                        () => Task.CompletedTask,
                        budget,
                        scroll: true,
                        pressed: false,
                        () => _dialogs.HasOpenDialog
                    )
                    .ConfigureAwait(false);
                from = await WebTouch
                    .ActionableTargetAsync(Page, source, budget, enabled: false, scroll: true, () =>
                        _dialogs.HasOpenDialog
                    )
                    .ConfigureAwait(false);
                await Page.Mouse.MoveAsync((float)from.Point.X, (float)from.Point.Y).ConfigureAwait(false);
            }

            var sourceBox = (await DragTargetPreviewAsync(source, budget).ConfigureAwait(false))?.Box;
            var dragFrames = new List<IFrame>();
            if (PageWorld.IsChromium(Page))
            {
                var sourceFrame = await PageWorld.OwnerFrameAsync(source).ConfigureAwait(false) ?? Page.MainFrame;
                dragFrames = await WatchDragAsync(Page, [sourceFrame]).ConfigureAwait(false);
            }

            var pressed = false;
            Point? released = null;
            try
            {
                await PressInputs.Of(Page).SendPressInputAsync(1, () => Page.Mouse.DownAsync()).ConfigureAwait(false);
                pressed = true;
                // Upstream's dragTo checks whether an HTML5 drag starts before it moves to the target. A pointer drag ends at the target
                // point found before the first move, so a target that move shifts (a column resize) is still dropped on; an HTML5 drag
                // finds a moved or covered drop zone again.
                var htmlDrag = true;
                try
                {
                    htmlDrag = await PageWorld
                        .ElementEvaluateAsync<bool>(
                            source,
                            PageScript.StartsHtmlDrag,
                            new Dictionary<string, object?>
                            {
                                ["x"] = from.Local.X,
                                ["y"] = from.Local.Y,
                                ["closedRootsKey"] = DocumentScripts.ClosedShadowRootsKey,
                            }
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.NodeStale }) { }

                if (!htmlDrag)
                {
                    // Where the target is before it is scrolled to, which picks the drag's first move below.
                    var before = await DropTargetBeforeScrollAsync(target, null, budget).ConfigureAwait(false);
                    var drop = await WebTouch
                        .DropTargetAsync(
                            Page,
                            target,
                            () => RequireNoNewTwinAsync(dropNode, budget),
                            budget,
                            scroll: true,
                            pressed: true,
                            () => _dialogs.HasOpenDialog
                        )
                        .ConfigureAwait(false);

                    // Two moves, as upstream's pointerDrag: a page that reads the drag's direction from its first move (an axis lock) reads
                    // it first, then drops on the second.
                    var first = await FirstDragMoveAsync(from, drop, target, before, sourceBox, budget)
                        .ConfigureAwait(false);

                    if (first is { } start)
                    {
                        await Page.Mouse.MoveAsync((float)start.X, (float)start.Y).ConfigureAwait(false);
                    }

                    if (first != drop.Point)
                    {
                        await Page.Mouse.MoveAsync((float)drop.Point.X, (float)drop.Point.Y).ConfigureAwait(false);
                    }
                }
                else
                {
                    // Upstream's locator drag resolves the drop locator after the press: a second match then is a strict mode violation the
                    // input has already gone out for, so possibly committed (retryable: false), not stale.
                    try
                    {
                        await RequireNoNewTwinAsync(dropNode, budget).ConfigureAwait(false);
                    }
                    catch (EngineException ex) when (ex.Code == EngineErrorCodes.NodeStale)
                    {
                        throw new EngineException(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            "dragTo matched more than one element after its input was dispatched: " + ex.Message,
                            retryable: false,
                            ex
                        );
                    }

                    try
                    {
                        // As upstream's dragTo does: find the drop point to hundredths, start the drag inside the source, then find the drop
                        // point again, because the drag's first move can shift or cover the target. Playwright's hover is not used: its hit
                        // check truncates the point to whole pixels, misses a target narrower than a pixel, and loses the drag.
                        // Upstream's scrolled branch: a target out of view is scrolled to only after a short move has started the drag, or the
                        // scroll would carry the source away from the pressed pointer.
                        var shown = await DropTargetBeforeScrollAsync(target, targetLocator, budget)
                            .ConfigureAwait(false);
                        if (!shown.InView)
                        {
                            var step = StepStart(
                                from.Point,
                                shown.Center is { } center
                                    ? new Point(center.X - from.Point.X, center.Y - from.Point.Y)
                                    : null,
                                Page.ViewportSize
                            );
                            await Page.Mouse.MoveAsync((float)step.X, (float)step.Y).ConfigureAwait(false);
                        }

                        using var before = await TargetAsync().ConfigureAwait(false);
                        var start = await FirstDragMoveAsync(
                                from,
                                before.Found,
                                before.Element,
                                shown,
                                sourceBox,
                                budget
                            )
                            .ConfigureAwait(false);
                        if (start is not null)
                        {
                            await Page
                                .Mouse.MoveAsync((float)start.Value.X, (float)start.Value.Y)
                                .ConfigureAwait(false);
                        }

                        var drop = await WebTouch
                            .ConfirmAsync(Page, before.Element, before.Found, before.Box, budget)
                            .ConfigureAwait(false);
                        if (drop is null)
                        {
                            using var again = await TargetAsync().ConfigureAwait(false);
                            drop = again.Found.Point;
                        }

                        await Page.Mouse.MoveAsync((float)drop.Value.X, (float)drop.Value.Y).ConfigureAwait(false);
                        released = drop;
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex) && !Page.IsClosed)
                    {
                        // The press went out, so a retry could drag twice (upstream's one `dragTo` call reports it so).
                        throw new EngineException(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            "dragTo failed after its input was dispatched: " + ex.Message,
                            retryable: false,
                            ex
                        );
                    }
                }
            }
            catch
            {
                // The release is best effort once the drag has failed: its own failure must not replace the error that tells the caller
                // the press went out.
                if (pressed)
                {
                    try
                    {
                        await CancelPressAsync(Page, dragFrames).ConfigureAwait(false);
                    }
                    catch (Exception releaseFailure) when (WebErrors.IsPlaywright(releaseFailure)) { }
                }

                throw;
            }
            finally
            {
                await StopDragWatchAsync(dragFrames).ConfigureAwait(false);
            }

            await PressInputs.Of(Page).SendPressInputAsync(1, () => Page.Mouse.UpAsync()).ConfigureAwait(false);
            if (released is { } at)
            {
                // Upstream moves once more after an HTML5 drop: the browser sends no mouse move of its own, so what re-rendered under the
                // pointer would not be hovered. Best effort: the drop is already done.
                try
                {
                    await Page.Mouse.MoveAsync((float)at.X, (float)at.Y).ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex)) { }
            }

            // Upstream's untilMatched: a located target that the app replaces while it is waited on is found again.
            async Task<DropTarget> TargetAsync()
            {
                while (true)
                {
                    var found = targetLocator is null
                        ? null
                        : new ShownElement(
                            await ResolveAgainAsync(targetLocator, target, budget).ConfigureAwait(false)
                        );
                    var element = found?.Element ?? target;
                    try
                    {
                        var drop = await WebTouch
                            .DropTargetAsync(
                                Page,
                                element,
                                () => Task.CompletedTask,
                                budget,
                                scroll: true,
                                pressed: true,
                                () => _dialogs.HasOpenDialog
                            )
                            .ConfigureAwait(false);
                        var box = await WebTouch.BoxAsync(element, budget).ConfigureAwait(false);
                        return new DropTarget(element, drop, box, found);
                    }
                    catch (EngineException ex)
                        when (found is not null
                            && ex.InnerException is EngineException { Code: EngineErrorCodes.NodeStale }
                            && budget.PollWindowLeft > TimeSpan.Zero
                        )
                    {
                        found.Dispose();
                        await budget.DelayAsync(TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
                    }
                    catch
                    {
                        found?.Dispose();
                        throw;
                    }
                }
            }
        }

        /// <summary>
        /// Watches the given frames for a non-cancelled HTML5 drag across a press (upstream's intercepted <c>dragData</c> in
        /// <c>web/src/chromium/cdp/input.ts</c>). Chromium only: Playwright intercepts drags there, where releasing would drop an active drag.
        /// </summary>
        [SlopwatchSuppress("SW003", "A frame that went away learned nothing to watch")]
        private static async Task<List<IFrame>> WatchDragAsync(IPage page, IEnumerable<IFrame> frames)
        {
            var watched = new List<IFrame>();
            if (!PageWorld.IsChromium(page))
            {
                return watched;
            }

            foreach (var frame in frames)
            {
                try
                {
                    await PageWorld
                        .FrameEvaluateAsync<bool>(frame, PageScript.DragWatch, new { op = "watch" })
                        .ConfigureAwait(false);
                    watched.Add(frame);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) || ex is EngineException)
                {
                    // The frame went away before its watch was installed.
                }
            }

            return watched;
        }

        /// <summary>Whether any watched frame is in a non-cancelled HTML5 drag.</summary>
        [SlopwatchSuppress("SW003", "A frame that went away holds no active drag")]
        private static async Task<bool> IsDragActiveAsync(IReadOnlyList<IFrame> frames)
        {
            foreach (var frame in frames)
            {
                try
                {
                    if (
                        await PageWorld
                            .FrameEvaluateAsync<bool>(frame, PageScript.DragWatch, new { op = "active" })
                            .ConfigureAwait(false)
                    )
                    {
                        return true;
                    }
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) || ex is EngineException)
                {
                    // The frame went away; its drag went with it.
                }
            }

            return false;
        }

        /// <summary>Stops the drag watches a press installed, best effort once the action ends.</summary>
        [SlopwatchSuppress("SW003", "A frame that went away has no drag watch left to stop")]
        private static async Task StopDragWatchAsync(IReadOnlyList<IFrame> frames)
        {
            foreach (var frame in frames)
            {
                try
                {
                    await PageWorld
                        .FrameEvaluateAsync<bool>(frame, PageScript.DragWatch, new { op = "stop" })
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) || ex is EngineException)
                {
                    // The frame went away, and its watch with it.
                }
            }
        }

        /// <summary>
        /// Releases a held press whose action failed, best effort: the action's own failure stays the error. Chromium takes
        /// <see cref="CancelPressAsync"/>'s release off the page. Firefox and WebKit have none, and a pointer moved there with the button
        /// down is a drag to the page, so the button comes up where it is, on a layer that takes the click (.NET-only).
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A release after a failed press is best effort: the press's own failure stays the error"
        )]
        private static async Task ReleaseGivenUpPressAsync(IPage page)
        {
            try
            {
                if (PageWorld.IsChromium(page))
                {
                    await CancelPressAsync(page, []).ConfigureAwait(false);
                    return;
                }

                try
                {
                    // A page that cannot be covered (a dialog holds it, or it is busy) is released off the page instead.
                    if (!await CoverForReleaseAsync(page, "cover").ConfigureAwait(false))
                    {
                        await CancelPressAsync(page, []).ConfigureAwait(false);
                        return;
                    }

                    await PressInputs.Of(page).SendPressInputAsync(1, () => page.Mouse.UpAsync()).ConfigureAwait(false);
                }
                finally
                {
                    await CoverForReleaseAsync(page, "uncover").ConfigureAwait(false);
                }
            }
            catch (Exception releaseFailure) when (WebErrors.IsPlaywright(releaseFailure)) { }
        }

        /// <summary>
        /// Runs <see cref="PageScript.ReleaseCover"/> in every frame, each within a bound: the release has no time of the call's left.
        /// Returns whether every frame still there ran it: the press may be in any of them.
        /// </summary>
        [SlopwatchSuppress("SW003", "A frame that went away, or does not answer, needs no cover")]
        private static async Task<bool> CoverForReleaseAsync(IPage page, string op)
        {
            var runs = page.Frames.Select(async frame =>
            {
                try
                {
                    return await PageWorld
                        .FrameEvaluateAsync<bool>(frame, PageScript.ReleaseCover, new { op })
                        .WaitAsync(ReleaseCoverBound)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is TimeoutException or EngineException || WebErrors.IsPlaywright(ex))
                {
                    return frame.IsDetached;
                }
            });
            return (await Task.WhenAll(runs.ToArray()).ConfigureAwait(false)).All(static ran => ran);
        }

        /// <summary>
        /// Releases a press whose action failed after it, as upstream's <c>holding</c> calls <c>mouse.up({ cancel: true })</c>:
        /// an active HTML5 drag is cancelled (Playwright cancels it on Escape and keeps a page without one from seeing the key), and
        /// otherwise the button is released off the page so the pressed source is not clicked. Firefox and WebKit have no CDP release
        /// there, so the pointer of a failed drag moves off the page before the button comes up.
        /// </summary>
        private static async Task CancelPressAsync(IPage page, IReadOnlyList<IFrame> frames)
        {
            if (await IsDragActiveAsync(frames).ConfigureAwait(false))
            {
                await page.Keyboard.PressAsync("Escape").ConfigureAwait(false);
                await PressInputs.Of(page).SendPressInputAsync(1, () => page.Mouse.UpAsync()).ConfigureAwait(false);
                return;
            }

            if (PageWorld.IsChromium(page))
            {
                var session = await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false);
                try
                {
                    await session
                        .SendAsync(
                            "Input.dispatchMouseEvent",
                            new Dictionary<string, object>
                            {
                                ["type"] = "mouseReleased",
                                ["button"] = "left",
                                ["buttons"] = 0,
                                ["x"] = -1,
                                ["y"] = -1,
                                ["clickCount"] = 1,
                                ["modifiers"] = 0,
                            }
                        )
                        .ConfigureAwait(false);
                }
                finally
                {
                    await FrameUpright.DetachQuietlyAsync(session).ConfigureAwait(false);
                }
            }

            // Off the page, then up. On Chromium the browser has released there already, and this lifts the button Playwright still holds.
            try
            {
                await page.Mouse.MoveAsync(-1, -1).ConfigureAwait(false);
            }
            finally
            {
                await PressInputs.Of(page).SendPressInputAsync(1, () => page.Mouse.UpAsync()).ConfigureAwait(false);
            }
        }

        private sealed record DropTarget(
            IElementHandle Element,
            WebTouch.ActionableTarget Found,
            string? Box,
            ShownElement? Held
        ) : IDisposable
        {
            public void Dispose() => Held?.Dispose();
        }

        /// <summary>
        /// The move that starts an HTML5 drag before its target is scrolled to: ten pixels toward the target, the other way at the edge of
        /// the viewport (upstream's <c>stepToward</c> in <c>dragTo</c>).
        /// </summary>
        private static Point StepStart(Point from, Point? unscrolled, PageViewportSizeResult? viewport)
        {
            double StepToward(double origin, double delta, double limit)
            {
                var away = origin >= 10 ? -1 : 1;
                var direction = delta == 0 ? away : Math.Sign(delta);
                var candidate = origin + (direction * 10);
                return candidate >= 0 && candidate < limit ? candidate : origin - (direction * 10);
            }

            var delta = unscrolled ?? new Point(1, 0);
            var point =
                Math.Abs(delta.X) >= Math.Abs(delta.Y)
                    ? new Point(StepToward(from.X, delta.X, viewport?.Width ?? double.MaxValue), from.Y)
                    : new Point(from.X, StepToward(from.Y, delta.Y, viewport?.Height ?? double.MaxValue));
            return new Point(
                Math.Round(point.X, MidpointRounding.AwayFromZero),
                Math.Round(point.Y, MidpointRounding.AwayFromZero)
            );
        }

        /// <summary>Set by Playwright, which fills settable properties.</summary>
        private sealed class DragBox
        {
            public double X { get; set; }

            public double Y { get; set; }

            public double Width { get; set; }

            public double Height { get; set; }
        }

        private sealed class DragPreview
        {
            public DragBox? Box { get; set; }

            public double Ratio { get; set; }
        }

        /// <summary>Upstream's <c>dragTargetPreview</c>, or null when the element cannot be measured: the wait that follows says why.</summary>
        private static async Task<DragPreview?> DragTargetPreviewAsync(IElementHandle element, OperationBudget budget)
        {
            try
            {
                return await budget
                    .WithinAsync(PageWorld.ElementEvaluateAsync<DragPreview>(element, PageScript.DragTargetPreview))
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.NodeStale })
            {
                return null;
            }
        }

        /// <summary>
        /// The element <paramref name="locator"/> matches now, in the frame <paramref name="previous"/> was found in, tracked for the engine
        /// world on Chromium.
        /// </summary>
        private async Task<IElementHandle> ResolveAgainAsync(
            ILocator locator,
            IElementHandle previous,
            OperationBudget budget
        )
        {
            var frame = await PageWorld.OwnerFrameAsync(previous).ConfigureAwait(false) ?? Page.MainFrame;
            return await PageWorld
                .LocatorElementHandleAsync(locator, frame, budget.PlaywrightTimeout)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Whether all of the drop target is in view, and where its centre is, once it shows and before it is scrolled to (upstream waits for
        /// <c>checkVisible</c>, reads <c>dragTargetPreview</c> and hit-tests through its frames). A target that never shows or cannot be
        /// measured counts as in view: the wait for it that follows reports what is wrong with it.
        /// </summary>
        private async Task<(bool InView, Point? Center)> DropTargetBeforeScrollAsync(
            IElementHandle target,
            ILocator? targetLocator,
            OperationBudget budget
        )
        {
            try
            {
                var window = budget.PollWindowLeft;
                var started = Stopwatch.GetTimestamp();
                while (
                    !await budget
                        .WithinAsync(targetLocator?.IsVisibleAsync() ?? target.IsVisibleAsync())
                        .ConfigureAwait(false)
                )
                {
                    if (Stopwatch.GetElapsedTime(started) >= window)
                    {
                        return (true, null);
                    }

                    await budget.WithinAsync(Task.Delay(TimeSpan.FromMilliseconds(16))).ConfigureAwait(false);
                }

                using var found = targetLocator is null
                    ? null
                    : new ShownElement(await ResolveAgainAsync(targetLocator, target, budget).ConfigureAwait(false));
                var element = found?.Element ?? target;
                if (await DragTargetPreviewAsync(element, budget).ConfigureAwait(false) is not { Box: { } box } preview)
                {
                    return (true, null);
                }

                var center = new Point(box.X + (box.Width / 2), box.Y + (box.Height / 2));
                var placed = await WebTouch.FrameOffsetAsync(Page, element, center, budget).ConfigureAwait(false);
                return placed is { } at ? (preview.Ratio >= 1 && at.Hit, at.Point) : (true, null);
            }
            catch (Exception ex)
                when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.NodeStale })
            {
                return (true, null);
            }
        }

        /// <summary>
        /// The first move of a drag (upstream's <c>locator.start</c> in <c>dragTo</c>). A target that was in view is aimed at from inside the
        /// source; one that had to be scrolled to gets both moves inside itself, never one along the axis it lay on before the scroll.
        /// </summary>
        private static async Task<Point?> FirstDragMoveAsync(
            WebTouch.ActionableTarget from,
            WebTouch.ActionableTarget drop,
            IElementHandle target,
            (bool InView, Point? Center) before,
            DragBox? sourceBox,
            OperationBudget budget
        )
        {
            if (before.InView)
            {
                return InsideToward(from, drop.Point, sourceBox);
            }

            var dropBox = (await DragTargetPreviewAsync(target, budget).ConfigureAwait(false))?.Box;
            var toward =
                before.Center is not { } center
                || Math.Sqrt(Math.Pow(drop.Point.X - from.Point.X, 2) + Math.Pow(drop.Point.Y - from.Point.Y, 2)) >= 20
                    ? from.Point
                    : new Point(drop.Point.X + center.X - from.Point.X, drop.Point.Y + center.Y - from.Point.Y);
            return InsideToward(drop, toward, dropBox);
        }

        /// <summary>
        /// Upstream's <c>insideToward</c>: the whole-pixel point part of the way from <paramref name="start"/>'s point to <paramref name="to"/> that
        /// stays inside <paramref name="box"/>, at most halfway, or null when there is no room for one. <paramref name="box"/> is in the
        /// coordinates of the element's frame, which <paramref name="start"/>'s two points place on the page (upstream's <c>inViewport</c>).
        /// </summary>
        private static Point? InsideToward(WebTouch.ActionableTarget start, Point to, DragBox? box)
        {
            var from = start.Point;
            var length = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
            if (box is null || length == 0)
            {
                return null;
            }

            var unitX = (to.X - from.X) / length;
            var unitY = (to.Y - from.Y) / length;
            double Room(double unit, double at, double low, double high) =>
                unit > 0 ? (high - 1 - at) / unit
                : unit < 0 ? (low + 1 - at) / unit
                : length;
            var left = box.X + start.Point.X - start.Local.X;
            var top = box.Y + start.Point.Y - start.Local.Y;
            var reach = Math.Min(
                Math.Min(length / 2, Room(unitX, from.X, left, left + box.Width)),
                Room(unitY, from.Y, top, top + box.Height)
            );
            return reach < 1
                ? null
                : new Point(
                    Math.Round(from.X + (unitX * reach), MidpointRounding.AwayFromZero),
                    Math.Round(from.Y + (unitY * reach), MidpointRounding.AwayFromZero)
                );
        }

        /// <summary>A browser honors the SPI v1 actions plus blur, in-memory uploads, multi-taps, and scrolls to an edge. Upstream's <c>actions: [...LOCATOR_ACTION_KINDS, 'blur', 'setInputFilePayloads', 'multiTap', 'scrollTo']</c>.</summary>
        public IReadOnlyCollection<string> ActionKinds => WebEngineAdapter.WebActionKinds;

        /// <summary>A page takes every pointer action of the contract at a bare point too.</summary>
        public IReadOnlyCollection<string> PointerActionKinds => EngineActionKinds.Pointer;

        /// <summary>
        /// One pointer action at a viewport point in CSS pixels, with nothing resolved behind it: no actionability wait, because there is no
        /// element to wait on, and the page decides what the gesture lands on, as it does for a person. Upstream's <c>performAt</c> and
        /// <c>dispatchPointerAction</c>.
        /// </summary>
        public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken) =>
            PerformAtAsync(point, action, OperationContext.Test, cancellationToken);

        /// <summary><see cref="PerformAtAsync(Point, PointerAction, CancellationToken)"/> within <paramref name="context"/>'s timeout (upstream's <c>performAt(point, action, operation)</c>).</summary>
        public Task PerformAtAsync(
            Point point,
            PointerAction action,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => PerformAtOnTabAsync(point, action, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task PerformAtOnTabAsync(
            Point point,
            PointerAction action,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ActedAsync(cancellationToken, () => GuardAsync("perform", cancellationToken, async () =>
                {
                    ArgumentNullException.ThrowIfNull(action);
                    ArgumentNullException.ThrowIfNull(context);
                    ThrowIfCrashed(Page);
                    RequireObservation();
                    var label = EngineActionKinds.Of(action) + " at point";
                    if (
                        _options.Touchscreen == true
                        && action
                            is PointerAction.Tap
                                or PointerAction.DoubleTap
                                or PointerAction.LongPress
                                or PointerAction.DragTo
                                or PointerAction.SwipeTo
                                or PointerAction.Swipe
                    )
                    {
                        var budget = Budget(label, cancellationToken, context.Timeout);
                        var touched = Page;
                        try
                        {
                            await UnlessCrashedAsync(
                                    touched,
                                    DispatchTouchPointerActionAsync(point, action, budget, cancellationToken),
                                    label
                                )
                                .ConfigureAwait(false);
                        }
                        catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(touched))
                        {
                            throw WebErrors.PageCrashedWhileSent(label, ex);
                        }
                        catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                        {
                            throw WebErrors.ClassifyInput(ex, label);
                        }

                        return;
                    }

                    if (action is PointerAction.SwipeTo or PointerAction.DragTo)
                    {
                        await DragAtPointAsync(point, action, label, cancellationToken, context.Timeout)
                            .ConfigureAwait(false);
                        return;
                    }

                    var page = Page;
                    await InputAsync(
                            budget => DispatchPointerActionClosingAsync(page, point, action, budget, cancellationToken),
                            label,
                            cancellationToken,
                            context.Timeout
                        )
                        .ConfigureAwait(false);
                }));

        /// <summary>
        /// A mouse action at a point that may close its own tab (upstream's <c>performAt</c>, <c>surface.ts</c>): once the input is sent, a failure
        /// of a page that closed as a tab does is the action done, whatever the browser says of the calls still in flight.
        /// </summary>
        private async Task DispatchPointerActionClosingAsync(
            IPage page,
            Point point,
            PointerAction action,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var sent = false;
            try
            {
                await DispatchPointerActionAsync(point, action, budget, cancellationToken, () => sent = !page.IsClosed)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (sent && WebErrors.IsPlaywright(ex) && !cancellationToken.IsCancellationRequested)
            {
                if (!await ClosedUnderAsync(page, ex, budget).ConfigureAwait(false) || !TabClosed(page))
                {
                    throw;
                }
            }
        }

        /// <summary>
        /// One touchscreen pointer action at a point (upstream's touch branches of <c>performAt</c>): taps, long presses, drags, swipes between
        /// two points, and directional swipes. Pointer actions that stay the mouse's (a hover, a secondary tap, and a tap the test asked to
        /// click) take the mouse path.
        /// </summary>
        private async Task DispatchTouchPointerActionAsync(
            Point at,
            PointerAction action,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            bool DialogOpen() => _dialogs.HasOpenDialog;
            var page = Page;
            switch (action)
            {
                case PointerAction.Tap tap:
                    if (tap.Pointer == TapPointer.Mouse)
                    {
                        await DispatchPointerActionAsync(at, tap, budget, cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    await WebTouch.TapPointAsync(page, at, 1, budget, DialogOpen).ConfigureAwait(false);
                    break;
                case PointerAction.DoubleTap:
                    await WebTouch.TapPointAsync(page, at, 2, budget, DialogOpen).ConfigureAwait(false);
                    break;
                case PointerAction.LongPress press:
                    await WebTouch
                        .LongPressPointAsync(page, at, press.Duration ?? DefaultLongPress, budget, DialogOpen)
                        .ConfigureAwait(false);
                    break;
                case PointerAction.DragTo drag:
                    await WebTouch.DragPointAsync(page, at, drag.Target, budget, DialogOpen).ConfigureAwait(false);
                    break;
                case PointerAction.SwipeTo swipe:
                    await WebTouch
                        .SwipeToPointAsync(page, at, swipe.Target, swipe.Duration, budget, DialogOpen)
                        .ConfigureAwait(false);
                    break;
                case PointerAction.Swipe swipe:
                    await WebTouch.SwipePointAsync(page, at, swipe, budget, DialogOpen).ConfigureAwait(false);
                    break;
                default:
                    await DispatchPointerActionAsync(at, action, budget, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }

        /// <summary>
        /// A pointer drag under the operation's budget (upstream's <c>dispatchPointerAction</c> takes the operation's signal). The drag ends with
        /// its budget or with a cancel, so it never keeps moving after the call fails. The call does not wait for the drag's mouse release, as
        /// upstream's <c>performAt</c> does not: the drag's <c>finally</c> releases the button after the call has failed. The token linking is
        /// .NET-only: the .NET engine links the drag's token itself, where upstream passes the operation's signal.
        /// </summary>
        private async Task DragAtPointAsync(
            Point point,
            PointerAction action,
            string label,
            CancellationToken cancellationToken,
            TimeSpan? timeout
        )
        {
            var page = Page;
            ThrowIfCrashed(page);
            var budget = Budget(label, cancellationToken, timeout);
            using var ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var drag = DispatchPointerActionAsync(point, action, budget, ended.Token);
            Exception failure;
            try
            {
                await UnlessCrashedAsync(page, budget.WithinAsync(drag), label).ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            // The budget or the caller abandoned the drag: cancel it. Its release runs after this call has failed, as upstream's does.
            ended.Cancel();
            if (Crashed(page) && WebErrors.IsPlaywright(failure))
            {
                throw WebErrors.PageCrashedWhileSent(label, failure);
            }

            if (
                WebErrors.IsPlaywright(failure)
                || failure is EngineException { Code: EngineErrorCodes.OperationTimeout }
            )
            {
                throw WebErrors.ClassifyInput(failure, label);
            }
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private async Task DispatchPointerActionAsync(
            Point at,
            PointerAction action,
            OperationBudget budget,
            CancellationToken cancellationToken,
            Action? onInputSent = null
        )
        {
            var mouse = Page.Mouse;
            var presses = PressInputs.Of(Page);
            var x = (float)at.X;
            var y = (float)at.Y;
            if (action is not PointerAction.Swipe)
            {
                onInputSent?.Invoke();
            }

            switch (action)
            {
                case PointerAction.Tap:
                    await presses.SendPressInputAsync(2, () => mouse.ClickAsync(x, y)).ConfigureAwait(false);
                    break;
                case PointerAction.DoubleTap:
                    await presses.SendPressInputAsync(4, () => mouse.DblClickAsync(x, y)).ConfigureAwait(false);
                    break;
                case PointerAction.SecondaryTap:
                    await presses
                        .SendPressInputAsync(2, () =>
                            mouse.ClickAsync(x, y, new MouseClickOptions { Button = MouseButton.Right })
                        )
                        .ConfigureAwait(false);
                    break;
                case PointerAction.LongPress press:
                    // Upstream's <c>longPress</c>: the press is held here, so one cut short is released without a click.
                    await mouse.MoveAsync(x, y).ConfigureAwait(false);
                    await PressAsync(Page, new(null, Hold: press.Duration ?? DefaultLongPress), budget)
                        .ConfigureAwait(false);
                    break;
                case PointerAction.Hover:
                    await mouse.MoveAsync(x, y).ConfigureAwait(false);
                    break;
                case PointerAction.DragTo drag:
                    await PerformPointDragAsync(x, y, drag.Target, null, cancellationToken).ConfigureAwait(false);
                    break;
                case PointerAction.SwipeTo swipe:
                    // A swipe along a path is a pointer drag on a document platform.
                    await PerformPointDragAsync(x, y, swipe.Target, swipe.Duration, cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case PointerAction.Swipe swipe:
                    await PerformPointSwipeAsync(new Point(x, y), swipe.Direction, swipe.Distance, cancellationToken)
                        .ConfigureAwait(false);
                    break;
                default:
                    throw new EngineException(
                        EngineErrorCodes.UnsupportedCapability,
                        "Web engine cannot perform " + action.GetType().Name + "."
                    );
            }
        }

        /// <summary>
        /// Upstream's <c>performPointDrag</c>: a pointer drag from one viewport point to another, at the exact points, with an intermediate
        /// move on whole pixels so drag handlers see motion; paced over <paramref name="duration"/> when given.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A release after a failed drag is best effort: the drag's own failure stays the error"
        )]
        private async Task PerformPointDragAsync(
            float fromX,
            float fromY,
            Point end,
            TimeSpan? duration,
            CancellationToken cancellationToken
        )
        {
            var mouse = Page.Mouse;
            var toX = (float)end.X;
            var toY = (float)end.Y;
            await mouse.MoveAsync(fromX, fromY).ConfigureAwait(false);
            var dragFrames = await WatchDragAsync(Page, Page.Frames).ConfigureAwait(false);
            var pressed = false;
            try
            {
                await mouse.DownAsync().ConfigureAwait(false);
                pressed = true;
                if (duration is { } length)
                {
                    var steps = Math.Max(
                        2,
                        (int)Math.Round(length.TotalMilliseconds / 16, MidpointRounding.AwayFromZero)
                    );
                    var started = Stopwatch.GetTimestamp();
                    for (var step = 1; step <= steps; step++)
                    {
                        var due = TimeSpan.FromTicks(length.Ticks * step / steps);
                        // Awaited on every step, also when the drag is behind its schedule, so an abort is seen even at no wait (upstream's setTimeout with a signal).
                        var wait = due - Stopwatch.GetElapsedTime(started);
                        await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, cancellationToken)
                            .ConfigureAwait(false);

                        await mouse
                            .MoveAsync(
                                step == steps ? toX : fromX + ((toX - fromX) * step / steps),
                                step == steps ? toY : fromY + ((toY - fromY) * step / steps)
                            )
                            .ConfigureAwait(false);
                    }
                }
                else
                {
                    await mouse
                        .MoveAsync(
                            (float)Math.Round((fromX + toX) / 2.0, MidpointRounding.AwayFromZero),
                            (float)Math.Round((fromY + toY) / 2.0, MidpointRounding.AwayFromZero)
                        )
                        .ConfigureAwait(false);
                    await mouse.MoveAsync(toX, toY).ConfigureAwait(false);
                }
            }
            catch
            {
                if (pressed)
                {
                    try
                    {
                        await CancelPressAsync(Page, dragFrames).ConfigureAwait(false);
                    }
                    catch (Exception releaseFailure) when (WebErrors.IsPlaywright(releaseFailure)) { }
                }

                throw;
            }
            finally
            {
                await StopDragWatchAsync(dragFrames).ConfigureAwait(false);
            }

            await mouse.UpAsync().ConfigureAwait(false);
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) =>
            PressAsync(key, OperationContext.Test, cancellationToken);

        /// <summary><see cref="PressAsync(string, CancellationToken)"/> within <paramref name="context"/>'s timeout: upstream's <c>keyboard.press</c>.</summary>
        public Task PressAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(
                context,
                () => PressOnTabAsync(key, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task PressOnTabAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
            ActedAsync(cancellationToken, () => GuardAsync("keyboard.press", cancellationToken, () =>
                {
                    RequireObservation();
                    return PressKeyAsync(key, cancellationToken, context.Timeout);
                }));

        /// <summary>
        /// Types into whatever holds focus. Keystrokes into a document body are accepted by the browser and lost, so the focused element is
        /// checked for editability first and the call refuses rather than "typing" into nothing. <paramref name="replace"/> clears with
        /// select-all and delete: the only locator-free clear, scoped by the browser to the whole editing host, so it is opt-in. Upstream's
        /// <c>typeText</c> of the web surface (<c>keyboard.type</c>).
        /// </summary>
        public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken) =>
            TypeTextAsync(text, replace, OperationContext.Test, cancellationToken);

        /// <summary><see cref="TypeTextAsync(string, bool, CancellationToken)"/> within <paramref name="context"/>'s timeout: upstream's <c>keyboard.type</c>.</summary>
        public Task TypeTextAsync(
            string text,
            bool replace,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => TypeTextOnTabAsync(text, replace, TimeSpan.Zero, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        /// <summary><see cref="TypeTextAsync(string, bool, OperationContext, CancellationToken)"/> with <paramref name="delay"/> between keys: upstream's web screen keyboard <c>type</c>.</summary>
        public Task TypeTextAsync(
            string text,
            bool replace,
            TimeSpan delay,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => TypeTextOnTabAsync(text, replace, delay, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task TypeTextOnTabAsync(
            string text,
            bool replace,
            TimeSpan delay,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ActedAsync(cancellationToken, () => GuardAsync("keyboard.type", cancellationToken, async () =>
                {
                    ArgumentNullException.ThrowIfNull(text);
                    RequireObservation();
                    await InputAsync(
                            async budget =>
                            {
                                var checkpoint = Checkpoint(budget, cancellationToken);
                                var page = Page;
                                await RequireEditableFocusAsync(replace).ConfigureAwait(false);
                                checkpoint();
                                if (replace)
                                {
                                    await page.Keyboard.PressAsync("ControlOrMeta+A").ConfigureAwait(false);
                                    checkpoint();
                                    await page.Keyboard.PressAsync("Delete").ConfigureAwait(false);
                                    checkpoint();
                                }

                                await PageTyping
                                    .TypeTextAsync(page.Keyboard, text, delay.TotalMilliseconds, cancellationToken)
                                    .ConfigureAwait(false);
                            },
                            "keyboard.type",
                            cancellationToken,
                            context.Timeout
                        )
                        .ConfigureAwait(false);
                }));

        /// <summary>
        /// Sends one key or chord to a tab, for whatever holds focus there: Playwright's key names, and a character off the US layout. An
        /// unknown key is <c>INVALID_ARGUMENT</c>, without the key in the message. Upstream's <c>tabKeyboard.press</c>.
        /// </summary>
        public Task TabPressAsync(string key, OperationContext context, CancellationToken cancellationToken)
        {
            Keys.RequirePlaywrightChord(key, "screen.keyboard.press");
            return TabInputAsync(
                "keyboard.press",
                budget =>
                {
                    var character = CharacterPressing.RequireCharacterPress(key, _options.BrowserName);
                    var page = Page;
                    return SendKeyAsync("screen.keyboard.press", () =>
                        PressAndReleaseAsync(
                            character is null
                                ? page.Keyboard.PressAsync(key)
                                : CharacterPressing.PressCharacterAsync(
                                    page,
                                    character,
                                    Checkpoint(budget, cancellationToken)
                                )
                        )
                    );

                    // The press releases every key its chord names, a held one too, so touch events drop that modifier.
                    async Task PressAndReleaseAsync(Task press)
                    {
                        await press.ConfigureAwait(false);
                        foreach (var part in key.Split('+'))
                        {
                            WebTouch.RecordKeyUp(page, part);
                        }
                    }
                },
                context,
                cancellationToken
            );
        }

        /// <summary>Holds one key on a tab until <see cref="TabUpAsync"/>. Upstream's <c>tabKeyboard.down</c>.</summary>
        public Task TabDownAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
            TabInputAsync(
                "keyboard.down",
                async _ =>
                {
                    var page = Page;
                    await SendKeyAsync("screen.keyboard.down", () => page.Keyboard.DownAsync(key))
                        .ConfigureAwait(false);
                    WebTouch.RecordKeyDown(page, key);
                },
                context,
                cancellationToken
            );

        /// <summary>Releases a key held on a tab. Upstream's <c>tabKeyboard.up</c>.</summary>
        public Task TabUpAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
            TabInputAsync(
                "keyboard.up",
                async _ =>
                {
                    var page = Page;
                    await SendKeyAsync("screen.keyboard.up", () => page.Keyboard.UpAsync(key)).ConfigureAwait(false);
                    WebTouch.RecordKeyUp(page, key);
                },
                context,
                cancellationToken
            );

        /// <summary>Inserts text on a tab as an input method's commit would: an <c>input</c> event and no key events. Upstream's <c>tabKeyboard.insertText</c>.</summary>
        public Task TabInsertTextAsync(string text, OperationContext context, CancellationToken cancellationToken) =>
            TabInputAsync("keyboard.insertText", _ => Page.Keyboard.InsertTextAsync(text), context, cancellationToken);

        /// <summary>Moves a tab's pointer. Upstream's <c>tabMouse.move</c>.</summary>
        public Task TabMouseMoveAsync(
            float x,
            float y,
            OperationContext context,
            CancellationToken cancellationToken
        ) => TabInputAsync("mouse.move", _ => Page.Mouse.MoveAsync(x, y), context, cancellationToken);

        /// <summary>Scrolls a tab's pointer wheel. Upstream's <c>tabMouse.wheel</c>.</summary>
        public Task TabMouseWheelAsync(
            float deltaX,
            float deltaY,
            OperationContext context,
            CancellationToken cancellationToken
        ) => TabInputAsync("mouse.wheel", _ => Page.Mouse.WheelAsync(deltaX, deltaY), context, cancellationToken);

        /// <summary>Presses the primary button on a tab. Upstream's <c>tabMouse.down</c>.</summary>
        public Task TabMouseDownAsync(OperationContext context, CancellationToken cancellationToken) =>
            TabInputAsync("mouse.down", _ => Page.Mouse.DownAsync(), context, cancellationToken);

        /// <summary>Releases the primary button on a tab. Upstream's <c>tabMouse.up</c>.</summary>
        public Task TabMouseUpAsync(OperationContext context, CancellationToken cancellationToken) =>
            TabInputAsync("mouse.up", _ => Page.Mouse.UpAsync(), context, cancellationToken);

        // One keyboard or pointer input to a tab, with no observation (upstream's `tabInput`): acted(guard(onTab(send))).
        private Task TabInputAsync(
            string name,
            Func<OperationBudget, Task> send,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () =>
                    ActedAsync(cancellationToken, () =>
                        GuardAsync(name, cancellationToken, () =>
                            InputAsync(send, name, cancellationToken, context.Timeout)
                        )
                    ),
                cancellationToken: cancellationToken
            );

        // Upstream's `sendKey`: a key or modifier Playwright does not know is the test's mistake, named without the key.
        private static async Task SendKeyAsync(string api, Func<Task> send)
        {
            try
            {
                await send().ConfigureAwait(false);
            }
            catch (Exception ex)
                when (WebErrors.IsPlaywright(ex)
                    && (
                        ex.Message.Contains("Unknown key: ", StringComparison.Ordinal)
                        || ex.Message.Contains("Unknown modifier ", StringComparison.Ordinal)
                    )
                )
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    api + ": Unknown key; name a key such as \"Enter\", \"Digit5\", or \"ControlOrMeta+KeyA\""
                );
            }
        }

        /// <summary>
        /// Refuses focused typing when nothing that takes keystrokes has focus, in any frame of the page. Text fields and contenteditable
        /// hosts take them; so does any other focusable element the app made focusable (a canvas, a widget with a tabindex and its own key
        /// handling), because focusing it is how the app opted into keys. A button, a link, a select, and a non-text input take keys too,
        /// but hold no text to replace. Focus on the body, a frame, or a read-only field is refused. Upstream's <c>requireEditableFocus</c>.
        /// </summary>
        private async Task RequireEditableFocusAsync(bool replacing)
        {
            ThrowIfCrashed(Page);
            foreach (var frame in Page.Frames)
            {
                bool editable;
                try
                {
                    editable = await PageWorld
                        .FrameEvaluateAsync<bool>(frame, PageScript.HasEditableFocus, replacing)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    // A frame that cannot be read has nothing the typed text could reach.
                    continue;
                }

                if (editable)
                {
                    return;
                }
            }

            throw new EngineException(
                EngineErrorCodes.NotActionable,
                "nothing that takes keystrokes has focus: the typed text would reach no field. Tap the field first, or type into a listed input by id.",
                retryable: false
            );
        }

        // Direct test input: it needs no observation, so it stays available after a reconnect.
        public Task KeyboardPressAsync(string key, CancellationToken cancellationToken) =>
            GuardAsync("keyboard.press", cancellationToken, () =>
                InputAsync(
                    () => SendKeyAsync("context.keyboard.press", () => Page.Keyboard.PressAsync(key)),
                    "press " + key,
                    cancellationToken
                )
            );

        // Sends one key to whatever holds focus: Playwright presses a key of its US layout, and the engine sends a character off it itself (upstream's `pressKey`).
        private Task PressKeyAsync(string key, CancellationToken cancellationToken, TimeSpan? timeout)
        {
            Keys.RequirePlaywrightChord(key, "keyboard.press");
            var character = CharacterPressing.RequireCharacterPress(key, _options.BrowserName);
            var page = Page;
            return character is null
                ? InputAsync(() => page.Keyboard.PressAsync(key), "press " + key, cancellationToken, timeout)
                : InputAsync(
                    budget =>
                        CharacterPressing.PressCharacterAsync(page, character, Checkpoint(budget, cancellationToken)),
                    "press " + key,
                    cancellationToken,
                    timeout
                );
        }

        public Task BackAsync(CancellationToken cancellationToken) =>
            BackAsync(OperationContext.Test, cancellationToken);

        // The context's timeout bounds the navigation (upstream's back(operation)); a context with none leaves the action timeout.
        public Task BackAsync(OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(context, () => BackOnTabAsync(context, cancellationToken), cancellationToken: cancellationToken);

        private Task BackOnTabAsync(OperationContext context, CancellationToken cancellationToken) =>
            ActedAsync(cancellationToken, () => GuardAsync("back", cancellationToken, async () =>
                {
                    try
                    {
                        var replaced = await ReplaceForHistoryMoveAsync(-1, "back", context.Timeout, cancellationToken)
                            .ConfigureAwait(false);
                        if (replaced)
                        {
                            _scope.Value = _scope.Value?.OnNewPage();
                        }

                        await NavigatingAsync(async () =>
                            {
                                var budget = Budget("back", cancellationToken, context.Timeout);
                                ThrowIfCrashed(Page);
                                await SettlePendingErrorAsync(Page, budget, cancellationToken).ConfigureAwait(false);
                                var target = await HistoryTargetAsync(-1, "back", budget, cancellationToken)
                                    .ConfigureAwait(false);
                                await TraverseAsync(-1, target, budget, cancellationToken).ConfigureAwait(false);
                                if (replaced)
                                {
                                    await LoadStandInAsync(Page, WaitUntilState.Load, budget).ConfigureAwait(false);
                                }
                            })
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(Page))
                    {
                        throw WebErrors.CrashedDuring("back", ex);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                    {
                        throw WebErrors.Translate(ex, "back");
                    }
                }));

        // Upstream's PlaywrightSurface.resize: the viewport `Browser.SetViewportAsync` sets, then the screen after it.
        public Task ResizeAsync(TraceViewport size, OperationContext context, CancellationToken cancellationToken) =>
            ActedAsync(cancellationToken, () => SetViewportAsync(size.Width, size.Height, context, cancellationToken));

        public Task ForwardAsync(CancellationToken cancellationToken) => ForwardOnTabAsync(null, cancellationToken);

        /// <summary><see cref="ForwardAsync(CancellationToken)"/> on the tab <paramref name="context"/> names, within its timeout: upstream's <c>screen.forward</c>.</summary>
        public Task ForwardAsync(OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(
                context,
                () => ActedAsync(cancellationToken, () => ForwardOnTabAsync(context.Timeout, cancellationToken)),
                cancellationToken: cancellationToken
            );

        private Task ForwardOnTabAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
            GuardAsync("forward", cancellationToken, async () =>
            {
                try
                {
                    var replaced = await ReplaceForHistoryMoveAsync(1, "forward", timeout, cancellationToken)
                        .ConfigureAwait(false);
                    if (replaced)
                    {
                        _scope.Value = _scope.Value?.OnNewPage();
                    }

                    await NavigatingAsync(async () =>
                        {
                            var budget = Budget("forward", cancellationToken, timeout);
                            ThrowIfCrashed(Page);
                            await SettlePendingErrorAsync(Page, budget, cancellationToken).ConfigureAwait(false);
                            var target = await HistoryTargetAsync(1, "forward", budget, cancellationToken)
                                .ConfigureAwait(false);
                            await TraverseAsync(1, target, budget, cancellationToken).ConfigureAwait(false);
                            if (replaced)
                            {
                                await LoadStandInAsync(Page, WaitUntilState.Load, budget).ConfigureAwait(false);
                            }
                        })
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(Page))
                {
                    throw WebErrors.CrashedDuring("forward", ex);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "forward");
                }
            });

        /// <summary>
        /// Recovers a crashed tab for a history move, as <see cref="ReplaceCrashedPageAsync"/> does, and says whether it did. A move
        /// the history has no entry for fails and leaves the tab crashed. Only Chromium tells a crashed tab's history.
        /// </summary>
        private async Task<bool> ReplaceForHistoryMoveAsync(
            int delta,
            string direction,
            TimeSpan? timeout,
            CancellationToken cancellationToken
        )
        {
            var tab = _scope.Value?.Tab ?? ShownTab();
            if (tab is null || !Crashed(tab.Page) || _options.BrowserName != BrowserName.Chromium)
            {
                return false;
            }

            var recovery = Budget(direction, cancellationToken, timeout);
            await HistoryTargetAsync(delta, direction, recovery, cancellationToken).ConfigureAwait(false);
            await recovery.WithinAsync(ReplaceCrashedPageAsync(recovery, cancellationToken)).ConfigureAwait(false);
            return true;
        }

        /// <summary>
        /// The URL the tab's history moves to by <paramref name="delta"/>, or null on a browser without CDP history. Chromium has no
        /// entry to go to when the tab has none: an action failure, not a no-op (upstream's <c>traverse</c>). Firefox and WebKit are
        /// checked after the move instead (<see cref="TraverseAsync"/>).
        /// </summary>
        private async Task<string?> HistoryTargetAsync(
            int delta,
            string direction,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            if (_options.BrowserName != BrowserName.Chromium)
            {
                return null;
            }

            var session = await HistorySessionAsync(Page, budget).ConfigureAwait(false);
            var history = await budget
                .WithinAsync(session.SendAsync("Page.getNavigationHistory"))
                .ConfigureAwait(false);
            var current = history!.Value.GetProperty("currentIndex").GetInt32();
            var entries = history.Value.GetProperty("entries");
            var index = current + delta;
            if (index < 0 || index >= entries.GetArrayLength())
            {
                throw NoHistoryEntry(direction);
            }

            return entries[index].GetProperty("url").GetString() ?? "";
        }

        private static EngineException NoHistoryEntry(string direction) =>
            new(EngineErrorCodes.NotActionable, $"the tab has no page to go {direction} to", retryable: false);

        /// <summary>The page's CDP session for history reads; a session that failed to open is not kept, so the next call opens another.</summary>
        private async Task<ICDPSession> HistorySessionAsync(IPage page, OperationBudget budget)
        {
            var entry = _historySessions.GetValue(page, static candidate => new Lazy<Task<ICDPSession>>(() =>
                candidate.Context.NewCDPSessionAsync(candidate)
            ));
            try
            {
                return await budget.WithinAsync(entry.Value).ConfigureAwait(false);
            }
            catch
            {
                if (entry.Value.IsFaulted || entry.Value.IsCanceled)
                {
                    _historySessions.Remove(page);
                }
                throw;
            }
        }

        /// <summary>
        /// Moves the tab's history by <paramref name="delta"/> through Playwright. A pending navigation the traversal supersedes makes
        /// Playwright report <c>net::ERR_ABORTED</c> before the target loads: the traversal landed when the target reaches its URL,
        /// and fails when the target is the request that failed.
        /// Without a <paramref name="target"/> (Firefox and WebKit) a move the tab has no entry for fails after Playwright's call, which
        /// does not say so: it returns no response for that and for a move within the document alike. There a superseded navigation is
        /// reported in the browser's words and the move is waited for (<see cref="SupersedingMoveAsync"/>), and a target that gets no
        /// document fails as Chromium's does, with <c>net::ERR_ABORTED</c>.
        /// </summary>
        private async Task TraverseAsync(
            int delta,
            string? target,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var requestUrl = target?.Split('#')[0];
            EventHandler<IFrame>? onNavigated = null;
            // Captured for the handlers: an event does not carry the call's tab (_scope).
            var page = Page;
            EventHandler<IRequest>? onRequestFailed = null;
            if (target is not null)
            {
                onNavigated = (_, frame) =>
                {
                    if (ReferenceEquals(frame, page.MainFrame) && frame.Url == target)
                    {
                        reached.TrySetResult();
                    }
                };
                onRequestFailed = (_, request) =>
                {
                    if (request.IsNavigationRequest && request.Url == requestUrl)
                    {
                        failed.TrySetResult();
                    }
                };
                page.FrameNavigated += onNavigated;
                page.RequestFailed += onRequestFailed;
            }

            var navigated = false;
            var requested = false;
            IJSHandle? popped = null;
            EventHandler<IFrame>? onMoved = null;
            EventHandler<IRequest>? onRequested = null;
            EventHandler<IDownload>? onDownload = null;
            // The documents this move asked for: a failure or download of one of them ends a move that superseded a navigation.
            var moveRequests = new System.Collections.Concurrent.ConcurrentDictionary<IRequest, bool>();
            SubframeTraversals? subframes = null;
            try
            {
                // A move that leaves the URL as it is may navigate only an iframe.
                if (target == page.Url)
                {
                    subframes = await SubframeTraversals.WatchAsync(page, budget).ConfigureAwait(false);
                }

                if (target is null)
                {
                    popped = await PopStateProbeAsync(page, budget).ConfigureAwait(false);
                    onMoved = (_, frame) => navigated |= ReferenceEquals(frame, page.MainFrame);
                    page.FrameNavigated += onMoved;
                    onRequested = (_, request) =>
                    {
                        if (request.IsNavigationRequest && ReferenceEquals(request.Frame, page.MainFrame))
                        {
                            moveRequests[request] = true;
                            requested = true;
                        }
                    };
                    page.Request += onRequested;
                    onRequestFailed = (_, request) =>
                    {
                        if (moveRequests.ContainsKey(request))
                        {
                            failed.TrySetResult();
                        }
                    };
                    page.RequestFailed += onRequestFailed;
                    onDownload = (_, download) =>
                    {
                        if (moveRequests.Keys.Any(request => request.Url == download.Url))
                        {
                            failed.TrySetResult();
                        }
                    };
                    page.Download += onDownload;
                }

                subframes?.Arm();
                Task<IResponse?> navigation =
                    delta < 0
                        ? NavigationError.RaiseAsync(
                            Page.GoBackAsync(
                                new PageGoBackOptions
                                {
                                    WaitUntil = WaitUntilState.Load,
                                    Timeout = budget.FullPlaywrightTimeout,
                                }
                            ),
                            Page.Url,
                            budget
                        )
                        : NavigationError.RaiseAsync(
                            Page.GoForwardAsync(
                                new PageGoForwardOptions
                                {
                                    WaitUntil = WaitUntilState.Load,
                                    Timeout = budget.FullPlaywrightTimeout,
                                }
                            ),
                            Page.Url,
                            budget
                        );
                if (
                    subframes is not null
                    && await budget.WithinAsync(Task.WhenAny(navigation, subframes.Moved)).ConfigureAwait(false)
                        == subframes.Moved
                    && !navigation.IsCompleted
                )
                {
                    // Playwright keeps waiting for the main frame, which this move does not navigate.
                    _ = navigation.ContinueWith(static task => task.Exception, TaskScheduler.Default);
                    return;
                }

                var response = await budget.WithinAsync(navigation).ConfigureAwait(false);
                if (response is null && popped is not null)
                {
                    var moved = await MovedWithinOrAwayAsync(
                            page,
                            popped,
                            () => navigated,
                            () => requested,
                            budget,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                    if (!moved)
                    {
                        throw NoHistoryEntry(delta < 0 ? "back" : "forward");
                    }
                    if (requested)
                    {
                        await LoadedAsync(page, budget).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (popped is not null && WebErrors.IsSuperseded(ex))
            {
                await SupersedingMoveAsync(page, popped, failed.Task, budget, cancellationToken).ConfigureAwait(false);
                if (failed.Task.IsCompleted)
                {
                    throw Aborted(ex);
                }
                await LoadedAsync(page, budget).ConfigureAwait(false);
            }
            catch (Exception ex) when (target is null && WebErrors.IsNavigationWithoutDocument(ex))
            {
                throw Aborted(ex);
            }
            catch (Exception ex) when (target is not null && WebErrors.IsAborted(ex))
            {
                await budget.WithinAsync(Task.WhenAny(reached.Task, failed.Task)).ConfigureAwait(false);
                if (failed.Task.IsCompleted && !reached.Task.IsCompleted)
                {
                    throw;
                }
            }
            finally
            {
                if (subframes is not null)
                {
                    subframes.Dispose();
                }
                if (onNavigated is not null)
                {
                    page.FrameNavigated -= onNavigated;
                }
                if (onRequestFailed is not null)
                {
                    page.RequestFailed -= onRequestFailed;
                }
                if (onDownload is not null)
                {
                    page.Download -= onDownload;
                }
                if (onMoved is not null)
                {
                    page.FrameNavigated -= onMoved;
                }
                if (onRequested is not null)
                {
                    page.Request -= onRequested;
                }
                if (popped is not null)
                {
                    // Not awaited: the release of a handle whose document is gone, or behind a dialog, must not hold the move.
                    _ = popped
                        .DisposeAsync()
                        .AsTask()
                        .ContinueWith(static task => task.Exception, TaskScheduler.Default);
                }
            }
        }

        private static Task LoadedAsync(IPage page, OperationBudget budget) =>
            budget.WithinAsync(
                page.WaitForLoadStateAsync(
                    LoadState.Load,
                    new PageWaitForLoadStateOptions { Timeout = budget.FullPlaywrightTimeout }
                )
            );

        // The failure Chromium reports for a history move that got no document, which Firefox and WebKit word their own way.
        private static PlaywrightException Aborted(Exception cause) =>
            new("net::ERR_ABORTED: " + WebErrors.Message(cause), cause);

        /// <summary>
        /// Waits for a history move that Playwright gave up on because it superseded a pending navigation: the move goes on. It landed
        /// when the probed document got a <c>popstate</c> or is gone, and it failed when <paramref name="failed"/> completes. A frame
        /// navigation says neither, because the page's own <c>replaceState</c> raises one before the move commits.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A document replaced again before it answers is covered by the load wait that follows"
        )]
        private static async Task SupersedingMoveAsync(
            IPage page,
            IJSHandle popped,
            Task failed,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            while (!failed.IsCompleted)
            {
                try
                {
                    if (
                        await budget
                            .WithinAsync(PageWorld.HandleEvaluateAsync<bool>(popped, page, "state => state.popped"))
                            .ConfigureAwait(false)
                    )
                    {
                        return;
                    }
                }
                catch (PlaywrightException)
                {
                    // The load wait after this reads the client's state, so the new document must have answered first.
                    try
                    {
                        await budget
                            .WithinAsync(PageWorld.PageEvaluateAsync<JsonElement?>(page, "() => 0"))
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                    {
                        // Gone again: the load wait covers the document that replaced it.
                    }
                    return;
                }

                await budget.WithinAsync(Task.Delay(20, cancellationToken)).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// A flag in the shown document that a <c>popstate</c> sets, which a history move within the document fires and
        /// <c>pushState</c> and <c>replaceState</c> do not. Null when the document cannot be asked, so the move goes unchecked.
        /// </summary>
        private static async Task<IJSHandle?> PopStateProbeAsync(IPage page, OperationBudget budget)
        {
            try
            {
                return await budget
                    .WithinAsync(
                        PageWorld.EvaluateHandleAsync(
                            page,
                            "() => { const state = { popped: false }; "
                                + "addEventListener('popstate', () => { state.popped = true; }, { capture: true, once: true }); "
                                + "return state; }"
                        )
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (ex is PlaywrightException or EngineException { Code: EngineErrorCodes.NodeStale })
            {
                return null;
            }
        }

        /// <summary>
        /// Whether a move Playwright returned no response for happened: the probed document got a <c>popstate</c>, or is gone. A
        /// <paramref name="navigated"/> main frame with neither may be the page's own <c>replaceState</c> answering Playwright before the
        /// move committed, so the flag is read again for a short while, and for as long as a document <paramref name="requested"/> for the
        /// move is still loading. A page's own fragment change also fires <c>popstate</c>, so one made during the call hides a missing entry.
        /// </summary>
        private static async Task<bool> MovedWithinOrAwayAsync(
            IPage page,
            IJSHandle popped,
            Func<bool> navigated,
            Func<bool> requested,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var started = Stopwatch.GetTimestamp();
            while (true)
            {
                try
                {
                    if (
                        await budget
                            .WithinAsync(PageWorld.HandleEvaluateAsync<bool>(popped, page, "state => state.popped"))
                            .ConfigureAwait(false)
                    )
                    {
                        return true;
                    }
                }
                catch (PlaywrightException)
                {
                    return true;
                }

                if (!requested() && (!navigated() || Stopwatch.GetElapsedTime(started) > HistoryCommitWait))
                {
                    return false;
                }

                await Task.Delay(20, cancellationToken).ConfigureAwait(false);
            }
        }

        public Task GotoAsync(
            string url,
            GotoWaitUntil waitUntil,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => GotoAsync(url, waitUntil, timeout, OperationContext.Test, cancellationToken);

        /// <summary><see cref="GotoAsync(string, GotoWaitUntil, TimeSpan, CancellationToken)"/> of the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown (upstream's <c>goto</c> of <c>page-members.ts</c>).</summary>
        public Task GotoAsync(
            string url,
            GotoWaitUntil waitUntil,
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => GotoOnTabAsync(url, waitUntil, timeout, cancellationToken),
                openPage: true,
                cancellationToken: cancellationToken
            );

        private Task GotoOnTabAsync(
            string url,
            GotoWaitUntil waitUntil,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => GuardAsync("goto", cancellationToken, async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var recovery = Budget("goto " + url, cancellationToken, timeout);
                    var replaced =
                        await recovery
                            .WithinAsync(ReplaceCrashedPageAsync(recovery, cancellationToken))
                            .ConfigureAwait(false)
                        is not null;
                    if (replaced)
                    {
                        _scope.Value = _scope.Value?.OnNewPage();
                    }

                    await NavigatingAsync(
                            async () =>
                            {
                                await EnsurePageAsync().ConfigureAwait(false);

                                var budget = Budget("goto " + url, cancellationToken, timeout);
                                var until = waitUntil switch
                                {
                                    GotoWaitUntil.DomContentLoaded => WaitUntilState.DOMContentLoaded,
                                    GotoWaitUntil.NetworkIdle => WaitUntilState.NetworkIdle,
                                    _ => WaitUntilState.Load,
                                };
                                await SettlePendingErrorAsync(Page, budget, cancellationToken).ConfigureAwait(false);
                                await budget
                                    .WithinAsync(
                                        NavigationError.RaiseAsync(
                                            () =>
                                                UnlessDocumentFailsAsync(Page, url, page =>
                                                    page.GotoAsync(
                                                        url,
                                                        new PageGotoOptions
                                                        {
                                                            WaitUntil = until,
                                                            Timeout = budget.FullPlaywrightTimeout,
                                                        }
                                                    )
                                                ),
                                            Page,
                                            url,
                                            budget
                                        )
                                    )
                                    .ConfigureAwait(false);

                                if (replaced)
                                {
                                    await LoadStandInAsync(Page, until, budget).ConfigureAwait(false);
                                }
                            },
                            openPage: true,
                            cancellationToken: cancellationToken
                        )
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
                {
                    throw new EngineException(
                        EngineErrorCodes.Cancelled,
                        "goto " + url + " cancelled",
                        retryable: false,
                        ex
                    );
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(Page))
                {
                    throw WebErrors.CrashedDuring("goto", ex);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "goto " + url);
                }
            });

        public Task ReloadAsync(CancellationToken cancellationToken) => ReloadOnTabAsync(null, cancellationToken);

        /// <summary><see cref="ReloadAsync(CancellationToken)"/> on the tab <paramref name="context"/> names, within its timeout: upstream's <c>screen.reload</c>.</summary>
        public Task ReloadAsync(OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(
                context,
                () => ActedAsync(cancellationToken, () => ReloadOnTabAsync(context.Timeout, cancellationToken)),
                cancellationToken: cancellationToken
            );

        [SlopwatchSuppress(
            "SW003",
            "Documented Chromium error-page reload while offline resolves, as upstream catches and ignores"
        )]
        private Task ReloadOnTabAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
            GuardAsync("reload", cancellationToken, async () =>
            {
                try
                {
                    var recovery = Budget("reload", cancellationToken, timeout);
                    var crashedUrl = await recovery
                        .WithinAsync(ReplaceCrashedPageAsync(recovery, cancellationToken))
                        .ConfigureAwait(false);
                    if (crashedUrl is not null)
                    {
                        _scope.Value = _scope.Value?.OnNewPage();
                    }

                    await NavigatingAsync(async () =>
                        {
                            var budget = Budget("reload", cancellationToken, timeout);
                            var page = Page;
                            // Wait briefly for a preceding failed navigation to finish committing chrome-error:// before reading reload state.
                            await SettlePendingErrorAsync(page, budget, cancellationToken).ConfigureAwait(false);
                            var wasErrorPage = ShowsErrorPage(page);

                            try
                            {
                                await budget
                                    .WithinAsync(
                                        NavigationError.RaiseAsync(
                                            // A replaced page whose history did not come back has no document to reload: it loads the
                                            // crashed one's URL.
                                            () =>
                                                crashedUrl is null || page.Url == crashedUrl
                                                    ? page.ReloadAsync(
                                                        new PageReloadOptions
                                                        {
                                                            WaitUntil = WaitUntilState.Load,
                                                            Timeout = budget.FullPlaywrightTimeout,
                                                        }
                                                    )
                                                    : page.GotoAsync(
                                                        crashedUrl,
                                                        new PageGotoOptions
                                                        {
                                                            WaitUntil = WaitUntilState.Load,
                                                            Timeout = budget.FullPlaywrightTimeout,
                                                        }
                                                    ),
                                            page,
                                            crashedUrl ?? page.Url,
                                            budget
                                        )
                                    )
                                    .ConfigureAwait(false);
                            }
                            catch (PlaywrightException ex)
                                when (wasErrorPage
                                    && _offline
                                    && WebErrors
                                        .Message(ex)
                                        .Contains("net::ERR_INTERNET_DISCONNECTED", StringComparison.Ordinal)
                                )
                            {
                                // Documented Chromium behavior: reloading its own error page while still offline resolves so the test can assert on it.
                            }
                        })
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(Page))
                {
                    throw WebErrors.CrashedDuring("reload", ex);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "reload");
                }
            });

        /// <summary>Whether the main frame shows Chromium's own error page (<c>chrome-error://</c>) in place of a document that failed to load.</summary>
        private static bool ShowsErrorPage(IPage page) =>
            page.Url.StartsWith("chrome-error://", StringComparison.Ordinal);

        /// <summary>
        /// Waits up to 500 ms for a preceding failed navigation on <paramref name="page"/> to commit its Chromium error page before the
        /// next navigation starts, as upstream's <c>reload</c> does. The page may already show an earlier one, so the commits are counted.
        /// </summary>
        private async Task SettlePendingErrorAsync(
            IPage page,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            if (_options.BrowserName != BrowserName.Chromium)
            {
                return;
            }

            var documents = ErrorDocumentsOf(page);
            if (_pendingErrorPages.TryRemove(page, out var beforeCommit))
            {
                var grace = (long)Math.Min(500, Math.Max(0, budget.Left.TotalMilliseconds));
                var started = Environment.TickCount64;
                while (documents.Count == beforeCommit && Environment.TickCount64 - started < grace)
                {
                    await Task.Delay(10, cancellationToken).ConfigureAwait(false);
                }
            }

            documents.BeforeCommit = documents.Count;
        }

        /// <summary>The error pages <paramref name="page"/> commits, counted from the first call.</summary>
        private ErrorDocuments ErrorDocumentsOf(IPage page) => _errorDocuments.GetValue(page, created =>
            {
                var documents = new ErrorDocuments();
                created.FrameNavigated += (_, frame) =>
                {
                    if (ReferenceEquals(frame, created.MainFrame) && ShowsErrorPage(created))
                    {
                        documents.Count++;
                    }
                };
                created.Close += (_, _) => _pendingErrorPages.TryRemove(created, out _);
                return documents;
            });

        private sealed class ErrorDocuments
        {
            private volatile int _count;

            public int Count
            {
                get => _count;
                set => _count = value;
            }

            // The count when the page's latest navigation started.
            public int BeforeCommit { get; set; }
        }

        public Task RestartAsync(CancellationToken cancellationToken) =>
            RestartAsync(OperationContext.Test, cancellationToken);

        // The operation's timeout bounds the wait for the restart; its turn keeps the queue until it settles.
        public Task RestartAsync(OperationContext operation, CancellationToken cancellationToken) =>
            MutateAsync("restart", operation, cancellationToken, (_, signal) =>
                GuardMutationAsync("restart", signal, async () =>
                {
                    var context = RequireContext();
                    Invalidate();
                    lock (_pageLock)
                    {
                        _page = null;
                        _pendingPage = null;
                        ForgetTabs();
                    }

                    await VideoPageClosingAsync().ConfigureAwait(false);
                    foreach (var page in context.Pages.ToList())
                    {
                        await page.CloseAsync().ConfigureAwait(false);
                    }

                    await NewPageAsync(context, signal).ConfigureAwait(false);
                })
            );

        public Task CloseAppAsync(CancellationToken cancellationToken) =>
            CloseAppAsync(OperationContext.Test, cancellationToken);

        // Upstream's closeApp: every tab closes and the context stays, with its storage, routes, and scripts; the next navigation opens a fresh first tab.
        // The close keeps its lifecycle turn through video finalization even when its caller times out.
        public Task CloseAppAsync(OperationContext operation, CancellationToken cancellationToken) =>
            MutateAsync("close", operation, cancellationToken, (_, signal) =>
                GuardMutationAsync("close", signal, () => CloseTabsAsync(signal))
            );

        /// <summary>Closes every tab while retaining the context's storage; the next page the attempt opens is the first (upstream's <c>closeTabs</c>).</summary>
        private async Task CloseTabsAsync(CancellationToken cancellationToken)
        {
            var context = RequireContext();
            Invalidate();
            lock (_pageLock)
            {
                _page = null;
                _pendingPage = null;
                ForgetTabs();
            }

            await VideoPageClosingAsync().ConfigureAwait(false);
            foreach (var page in context.Pages.ToList())
            {
                await page.CloseAsync().ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        public Task ClearStateAsync(CancellationToken cancellationToken) =>
            ClearStateAsync(OperationContext.Test, cancellationToken);

        public Task ClearStateAsync(OperationContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_persistent is not null)
            {
                // A per-attempt lease starts every attempt on a fresh browser already, and worker scope has the reset.
                var remedy = _persistent.Provider is null
                    ? ""
                    : "; every context already starts on a fresh browser, and scope \"worker\" can clear one mid-test";
                throw new EngineException(
                    EngineErrorCodes.UnsupportedCapability,
                    $"context.storage.clear() is unavailable with {PersistentMode(_persistent.Provider)}: it replaces the browser context, and the context rides one persistent context{remedy}"
                );
            }

            return MutateAsync("context.storage.clear", context, cancellationToken, (current, signal) =>
                GuardMutationAsync("context.storage.clear", signal, async () =>
                {
                    await ReopenLocalContextAsync(signal).ConfigureAwait(false);
                    await ReplaceContextAsync(null, Budget("context.storage.clear", signal, current.Timeout))
                        .ConfigureAwait(false);
                })
            );
        }

        /// <summary>Upstream's <c>reopenLocalContext</c>: a local browser that crashed is launched again, with an empty context, before a navigation.</summary>
        private async Task ReopenLocalContextAsync(CancellationToken cancellationToken)
        {
            // A reopen that failed part way is tried again by the next navigation.
            if (AcquireLocalBrowser is not { } acquire || (_browser.IsConnected && !_reopening))
            {
                return;
            }

            await _networkGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfEnded();
                _reopening = true;
                await VideoPageClosingAsync().ConfigureAwait(false);
                lock (_pageLock)
                {
                    _context = null;
                    _page = null;
                    _pendingPage = null;
                    ForgetTabs();
                }

                Invalidate();
                var browser = await acquire(cancellationToken).ConfigureAwait(false);
                _browser = browser;
                await CloseIfEndedAsync().ConfigureAwait(false);
                await NewContextCoreAsync().ConfigureAwait(false);
                await CloseIfEndedAsync().ConfigureAwait(false);
                _firstPage = true;
                _reopening = false;
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                throw WebErrors.Translate(ex, "navigation");
            }
            finally
            {
                _networkGate.Release();
            }
        }

        // A dispose that ran during the reopen saw neither the new browser nor the new context, so they are closed here.
        private async Task CloseIfEndedAsync()
        {
            if (!_disposed)
            {
                return;
            }

            if (_context is { } context)
            {
                await CloseDroppedAsync(() => context.CloseAsync()).ConfigureAwait(false);
            }

            if (OwnsBrowser)
            {
                await CloseDroppedAsync(() => _browser.CloseAsync()).ConfigureAwait(false);
            }

            ThrowIfEnded();
        }

        // Closes the attempt's context and opens a clean one, seeded with the storage state when there is one. A restore and context.storage.clear() bound each wait
        // by their operation budget (upstream's transition budget); context.storage.clear() takes one too, as upstream's guard does.
        private async Task ReplaceContextAsync(string? storageState, OperationBudget? budget = null)
        {
            _ = RequireContext();
            await _networkGate.WaitAsync(budget?.CancellationToken ?? CancellationToken.None).ConfigureAwait(false);
            try
            {
                await VideoPageClosingAsync().ConfigureAwait(false);
                var context = _context;
                lock (_pageLock)
                {
                    // Under the lock a page open publishes with: one that finishes after this belongs to the context being replaced,
                    // and the next open must not share it.
                    _context = null;
                    _page = null;
                    _pendingPage = null;
                    ForgetTabs();
                }

                // The old context's nodes are gone with it: refs observed there read as stale, not as a closed target.
                Invalidate();

                if (context is not null)
                {
                    await Within(budget, context.CloseAsync()).ConfigureAwait(false);
                }

                try
                {
                    await Within(budget, NewContextCoreAsync(storageState)).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    // A reset that could not replace the context leaves the surface without one: every later call reports why
                    // (upstream's `failure` in `replaceStorage`).
                    if (storageState is null && _context is null)
                    {
                        _failure = ex;
                    }

                    throw;
                }
            }
            finally
            {
                _networkGate.Release();
            }

            // No page opens until the app does, as upstream's replace leaves `page: null`.
        }

        private static Task Within(OperationBudget? budget, Task call) =>
            budget is null ? call : budget.WithinAsync(call);

        private static Task<T> Within<T>(OperationBudget? budget, Task<T> call) =>
            budget is null ? call : budget.WithinAsync(call);

        /// <summary>Upstream's <c>captureState</c>: the context's cookies, local storage, and IndexedDB, as a Playwright storage state.</summary>
        public Task<EngineStorageData> CaptureStateAsync(CancellationToken cancellationToken) =>
            CaptureStateAsync(OperationContext.Test, cancellationToken);

        /// <summary>Upstream's <c>state.capture</c> within <paramref name="context"/>'s timeout.</summary>
        public Task<EngineStorageData> CaptureStateAsync(
            OperationContext context,
            CancellationToken cancellationToken
        ) => GuardAsync("state capture", cancellationToken, async () =>
            {
                var budget = Budget("state capture", cancellationToken, context.Timeout);
                ThrowIfAnyCrashed();
                try
                {
                    var storageState = await budget
                        .WithinAsync(
                            RequireContext()
                                .StorageStateAsync(new BrowserContextStorageStateOptions { IndexedDB = true })
                        )
                        .ConfigureAwait(false);
                    var snapshot = JsonNode.Parse(storageState)!;
                    if (IsChromium)
                    {
                        snapshot["cookies"] = await budget
                            .WithinAsync(ExportStorageCookiesAsync(cancellationToken))
                            .ConfigureAwait(false);
                    }

                    var envelope = new JsonObject
                    {
                        ["format"] = StateFormat,
                        ["version"] = 2,
                        ["state"] = snapshot,
                    };
                    return new EngineStorageData(
                        Blob.FromBytes(Encoding.UTF8.GetBytes(envelope.ToJsonString()), "application/json")
                    );
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "state capture");
                }
            });

        /// <summary>Upstream's <c>restoreState</c>: replaces the attempt's context with one seeded from the storage state.</summary>
        public Task RestoreStateAsync(EngineStorageData state, CancellationToken cancellationToken) =>
            RestoreStateAsync(state, OperationContext.Test, cancellationToken);

        /// <summary>Upstream's <c>state.restore</c> within <paramref name="context"/>'s timeout.</summary>
        public Task RestoreStateAsync(
            EngineStorageData state,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(state);
            cancellationToken.ThrowIfCancellationRequested();
            // Upstream's storage.set: the whole write, from reading the state to replacing the context, keeps one lifecycle turn.
            return MutateAsync("state restore", context, cancellationToken, (current, signal) =>
                GuardMutationAsync("state restore", signal, async () =>
                {
                    signal.ThrowIfCancellationRequested();
                    var data = StorageStateOf(await state.Data.ToArrayAsync(signal).ConfigureAwait(false));

                    if (_persistent is not null)
                    {
                        throw new EngineException(
                            EngineErrorCodes.UnsupportedCapability,
                            $"restoring a state is unavailable with {PersistentMode(_persistent.Provider)}: it replaces the browser context, and the attempt rides one persistent context"
                        );
                    }

                    await ReopenLocalContextAsync(signal).ConfigureAwait(false);
                    var budget = Budget("state restore", signal, current.Timeout);
                    try
                    {
                        await RestoreContextAsync(data, budget).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                    {
                        throw WebErrors.Translate(ex, "state restore");
                    }
                })
            );
        }

        /// <summary>
        /// Replaces the context with one seeded from <paramref name="data"/>, keeping the live context until the candidate is
        /// ready: a restore the browser rejects leaves the page, its cookies, and its storage as they were. Upstream's
        /// <c>replace(storageState, operation)</c> through its <c>transition</c>.
        /// </summary>
        private async Task RestoreContextAsync(JsonObject data, OperationBudget? budget = null)
        {
            await _networkGate.WaitAsync(budget?.CancellationToken ?? CancellationToken.None).ConfigureAwait(false);
            try
            {
                var previous = _context;
                // Seed only the unpublished context so a provider refusing a new context remains an engine error.
                var candidate = await Within(
                        budget,
                        _browser.NewContextAsync(ContextOptions(_options, _viewport, _credentials))
                    )
                    .ConfigureAwait(false);
                try
                {
                    await RestoreStorageAsync(
                            candidate,
                            StorageState.ToPlaywrightStorageState(data).ToJsonString(),
                            budget
                        )
                        .ConfigureAwait(false);
                    await Within(budget, ConfigureAsync(candidate)).ConfigureAwait(false);
                }
                catch
                {
                    // The candidate was never published, and a shared browser outlives this attempt.
                    await CloseDroppedAsync(() => candidate.CloseAsync())
                        .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    throw;
                }

                await VideoPageClosingAsync().ConfigureAwait(false);

                // The old context's nodes are gone with it: refs observed there read as stale, not as a closed target.
                Invalidate();
                lock (_pageLock)
                {
                    // Swapped under the lock a page open publishes with, so one that finishes after this is refused as a page of the old context.
                    _page = null;
                    _context = candidate;
                    _pendingPage = null;
                    ForgetTabs();
                }

                if (previous is not null)
                {
                    await Within(budget, previous.CloseAsync()).ConfigureAwait(false);
                }
            }
            finally
            {
                _networkGate.Release();
            }

            // No page opens until the app does, as upstream's replace leaves `page: null`.
        }

        /// <summary>
        /// Seeds <paramref name="context"/> with the validated storage state. Playwright's message and cause can contain
        /// credentials from the blob, so a rejection is refused without either. Upstream's <c>restoreStorage</c>. Playwright
        /// for .NET seeds from a file path, so the state stands in a unique temp file for the call and is deleted after it.
        /// </summary>
        private static async Task RestoreStorageAsync(
            IBrowserContext context,
            string stateJson,
            OperationBudget? budget = null
        )
        {
            var path = Path.Combine(Path.GetTempPath(), "e2e-storage-state-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                await File.WriteAllTextAsync(path, stateJson).ConfigureAwait(false);
                try
                {
                    // The file holds credentials; no other local user needs it.
                    if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                    {
                        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    }
                }
                catch (Exception ex)
                    when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
                {
                    // A platform without Unix modes simply keeps the temp directory's own.
                    System.Diagnostics.Debug.WriteLine(ex.Message);
                }
                await Within(budget, context.SetStorageStateAsync(path)).ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                throw new ConfigurationException("SESSION_INVALID", "the browser rejected the saved storage state");
            }
            finally
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    // A file the OS is still flushing must not hide the restore's own result.
                    System.Diagnostics.Debug.WriteLine(cleanup.Message);
                }
            }
        }

        /// <summary>The storage state inside a <c>storage.get</c> envelope; anything else is <c>SESSION_INVALID</c>. Upstream's <c>storageStateOf</c>.</summary>
        private static JsonObject StorageStateOf(byte[]? data)
        {
            JsonNode? envelope;
            try
            {
                envelope = JsonNode.Parse(data is null ? "" : Encoding.UTF8.GetString(data));
            }
            catch (JsonException)
            {
                throw new ConfigurationException("SESSION_INVALID", "the stored browser storage is not JSON");
            }

            var fields = envelope as JsonObject;
            var format =
                fields is not null && fields.TryGetPropertyValue("format", out var formatNode) ? formatNode : null;
            var version =
                fields is not null && fields.TryGetPropertyValue("version", out var versionNode) ? versionNode : null;
            if (
                format is not JsonValue formatValue
                || !formatValue.TryGetValue<string>(out var formatText)
                || formatText != StateFormat
                || version is not JsonValue versionValue
                || !versionValue.TryGetValue<double>(out var versionNumber)
                || (versionNumber != 1 && versionNumber != 2)
            )
            {
                throw new ConfigurationException("SESSION_INVALID", "unsupported browser storage format or version");
            }

            // A string here would be read by Playwright as a file path; stored storage must never point the browser at the filesystem.
            if (
                fields is null
                || !fields.TryGetPropertyValue("state", out var stateNode)
                || stateNode is not JsonObject state
                || !IsStorageState(state)
            )
            {
                throw new ConfigurationException("SESSION_INVALID", "the stored storage is not a storage-state object");
            }

            return state;
        }

        /// <summary>Check the envelope contents before Playwright applies browser-specific validation. Upstream's <c>isStorageState</c>.</summary>
        private static bool IsStorageState(JsonObject data) =>
            EveryOf(Field(data, "cookies"), IsCookie) && EveryOf(Field(data, "origins"), IsOrigin);

        private static readonly FrozenSet<string> SameSites = new[] { "Strict", "Lax", "None" }.ToFrozenSet(
            StringComparer.Ordinal
        );

        private static bool IsCookie(JsonNode? node) =>
            node is JsonObject cookie
            && IsStringField(cookie, "name", required: true)
            && IsStringField(cookie, "value", required: true)
            && IsStringField(cookie, "domain", required: true)
            && IsStringField(cookie, "path", required: true)
            && (
                !cookie.ContainsKey("expires")
                || (
                    Field(cookie, "expires") is JsonValue expiresValue
                    && expiresValue.TryGetValue<double>(out var expires)
                    && Cookies.IsExpiry(expires)
                )
            )
            && IsBoolField(cookie, "httpOnly")
            && IsBoolField(cookie, "secure")
            && (
                !cookie.ContainsKey("sameSite")
                || (
                    Field(cookie, "sameSite") is JsonValue sameSiteValue
                    && sameSiteValue.TryGetValue<string>(out var sameSite)
                    && SameSites.Contains(sameSite)
                )
            )
            && IsStringField(cookie, "partitionKey", required: false);

        private static bool IsOrigin(JsonNode? node) =>
            node is JsonObject origin
            && IsStringField(origin, "origin", required: true)
            && EveryOf(Field(origin, "localStorage"), entry =>
                entry is JsonObject item
                && IsStringField(item, "name", required: true)
                && IsStringField(item, "value", required: true)
            )
            && (!origin.ContainsKey("indexedDB") || EveryOf(Field(origin, "indexedDB"), IsDatabase));

        /// <summary>An IndexedDB database as Playwright's protocol takes it, down to each store, record, and index. Upstream's <c>isDatabase</c>.</summary>
        private static bool IsDatabase(JsonNode? node) =>
            node is JsonObject database
            && IsStringField(database, "name", required: true)
            && Field(database, "version") is JsonValue versionValue
            && versionValue.TryGetValue<double>(out var version)
            && version == Math.Truncate(version)
            && version > 0
            && EveryOf(Field(database, "stores"), IsStore);

        private static bool IsStore(JsonNode? node) =>
            node is JsonObject store
            && IsStringField(store, "name", required: true)
            && IsBoolField(store, "autoIncrement", required: true)
            && IsKeyPath(store)
            && EveryOf(Field(store, "records"), entry => entry is JsonObject)
            && EveryOf(Field(store, "indexes"), entry =>
                entry is JsonObject index
                && IsStringField(index, "name", required: true)
                && IsBoolField(index, "multiEntry", required: true)
                && IsBoolField(index, "unique", required: true)
                && IsKeyPath(index)
            );

        private static bool IsKeyPath(JsonObject record) =>
            IsStringField(record, "keyPath", required: false)
            && (
                !record.ContainsKey("keyPathArray")
                || EveryOf(Field(record, "keyPathArray"), part =>
                    part is JsonValue value && value.TryGetValue<string>(out _)
                )
            );

        private static JsonNode? Field(JsonObject record, string name) =>
            record.TryGetPropertyValue(name, out var value) ? value : null;

        private static bool IsStringField(JsonObject record, string name, bool required) =>
            (!required && !record.ContainsKey(name))
            || (Field(record, name) is JsonValue value && value.TryGetValue<string>(out _));

        private static bool IsBoolField(JsonObject record, string name, bool required = false) =>
            (!required && !record.ContainsKey(name))
            || (Field(record, name) is JsonValue value && value.TryGetValue<bool>(out _));

        private static bool EveryOf(JsonNode? node, Func<JsonNode?, bool> check) =>
            node is JsonArray array && array.All(check);

        /// <summary>The app's base URL (<see cref="EngineStartOptions.BaseUrl"/>), which a relative <c>goto</c> of the page members resolves against.</summary>
        public string? BaseUrl { get; set; }

        public Task<string> GetUrlAsync(CancellationToken cancellationToken) =>
            GetUrlAsync(OperationContext.Test, cancellationToken);

        /// <summary><see cref="GetUrlAsync(CancellationToken)"/> of the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown (upstream's <c>url</c> of <c>page-members.ts</c>).</summary>
        public Task<string> GetUrlAsync(OperationContext context, CancellationToken cancellationToken) =>
            // A closed app takes precedence over a closed tab until the app reopens (upstream's readTab).
            OnTabAsync(
                context,
                () => GetUrlOnTabAsync(cancellationToken),
                cancellationToken: cancellationToken,
                requireOpenTab: true
            );

        private Task<string> GetUrlOnTabAsync(CancellationToken cancellationToken) =>
            GuardAsync("url", cancellationToken, () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(Page.Url);
            });

        public Task<string> GetTitleAsync(CancellationToken cancellationToken) =>
            GuardAsync("title", cancellationToken, () =>
            {
                ThrowIfCrashed(Page);
                return Budget("title", cancellationToken).WithinAsync(Page.TitleAsync());
            });

        /// <summary><see cref="GetTitleAsync(CancellationToken)"/> of the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown (upstream's <c>readTab</c> for <c>title</c>).</summary>
        public Task<string> GetTitleAsync(OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(context, () => GuardAsync("title", cancellationToken, () =>
                    {
                        return Budget("title", cancellationToken).WithinAsync(Page.TitleAsync());
                    }), cancellationToken: cancellationToken, requireOpenTab: true);

        public Task<System.Text.Json.JsonElement?> EvaluateAsync(
            string expression,
            object? arg,
            bool hasArg,
            CancellationToken cancellationToken
        ) => EvaluateAsync(expression, arg, hasArg, OperationContext.Test, cancellationToken);

        /// <summary><see cref="EvaluateAsync(string, object?, bool, CancellationToken)"/> on the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown (upstream's <c>evaluate</c> of <c>page-members.ts</c>).</summary>
        public Task<System.Text.Json.JsonElement?> EvaluateAsync(
            string expression,
            object? arg,
            bool hasArg,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => EvaluateOnTabAsync(expression, arg, hasArg, cancellationToken),
                cancellationToken: cancellationToken
            );

        [SlopwatchSuppress(
            "SW003",
            "Best-effort handle disposal: a page that navigated or closed took the handle with it"
        )]
        private Task<System.Text.Json.JsonElement?> EvaluateOnTabAsync(
            string expression,
            object? arg,
            bool hasArg,
            CancellationToken cancellationToken
        ) => GuardAsync<System.Text.Json.JsonElement?>("evaluate", cancellationToken, async () =>
            {
                ThrowIfCrashed(Page);
                var budget = Budget("evaluate", cancellationToken);
                string? report;
                try
                {
                    // A handle, not a value: the boundary resolves to a string, which Playwright keeps out of its in-page serializer when it is taken back from a handle.
                    var literal = hasArg ? Evaluation.LoneSurrogateLiteral(arg) : null;
                    var boundary = Evaluation.CompileEvaluation(expression, hasArg, literal);
                    var boundaryArg = literal is null ? arg : null;
                    var channel = _options.BrowserName is BrowserName.Firefox or BrowserName.Webkit
                        ? PageWorld.ChannelFor(Page)
                        : null;
                    if (channel is not null && channel.IsActive(Page.MainFrame))
                    {
                        report = await budget
                            .WithinAsync(
                                channel.FrameTextAsync(
                                    Page.MainFrame,
                                    boundary,
                                    boundaryArg is null ? MainWorldChannel.UndefinedArg.Value : boundaryArg
                                )
                            )
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        try
                        {
                            var handle = (
                                await budget
                                    .WithinAsync(Page.EvaluateHandleAsync(boundary, boundaryArg))
                                    .ConfigureAwait(false)
                            )!;

                            try
                            {
                                report = await budget
                                    .WithinAsync(handle.JsonValueAsync<string>())
                                    .ConfigureAwait(false);
                            }
                            finally
                            {
                                try
                                {
                                    await handle.DisposeAsync().ConfigureAwait(false);
                                }
                                catch (PlaywrightException)
                                {
                                    // Best effort: a page that navigated or closed took the handle with it, and the read's own failure is the one to report.
                                }
                            }
                        }
                        catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
                        {
                            channel!.Activate(Page.MainFrame);
                            report = await budget
                                .WithinAsync(
                                    channel.FrameTextAsync(
                                        Page.MainFrame,
                                        boundary,
                                        boundaryArg is null ? MainWorldChannel.UndefinedArg.Value : boundaryArg
                                    )
                                )
                                .ConfigureAwait(false);
                        }
                    }
                }
                catch (PlaywrightException ex) when (WebErrors.IsSyntaxError(ex))
                {
                    throw new TestException("EVALUATE_FAILED", PageMessage(ex), ex);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    if (_options.BrowserName == BrowserName.Chromium && WebErrors.IsPageUtilityFailure(ex))
                    {
                        // Playwright 1.66's in-page utility script parses arguments with the page's own Array, which a page that deleted or
                        // replaced it breaks. The port's boundary needs no page built-in, so Chromium runs it straight over CDP instead.
                        report = await EvaluateViaCdpAsync(expression, arg, hasArg, budget, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        // A failure of the browser, not of the page code: the page code's own exceptions come back as a result. Unless the
                        // page broke the engine's own in-page code, which is the test's to fix.
                        var pageFailure = await WebErrors
                            .PageScriptFailureAsync(Page, ex, "evaluate", budget.PlaywrightTimeout)
                            .ConfigureAwait(false);
                        throw pageFailure is null ? WebErrors.Translate(ex, "evaluate") : pageFailure;
                    }
                }
                catch (ArgumentException ex)
                {
                    // Playwright cannot carry an argument that is not JSON, such as Infinity or NaN.
                    throw new TestException("INVALID_ARGUMENT", "evaluate argument is not JSON: " + ex.Message, ex);
                }

                return Evaluation.DecodeEvaluation(report);
            });

        // Runs the evaluation boundary in Chromium's main world over CDP, which does not parse its argument with the page's own built-ins.
        private async Task<string?> EvaluateViaCdpAsync(
            string expression,
            object? arg,
            bool hasArg,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var session = await budget.WithinAsync(Page.Context.NewCDPSessionAsync(Page)).ConfigureAwait(false);
                try
                {
                    var global = await budget
                        .WithinAsync(
                            session.SendAsync(
                                "Runtime.evaluate",
                                new Dictionary<string, object> { ["expression"] = "globalThis" }
                            )
                        )
                        .ConfigureAwait(false);
                    var objectId = global!.Value.GetProperty("result").GetProperty("objectId").GetString();
                    var (argument, literal) = CdpArgument(arg, hasArg);
                    var parameters = new Dictionary<string, object>
                    {
                        ["objectId"] = objectId!,
                        ["functionDeclaration"] = Evaluation.CompileEvaluation(expression, hasArg, literal),
                        ["arguments"] = new object[] { new Dictionary<string, object?> { ["value"] = argument } },
                        ["returnByValue"] = true,
                        ["awaitPromise"] = true,
                    };
                    var response = await budget
                        .WithinAsync(session.SendAsync("Runtime.callFunctionOn", parameters))
                        .ConfigureAwait(false);
                    if (response is not { } value)
                    {
                        return null;
                    }

                    if (value.TryGetProperty("exceptionDetails", out var details))
                    {
                        throw new TestException("EVALUATE_FAILED", CdpExceptionMessage(details));
                    }

                    var result = value.GetProperty("result");
                    return
                        result.TryGetProperty("value", out var resultValue)
                        && resultValue.ValueKind is JsonValueKind.String
                        ? resultValue.GetString()
                        : null;
                }
                finally
                {
                    await DetachQuietlyAsync(session).ConfigureAwait(false);
                }
            }
            catch (PlaywrightException ex)
            {
                throw WebErrors.Translate(ex, "evaluate");
            }
        }

        // The argument as the protocol's JSON value, without Playwright's serializer changing property names. Playwright passes one argument
        // even for an evaluation with none, which the page's own code can observe through `arguments.length`.
        // An argument that holds a lone surrogate cannot be written as a value, so it comes back as a literal for the function's source.
        private static (object? Value, string? Literal) CdpArgument(object? arg, bool hasArg)
        {
            if (!hasArg || arg is null)
            {
                return (null, null);
            }

            try
            {
                return Evaluation.LoneSurrogateLiteral(arg) is { } literal
                    ? (null, literal)
                    : (JsonSerializer.SerializeToElement(arg), null);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
            {
                throw new TestException("INVALID_ARGUMENT", "evaluate argument is not JSON: " + ex.Message, ex);
            }
        }

        // What the protocol says of an exception the evaluation boundary itself raised, on one line.
        private static string CdpExceptionMessage(JsonElement details)
        {
            var text =
                details.TryGetProperty("exception", out var exception)
                && exception.TryGetProperty("description", out var description)
                && description.ValueKind is JsonValueKind.String
                    ? description.GetString() ?? string.Empty
                : details.TryGetProperty("text", out var summary) && summary.ValueKind is JsonValueKind.String
                    ? summary.GetString() ?? string.Empty
                : string.Empty;
            var line = text.IndexOf('\n', StringComparison.Ordinal);
            return line < 0 ? text : text[..line];
        }

        // What the page code threw, without the stack Playwright appends or the "Error: " it prefixes to an Error's message.
        private static string PageMessage(PlaywrightException ex)
        {
            var message = WebErrors.SyntaxErrorMessage(ex);
            var stack = message.IndexOf("\n    at ", StringComparison.Ordinal);
            if (stack >= 0)
            {
                message = message[..stack];
            }

            return message.StartsWith("Error: ", StringComparison.Ordinal) ? message["Error: ".Length..] : message;
        }

        public Task<BrowserResponse> WaitForResponseAsync(
            Func<BrowserResponse, Task<bool>> matches,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => GuardAsync("waitForResponse", cancellationToken, async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    // Before the first page exists, the wait listens on the context, which needs no page and
                    // starts listening in this call, so a navigation started right after it cannot get ahead.
                    var viewed = new Dictionary<IResponse, BrowserResponse>(ReferenceEqualityComparer.Instance);
                    // The context, so the wait hears every tab, the ones the app opens in the background too, from before the first page exists.
                    var context = RequireContext();
                    var response = await WaitForNetworkAsync<IResponse>(
                            "Response",
                            listener => context.Response += listener,
                            listener => context.Response -= listener,
                            async candidate =>
                                Network.OfPage(candidate.Request)
                                && await matches(ViewOf(candidate)).ConfigureAwait(false),
                            timeout,
                            cancellationToken
                        )
                        .ConfigureAwait(false);

                    // Started now, while the browser still holds the body, and awaited
                    // only by the caller's body read on a budget of its own: the timeout
                    // bounds the match, never a body still streaming in behind headers
                    // that already arrived.
                    var view = ViewOf(response);
                    view.StartBody?.Invoke();
                    return view;

                    // The view a predicate saw is the one the wait returns, so a body read it started goes on.
                    BrowserResponse ViewOf(IResponse candidate)
                    {
                        lock (viewed)
                        {
                            if (!viewed.TryGetValue(candidate, out var view))
                            {
                                view = ResponseView(candidate);
                                viewed[candidate] = view;
                            }

                            return view;
                        }
                    }
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "waitForResponse");
                }
            });

        public Task<WebRequest> WaitForRequestAsync(
            Func<WebRequest, Task<bool>> matches,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => GuardAsync("waitForRequest", cancellationToken, async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var context = RequireContext();
                    var request = await WaitForNetworkAsync<IRequest>(
                            "Request",
                            listener => context.Request += listener,
                            listener => context.Request -= listener,
                            async candidate =>
                                Network.OfPage(candidate) && await matches(ViewOf(candidate)).ConfigureAwait(false),
                            timeout,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                    return ViewOf(request);

                    WebRequest ViewOf(IRequest candidate) => _requestViews.GetValue(candidate, Network.RequestView);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "waitForRequest");
                }
            });

        private void NoteRouteContinue(IRequest request)
        {
            if (_requestViews.TryGetValue(request, out var announced))
            {
                announced.Assign(Network.RequestView(request));
            }
        }

        /// <summary>
        /// The <see cref="BrowserResponse"/> over a response a wait saw. Its body read starts when first asked for, through
        /// <see cref="BrowserResponse.StartBody"/>, so a predicate that never reads it does not pay for the read.
        /// </summary>
        private static BrowserResponse ResponseView(IResponse response)
        {
            var read = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var started = 0;
            return new BrowserResponse
            {
                Url = response.Url,
                Status = response.Status,
                StatusText = response.StatusText,
                Headers = response.Headers,
                Request = Network.RequestView(response.Request),
                Body = AsText(read.Task),
                BodyBytes = read.Task,
                StartBody = () =>
                {
                    if (Interlocked.Exchange(ref started, 1) == 0)
                    {
                        ReadResponseBodyAsync("waitForResponse", response.BodyAsync, () => response.Request.Failure)
                            .ContinueWith(
                                done =>
                                {
                                    if (done.IsFaulted)
                                    {
                                        read.TrySetException(done.Exception!.InnerExceptions);
                                    }
                                    else if (done.IsCanceled)
                                    {
                                        read.TrySetCanceled();
                                    }
                                    else
                                    {
                                        read.TrySetResult(done.Result);
                                    }
                                },
                                CancellationToken.None,
                                TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default
                            );
                    }
                },
            };
        }

        /// <summary>
        /// Waits for the first <typeparamref name="T"/> a network event reports that <paramref name="matches"/> accepts (upstream
        /// hands the predicate to Playwright's waiter, whose .NET predicate cannot be async). The listener is attached in this call and
        /// detached when the wait ends. What the predicate throws ends the wait, untranslated; a predicate that fails after the wait
        /// ended cannot replace its outcome. .NET-only: Playwright for .NET has no asynchronous predicate overload.
        /// </summary>
        private static async Task<T> WaitForNetworkAsync<T>(
            string eventName,
            Action<EventHandler<T>> subscribe,
            Action<EventHandler<T>> unsubscribe,
            Func<T, Task<bool>> matches,
            TimeSpan timeout,
            CancellationToken cancellationToken
        )
        {
            var found = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task EvaluateAsync(T candidate)
            {
                try
                {
                    if (!found.Task.IsCompleted && await matches(candidate).ConfigureAwait(false))
                    {
                        found.TrySetResult(candidate);
                    }
                }
                catch (Exception ex)
                {
                    found.TrySetException(ex);
                }
            }

            // Run inline, in event order: a synchronous predicate finishes before the next event, so it is never called after the match.
            EventHandler<T> listener = (_, candidate) => _ = EvaluateAsync(candidate);
            subscribe(listener);
            try
            {
                return await found.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException(
                    $"Timeout {timeout.TotalMilliseconds}ms exceeded while waiting for event \"{eventName}\""
                );
            }
            finally
            {
                unsubscribe(listener);
            }
        }

        public Task RouteAsync(
            Func<string, bool> matches,
            Func<IBrowserRoute, Task> handler,
            CancellationToken cancellationToken
        ) =>
            GuardAsync("route", cancellationToken, () =>
                Budget("route", cancellationToken).WithinAsync(AddRouteAsync(matches, handler, cancellationToken))
            );

        // Bounded as a whole: a call abandoned at the deadline keeps its entry, as upstream's surface.route does, so an unroute
        // still finds a route the browser takes late.
        private async Task AddRouteAsync(
            Func<string, bool> matches,
            Func<IBrowserRoute, Task> handler,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = RequireContext();
            ThrowIfAnyCrashed();
            // Tracked so the attempt end waits for a handler still running and reports what it fails with.
            Func<IRoute, Task> playwrightHandler = route =>
            {
                var work = HandleRouteAsync(route, handler);
                _handlers.Track("route", work);
                return work;
            };
            // Listed before the context takes it, so a route spent at once (`times`) finds its entry to remove.
            lock (_routes)
            {
                _routes.Add((matches, playwrightHandler, handler));
            }

            try
            {
                await Network.RedirectHeaders.AttachAsync(context).ConfigureAwait(false);
                await context.RouteAsync(matches, playwrightHandler).ConfigureAwait(false);
            }
            catch
            {
                lock (_routes)
                {
                    _routes.RemoveAll(stored => stored.Handler == handler);
                }

                throw;
            }
        }

        public Task UnrouteAsync(Func<IBrowserRoute, Task> handler, CancellationToken cancellationToken) =>
            GuardAsync("unroute", cancellationToken, () =>
                Budget("unroute", cancellationToken).WithinAsync(RemoveRouteAsync(handler, cancellationToken))
            );

        private async Task RemoveRouteAsync(Func<IBrowserRoute, Task> handler, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = RequireContext();
            ThrowIfAnyCrashed();
            Func<string, bool> matches;
            Func<IRoute, Task> playwrightHandler;
            int index;
            lock (_routes)
            {
                index = _routes.FindIndex(stored => stored.Handler == handler);
                if (index == -1)
                {
                    return;
                }

                (matches, playwrightHandler, _) = _routes[index];
                _routes.RemoveAt(index);
            }

            try
            {
                await context.UnrouteAsync(matches, playwrightHandler).ConfigureAwait(false);
            }
            catch
            {
                // The context still holds the route, so it stays listed for a later unroute and for replay (upstream splices after `surface.unroute` succeeds).
                lock (_routes)
                {
                    _routes.Insert(Math.Min(index, _routes.Count), (matches, playwrightHandler, handler));
                }

                throw;
            }
        }

        public Task<Action> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_dialogs.Add(handler));
        }

        /// <summary>
        /// Reserves one artifact path under the attempt directory: a per-attempt counter keeps names unique, the label keeps them
        /// readable (upstream's <c>artifactPath</c>).
        /// </summary>
        internal (string Relative, string Absolute) ArtifactPath(string folder, string? label, string extension)
        {
            var root = ArtifactsDir
                ?? throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    "artifacts need the attempt's artifact directory; start the session with EngineStartOptions.ArtifactsDir"
                );
            var counter = Interlocked.Increment(ref _artifactCounter);
            var name =
                counter.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)
                + (label is null ? "" : "-" + WebSupport.SanitizeFilename(label))
                + extension;
            var relative = folder + "/" + name;
            var absolute = Path.Combine(root, folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            return (relative, absolute);
        }

        private static bool TryDeleteDirectory(string directory)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>Deletes the files the test's downloads were saved to; the report keeps its own copies.</summary>
        private void DeleteDownloads()
        {
            string? scratch;
            lock (_downloadGate)
            {
                scratch = _downloadScratch;
                _downloadScratch = null;
            }

            if (scratch is null)
            {
                return;
            }

            // A file the test still holds open stays for the system's temp cleanup.
            _ = TryDeleteDirectory(scratch);
        }

        /// <summary>
        /// Reserves the file a download is saved to: the test's own, under a folder of this session that is deleted when the context closes.
        /// The page chose the suggested name, so it is sanitized to a plain filename.
        /// </summary>
        private string DownloadFile(string suggested)
        {
            string directory;
            lock (_downloadGate)
            {
                _downloadScratch ??= Directory.CreateTempSubdirectory("e2e-downloads-").FullName;
                directory = Path.Combine(
                    _downloadScratch,
                    Interlocked
                        .Increment(ref _artifactCounter)
                        .ToString("D3", System.Globalization.CultureInfo.InvariantCulture)
                );
            }

            Directory.CreateDirectory(directory);
            var name = WebSupport.SanitizeFilename(suggested);
            return Path.Combine(directory, name.Trim('.').Length == 0 ? "download" : name);
        }

        public async Task<BrowserDownload> WaitForDownloadAsync(
            Func<Task> trigger,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            (
                await GuardAsync("download", cancellationToken, () =>
                        CollectDownloadsAsync(trigger, 1, timeout, "context.waitForDownload", cancellationToken)
                    )
                    .ConfigureAwait(false)
            )[0];

        public Task<IReadOnlyList<BrowserDownload>> WaitForDownloadsAsync(
            Func<Task> trigger,
            int count,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            GuardAsync("download", cancellationToken, () =>
                CollectDownloadsAsync(trigger, count, timeout, "context.waitForDownloads", cancellationToken)
            );

        /// <summary>
        /// Runs <paramref name="trigger"/> once and saves the first <paramref name="count"/> downloads it starts, in start order (upstream's
        /// <c>collectDownloads</c>). One budget bounds the start, completion and save of every file; on failure the unfinished downloads are
        /// canceled and the listener is gone, so late work saves nothing more.
        /// </summary>
        private async Task<IReadOnlyList<BrowserDownload>> CollectDownloadsAsync(
            Func<Task> trigger,
            int count,
            TimeSpan timeout,
            string api,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var budget = Budget("download", cancellationToken, timeout);
            var waitMs = (long)budget.PlaywrightTimeout;
            using var scope = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var started = new List<IDownload>();
            var allStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Exception? triggerFailure = null;
            long? triggerMs = null;
            var closed = false;
            var finished = false;
            Action? stopListening = null;
            EventHandler<IDownload>? onDownload = null;

            int StartedCount()
            {
                lock (started)
                {
                    return started.Count;
                }
            }

            TestException TimedOut(Exception inner) =>
                new(
                    "ACTION_FAILED",
                    triggerMs is null ? $"{api} exceeded its timeout of {waitMs}ms"
                        : StartedCount() < count
                            ? $"{(count == 1 ? "no download" : $"{StartedCount()} of {count} downloads")} started within {waitMs}ms; the trigger resolved after {triggerMs}ms"
                        : $"{(count == 1 ? "the download" : $"{count} downloads")} did not finish within {waitMs}ms",
                    inner
                );

            async Task RunTriggerAsync()
            {
                var begun = _seams.Clock.GetTimestamp();
                try
                {
                    await trigger().ConfigureAwait(false);
                }
                catch (Exception cause)
                {
                    triggerFailure = cause;
                    throw;
                }

                triggerMs = (long)_seams.Clock.GetElapsedTime(begun).TotalMilliseconds;
            }

            try
            {
                var remote = _lease?.Downloads();
                if (remote is not null)
                {
                    await budget
                        .WithinAsync(Downloads.SaveDownloadsToAsync(RequireContext(), remote.Dir, scope.Token))
                        .ConfigureAwait(false);
                }

                budget.ThrowIfExpired();
                onDownload = (_, download) =>
                {
                    lock (started)
                    {
                        if (closed || started.Count == count)
                        {
                            return;
                        }

                        started.Add(download);
                        if (started.Count == count)
                        {
                            allStarted.TrySetResult();
                        }
                    }
                };
                stopListening = Downloads.OnDownloads(RequireContext(), onDownload);
                var running = RunTriggerAsync();

                // A trigger abandoned at the deadline that fails later is already reported as the timeout.
                ObserveFault(running);
                await budget.WithinAsync(running).ConfigureAwait(false);
                await budget.WithinAsync(allStarted.Task).ConfigureAwait(false);
                IDownload[] snapshot;
                lock (started)
                {
                    snapshot = [.. started];
                }

                var files = new List<BrowserDownload>();
                foreach (var download in snapshot)
                {
                    var suggested = download.SuggestedFilename;
                    var absolute = DownloadFile(suggested);
                    var save = remote is null
                        ? Downloads.SaveLocallyAsync(download, absolute, _lease?.UnservedDownloads())
                        : Downloads.SaveFromBrowserAsync(download, remote, absolute, scope.Token);

                    // An abandoned save that fails later is already reported as the timeout.
                    ObserveFault(save);
                    await budget.WithinAsync(save).ConfigureAwait(false);

                    // The attempt keeps a copy of each finished download (upstream's `download` engine event, with the saved
                    // file's path in place of its `Blob`): reported only once the save is whole, within the same budget, so a
                    // download whose save never finished is never reported.
                    if (_download is { } report)
                    {
                        var reported = report(new EngineDownload(absolute, suggested));
                        ObserveFault(reported);
                        await budget.WithinAsync(reported).ConfigureAwait(false);
                    }

                    files.Add(new BrowserDownload { Path = absolute, SuggestedFilename = suggested });
                }

                finished = true;
                return files;
            }
            catch (Exception cause) when (triggerFailure is not null && ReferenceEquals(cause, triggerFailure))
            {
                // The trigger is test code, so its errors keep their original classification.
                throw;
            }
            catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout)
            {
                throw TimedOut(ex);
            }
            catch (Exception cause) when (WebErrors.IsPlaywright(cause))
            {
                throw WebErrors.Translate(cause, "download");
            }
            finally
            {
                // The owner closes even when a trigger never settles; late work cannot start another save.
                lock (started)
                {
                    closed = true;
                }

                try
                {
                    await scope.CancelAsync().ConfigureAwait(false);
                }
                finally
                {
                    stopListening?.Invoke();

                    if (!finished)
                    {
                        IDownload[] unfinished;
                        lock (started)
                        {
                            unfinished = [.. started];
                        }

                        foreach (var download in unfinished)
                        {
                            _ = CancelQuietlyAsync(download);
                        }
                    }
                }
            }
        }

        /// <summary>Observes the failure of a task the caller abandoned, which the caller already reported as a timeout.</summary>
        private static void ObserveFault(Task task) =>
            _ = task.ContinueWith(
                static finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );

        private static async Task CancelQuietlyAsync(IDownload download)
        {
            try
            {
                await download.CancelAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The download already finished or its page is gone.
            }
        }

        public Task<IReadOnlyList<BrowserCookie>> GetCookiesAsync(
            IReadOnlyList<string>? urls,
            CancellationToken cancellationToken
        ) => GuardAsync("cookies", cancellationToken, () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Budget("cookies", cancellationToken)
                    .WithinAsync(
                        IsChromium
                            ? GetCookiesOverCdpAsync(urls, cancellationToken)
                            : GetCookiesOverProtocolAsync(urls, cancellationToken)
                    );
            });

        public Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken) =>
            GuardAsync("setCookies", cancellationToken, () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(cookies);
                var budget = Budget("setCookies", cancellationToken);
                return budget.WithinAsync(
                    IsChromium
                        ? SetCookiesOverCdpAsync(cookies, budget, cancellationToken)
                        : SetCookiesOverProtocolAsync(cookies)
                );
            });

        public Task ClearCookiesAsync(CookieFilter? options, CancellationToken cancellationToken) =>
            GuardAsync("clearCookies", cancellationToken, () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var budget = Budget("clearCookies", cancellationToken);
                // A filter with no field set clears everything, as no filter does (upstream's clearCookies).
                var filtered = options is { Name: not null } or { Domain: not null } or { Path: not null };
                return budget.WithinAsync(
                    filtered && IsChromium
                        ? ClearCookiesOverCdpAsync(options!, budget, cancellationToken)
                        : RequireContext().ClearCookiesAsync(options is null ? null : ClearOptions(options))
                );
            });

        public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken) =>
            SetViewportAsync(width, height, OperationContext.Test, cancellationToken);

        /// <summary><see cref="SetViewportAsync(int, int, CancellationToken)"/> within <paramref name="context"/>'s timeout: the viewport change upstream's <c>resize</c> bounds by its guard.</summary>
        public Task SetViewportAsync(
            int width,
            int height,
            OperationContext context,
            CancellationToken cancellationToken
        ) => GuardAsync("setViewport", cancellationToken, async () =>
            {
                if (width < 0 || height < 0)
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        "context.setViewport needs whole, non-negative pixels, got "
                            + width.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + "x"
                            + height.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    );
                }

                var budget = Budget("setViewport", cancellationToken, context.Timeout);
                var next = new ViewportSize { Width = width, Height = height };
                var request = Interlocked.Increment(ref _viewportRequests);
                var shown = _page;
                if (shown is not null)
                {
                    await budget.WithinAsync(SetViewportAsync(shown, width, height, budget)).ConfigureAwait(false);
                }

                // Kept only once the browser took it, so a refused size leaves the one before. A later call that already saved wins.
                lock (_pageLock)
                {
                    if (request < _viewportSaved)
                    {
                        return;
                    }

                    _viewportSaved = request;
                    _viewport = next;
                }

                // A later call sizes the shown tab itself: this one's size must not land after it.
                if (_page is { } current && current != shown)
                {
                    await budget
                        .WithinAsync(
                            SetViewportAsync(current, width, height, budget, superseded: () =>
                                request != Volatile.Read(ref _viewportRequests)
                            )
                        )
                        .ConfigureAwait(false);
                }

                // The size is the attempt's: a tab in the background is sized now when a call names it, and the others when shown or named.
                if (context.Screen is not null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await ReadyTargetAsync(context.Screen, false, context.Timeout, "setViewport", cancellationToken)
                        .ConfigureAwait(false);
                }
            });

        public Task EmulateMediaAsync(WebMedia media, CancellationToken cancellationToken) =>
            GuardAsync("emulateMedia", cancellationToken, async () =>
            {
                ArgumentNullException.ThrowIfNull(media);
                var context = RequireContext();
                ThrowIfAnyCrashed();
                var budget = Budget("emulateMedia", cancellationToken);

                // Merged before the first await, so a second call made meanwhile builds on this one instead of the old value.
                var merged = _media = _media.Merge(media);
                try
                {
                    if (_page is { IsClosed: false } page)
                    {
                        await budget.WithinAsync(page.EmulateMediaAsync(merged.ToPageOptions())).ConfigureAwait(false);
                    }

                    await EmulateOnOthersAsync(context, _page, other =>
                            budget.WithinAsync(other.EmulateMediaAsync(merged.ToPageOptions()))
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "emulateMedia");
                }
            });

        /// <summary>
        /// Whether a navigation that just failed ran on a live browser a test holds offline. A browser that dropped or a page
        /// that closed is an engine fault whatever the network state (upstream's <c>AttemptSession.navigatedOffline</c>).
        /// </summary>
        internal bool NavigatedOffline(IPage? page = null)
        {
            if (!_offline || _failure is not null || _context is null || _disposed)
            {
                return false;
            }

            return _browser.IsConnected && (page ?? _page) is { IsClosed: false };
        }

        /// <summary>Cuts or restores the network of every tab and service worker of the attempt's context, and of each one opened after (upstream's <c>AttemptSession.setOffline</c>).</summary>
        [SlopwatchSuppress(
            "SW003",
            "A cancelled or timed-out gate waiter releases the gate only if it acquired it; the cancellation has no failure of its own"
        )]
        public Task SetOfflineAsync(bool offline, CancellationToken cancellationToken) =>
            GuardAsync("setNetwork", cancellationToken, async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfAnyCrashed();
                var budget = Budget("setNetwork", cancellationToken);
                // Gate admission is part of the operation's deadline: a timed-out waiter is cancelled, never acquiring later.
                Task? admission = null;
                using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                try
                {
                    admission = _networkGate.WaitAsync(cancel.Token);
                    await budget.WithinAsync(admission).ConfigureAwait(false);
                }
                catch
                {
                    await cancel.CancelAsync().ConfigureAwait(false);
                    if (admission is not null)
                    {
                        try
                        {
                            await admission.ConfigureAwait(false);
                            _networkGate.Release();
                        }
                        catch (OperationCanceledException)
                        {
                            // The cancelled wait never acquired the gate.
                        }
                    }

                    throw;
                }

                // Recorded only once admitted, and held through the dispatched update, so a cancelled queued toggle changes nothing.
                _offline = offline;
                Task changing;
                try
                {
                    changing = AppLog.SetContextOfflineAsync(RequireContext(), offline);
                }
                catch
                {
                    _networkGate.Release();
                    throw;
                }

                _ = changing.ContinueWith(
                    static (done, state) =>
                    {
                        _ = done.Exception;
                        ((SemaphoreSlim)state!).Release();
                    },
                    _networkGate,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                try
                {
                    await budget.WithinAsync(changing).ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "setNetwork");
                }
            });

        /// <summary>
        /// Runs <paramref name="emulate"/> on every open tab but the attempt's own. A tab the app closes
        /// meanwhile fails its own call only; an error on a tab still open propagates.
        /// </summary>
        private static Task EmulateOnOthersAsync(IBrowserContext context, IPage? own, Func<IPage, Task> emulate)
        {
            return Task.WhenAll(
                context
                    .Pages.Where(page => page != own && !page.IsClosed)
                    .Select(async page =>
                    {
                        try
                        {
                            await emulate(page).ConfigureAwait(false);
                        }
                        catch (Exception) when (page.IsClosed) { }
                    })
            );
        }

        // Sets the attempt's media features on a page before it shows anything; a page with none set keeps the browser's own.
        private Task ApplyMediaAsync(IPage page) =>
            _media.IsEmpty ? Task.CompletedTask : page.EmulateMediaAsync(_media.ToPageOptions());

        private async Task SetViewportAsync(
            IPage page,
            int width,
            int height,
            OperationBudget? budget = null,
            Func<bool>? superseded = null
        )
        {
            var bound = ViewportBound(budget);
            var token = budget?.CancellationToken ?? CancellationToken.None;
            if (!await _windowBoundsGate.WaitAsync(bound, token).ConfigureAwait(false))
            {
                throw ViewportTimeout();
            }

            Task? sizing = null;
            try
            {
                budget?.ThrowIfExpired();
                // Asked under the gate, so a later write either ran already or runs after this one.
                if (superseded?.Invoke() == true)
                {
                    _windowBoundsGate.Release();
                    return;
                }

                var revision = NextViewportRevision(page);
                var write = page.SetViewportSizeAsync(width, height);
                using var writeLimit = CancellationTokenSource.CreateLinkedTokenSource(token);
                writeLimit.CancelAfter(bound);
                try
                {
                    await write.WaitAsync(writeLimit.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    // Playwright's viewport write has no timeout. Invalidate it before releasing the gate: a later revision
                    // wins, and this abandoned write must not size the window or notify the page when it completes late.
                    InvalidateViewportRevision(page, revision);
                    _ = RecoverWhenSettledAsync(page, write);
                    throw ViewportTimeout();
                }

                if (!IsCurrentViewportRevision(page, revision))
                {
                    _windowBoundsGate.Release();
                    return;
                }

                if ((_options.Connect is null && _options.Browser is null) || page.ViewportSize is null)
                {
                    _windowBoundsGate.Release();
                    return;
                }

                sizing = SizeWindowLockedAsync(page, SizeWindowBound(budget), notify: true);
                await sizing.ConfigureAwait(false);
            }
            catch
            {
                if (sizing is null)
                {
                    _windowBoundsGate.Release();
                }

                throw;
            }
        }

        // Upstream's sizeWindow. Playwright takes a browser it did not launch for a headed one, and adds a window frame to the
        // viewport, so a headless remote's window is sized again here. A browser this engine launched is already right.
        private async Task SizeWindowAsync(IPage page, OperationBudget? budget = null)
        {
            if ((_options.Connect is null && _options.Browser is null) || page.ViewportSize is null)
            {
                return;
            }

            var bound = SizeWindowBound(budget);
            if (
                !await _windowBoundsGate
                    .WaitAsync(bound, budget?.CancellationToken ?? CancellationToken.None)
                    .ConfigureAwait(false)
            )
            {
                return;
            }

            await SizeWindowLockedAsync(page, bound, notify: true).ConfigureAwait(false);
        }

        // Runs under the gate and releases it once the bounded sizing, including its CDP session attach, really ends.
        private async Task SizeWindowLockedAsync(IPage page, TimeSpan bound, bool notify)
        {
            var limit = new CancellationTokenSource(bound);
            var token = limit.Token;
            var attached = false;
            try
            {
                var sizing = SendWindowBoundsAsync(page, token, notify);
                _ = sizing.ContinueWith(
                    static (done, state) =>
                    {
                        var (gate, timeout) = ((SemaphoreSlim, CancellationTokenSource))state!;
                        _ = done.Exception;
                        timeout.Dispose();
                        gate.Release();
                    },
                    (_windowBoundsGate, limit),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                attached = true;
                if (sizing.IsCompleted)
                {
                    await sizing.ConfigureAwait(false);
                }
                else
                {
                    await sizing.WaitAsync(token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }
            catch when (!attached)
            {
                limit.Dispose();
                _windowBoundsGate.Release();
                throw;
            }
        }

        // An abandoned Playwright viewport write can still finish later and leave its metrics cache stale. Once it
        // settles, reapply the current viewport and correct the window again, bounded, so a late completion has no effect.
        private async Task RecoverWhenSettledAsync(IPage page, Task write)
        {
            try
            {
                await write.ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;
            }

            await RecoverViewportAsync(page).ConfigureAwait(false);
        }

        [SlopwatchSuppress("SW003", "Recovering an abandoned viewport write is best effort, background work")]
        private async Task RecoverViewportAsync(IPage page)
        {
            var bound = ViewportBound(null) + MaxSizeWindowWait;
            Task? sizing = null;
            try
            {
                if (!await _windowBoundsGate.WaitAsync(bound, CancellationToken.None).ConfigureAwait(false))
                {
                    return;
                }

                if (page.IsClosed || page.ViewportSize is not { } current)
                {
                    _windowBoundsGate.Release();
                    return;
                }

                var write = page.SetViewportSizeAsync(current.Width, current.Height);
                using var limit = new CancellationTokenSource(bound);
                try
                {
                    await write.WaitAsync(limit.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    _windowBoundsGate.Release();
                    if (write.IsCompleted)
                    {
                        _ = write.Exception;
                    }
                    else
                    {
                        _ = RecoverWhenSettledAsync(page, write);
                    }

                    return;
                }

                if ((_options.Connect is null && _options.Browser is null) || page.ViewportSize is null)
                {
                    _windowBoundsGate.Release();
                    return;
                }

                sizing = SizeWindowLockedAsync(page, SizeWindowBound(null), notify: false);
                await sizing.ConfigureAwait(false);
            }
            catch (Exception)
            {
                if (sizing is null)
                {
                    _windowBoundsGate.Release();
                }
            }
        }

        private TimeSpan ViewportBound(OperationBudget? budget)
        {
            if (budget is not null)
            {
                return budget.Left > TimeSpan.Zero ? budget.Left : TimeSpan.FromMilliseconds(1);
            }

            return _actionTimeout > TimeSpan.Zero ? _actionTimeout : MaxSizeWindowWait;
        }

        private static EngineException ViewportTimeout() =>
            new(EngineErrorCodes.OperationTimeout, "setViewport timed out", retryable: false);

        private long NextViewportRevision(IPage page) =>
            ++_viewportRevisions.GetValue(page, static _ => new ViewportRevision()).Value;

        private void InvalidateViewportRevision(IPage page, long revision)
        {
            var version = _viewportRevisions.GetValue(page, static _ => new ViewportRevision());
            if (version.Value == revision)
            {
                version.Value++;
            }
        }

        private bool IsCurrentViewportRevision(IPage page, long revision) =>
            _viewportRevisions.TryGetValue(page, out var version) && version.Value == revision;

        private sealed class ViewportRevision
        {
            public long Value;
        }

        private TimeSpan SizeWindowBound(OperationBudget? budget)
        {
            // The window's size is cosmetic, so a slow browser gets less than the call that sets the viewport has.
            var bound =
                _actionTimeout > TimeSpan.Zero && _actionTimeout / 2 < MaxSizeWindowWait
                    ? _actionTimeout / 2
                    : MaxSizeWindowWait;

            // Nor more than half of what a call with its own deadline has left.
            if (budget is not null && budget.Left / 2 < bound)
            {
                bound = budget.Left / 2;
            }

            return bound;
        }

        [SlopwatchSuppress(
            "SW003",
            "Sizing the window is best effort, as upstream has it: the viewport is already set"
        )]
        private async Task SendWindowBoundsAsync(IPage page, CancellationToken limit, bool notify)
        {
            IJSHandle? documentWindow = null;
            try
            {
                var sessionTask = page.Context.NewCDPSessionAsync(page);
                ICDPSession session;
                try
                {
                    session = await sessionTask.WaitAsync(limit).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (limit.IsCancellationRequested)
                {
                    // A session that attaches after abandonment still needs detaching, and no bounds are written.
                    _ = sessionTask.ContinueWith(
                        static done =>
                        {
                            if (done.IsCompletedSuccessfully)
                            {
                                _ = DetachQuietlyAsync(done.Result);
                            }
                            else
                            {
                                _ = done.Exception;
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                    return;
                }

                try
                {
                    var version = (
                        await session.SendAsync("Browser.getVersion").WaitAsync(limit).ConfigureAwait(false)
                    )!.Value;
                    if (
                        !version
                            .GetProperty("userAgent")
                            .GetString()!
                            .Contains("HeadlessChrome", StringComparison.Ordinal)
                    )
                    {
                        return;
                    }

                    var window = (
                        await session.SendAsync("Browser.getWindowForTarget").WaitAsync(limit).ConfigureAwait(false)
                    )!.Value;
                    var bounds = window.GetProperty("bounds");
                    if (page.ViewportSize is not { } wanted)
                    {
                        return;
                    }

                    if (
                        bounds.GetProperty("width").GetInt32() == wanted.Width
                        && bounds.GetProperty("height").GetInt32() == wanted.Height
                    )
                    {
                        return;
                    }

                    if (notify)
                    {
                        // Taken before the bounds write, so a navigation that finishes while it is pending detaches the
                        // handle and the notification never reaches the document loaded after the viewport change.
                        var handle = page.EvaluateHandleAsync("() => window");
                        try
                        {
                            documentWindow = await handle.WaitAsync(limit).ConfigureAwait(false);
                        }
                        catch (Exception)
                        {
                            WebSupport.DisposeWhenSettled(handle);
                            limit.ThrowIfCancellationRequested();
                        }
                    }

                    limit.ThrowIfCancellationRequested();
                    var sent = session.SendAsync(
                        "Browser.setWindowBounds",
                        new Dictionary<string, object>
                        {
                            ["windowId"] = window.GetProperty("windowId").GetInt32(),
                            ["bounds"] = new Dictionary<string, object>
                            {
                                ["width"] = wanted.Width,
                                ["height"] = wanted.Height,
                            },
                        }
                    );

                    // Waited out so the gate cannot pass to another sizing while this write is still in flight.
                    await sent.WaitAsync(MaxSizeWindowWait).ConfigureAwait(false);
                    limit.ThrowIfCancellationRequested();
                    if (documentWindow is not null)
                    {
                        // Playwright applies the framed bounds and the page metrics together, so the page's resize
                        // event fires before the correction. One more once the window matches lets a resize listener
                        // read the corrected outer size, as upstream's listener does when it sizes the window before
                        // the metrics.
                        await documentWindow
                            .EvaluateAsync("win => win.dispatchEvent(new Event('resize'))")
                            .WaitAsync(limit)
                            .ConfigureAwait(false);
                    }
                }
                finally
                {
                    if (documentWindow is not null)
                    {
                        WebSupport.DisposeQuietly(documentWindow);
                    }

                    // Not awaited: the detach of a page that holds a paused request does not answer.
                    _ = DetachQuietlyAsync(session);
                }
            }
            catch (Exception)
            {
                // As upstream has it: the viewport is already set.
            }
        }

        // A tab the app opens itself follows a test's change too, on a persistent context as well, where the engine sets no context options.
        // Playwright emulates per page, so a test's change reaches it once it exists: its scripts may read the context's configured values
        // until then. A tab the attempt opens awaits the same work in NewPageAsync; a tab the app opens is not awaited.
        private void WatchPage(IPage page)
        {
            var applied = Task.WhenAll(ApplyMediaAsync(page), SizeWindowAsync(page));
            _emulated.AddOrUpdate(page, applied);
            _ = applied.ContinueWith(
                static task => task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            Orphaned(page);
        }

        public Task AddInitScriptAsync(string source, CancellationToken cancellationToken) =>
            GuardAsync("addInitScript", cancellationToken, async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var context = RequireContext();
                ThrowIfAnyCrashed();
                var budget = Budget("addInitScript", cancellationToken);
                // Logged before the call, as upstream's surface.addInitScript does, so a clock call that is still running orders after it.
                _documentSetup.Add(new DocumentSetup(source, null));
                await budget.WithinAsync(context.AddInitScriptAsync(source)).ConfigureAwait(false);
            });

        /// <summary>
        /// Runs one clock call on the current context and logs it for a context that replaces this one (upstream's <c>surface.clock</c>,
        /// inside <c>runClock</c>'s guard). The caller compares a <c>pauseAt</c> with <see cref="ClockNowAsync"/> first: Playwright logs a
        /// call for the next documents before it runs it, so a time it refused would still move them. The call is logged whether it succeeds or fails, and a
        /// replacement context replays what a new document would. The attempt counts as using the clock from the start of the call:
        /// Playwright installs the clock before a call can fail. The log is the one this attempt started with, so a call that resolves
        /// after its step timed out never reaches the next attempt's.
        /// </summary>
        public async Task ClockAsync(ClockCall call, CancellationToken cancellationToken)
        {
            var label = "context.clock." + call.Name;
            {
                var budget = Budget(label, cancellationToken);
                try
                {
                    var setup = _documentSetup;
                    var context = RequireContext();
                    ThrowIfAnyCrashed();
                    _clockState.Used = true;
                    try
                    {
                        await budget
                            .WithinAsync(WebClock.ApplyClockCallAsync(context, call, cancellationToken))
                            .ConfigureAwait(false);
                    }
                    finally
                    {
                        _clockModel.Apply(call);
                        setup.Add(new DocumentSetup(null, call));
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw WebClock.TranslateClockError(ex, label, call.Method);
                }
            }
        }

        /// <summary>
        /// The latest time a page clock of the current context reads, across every frame, or null when none has one yet. Playwright runs a
        /// call in every frame and fails it when one frame refuses, so the latest decides (upstream's <c>surface.clockNow</c>).
        /// </summary>
        public async Task<double?> ClockNowAsync(CancellationToken cancellationToken)
        {
            var budget = Budget("context.clock.pauseAt", cancellationToken);
            try
            {
                return await budget.WithinAsync(ClockNowCoreAsync()).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw WebClock.TranslateClockError(ex, "context.clock.pauseAt", ClockMethod.PauseAt);
            }
        }

        // Reads the clock of every frame of the current context.
        private async Task<double?> ClockNowCoreAsync()
        {
            var frames = RequireContext().Pages.Where(page => !Crashed(page)).SelectMany(page => page.Frames).ToArray();

            // A frame that detaches or navigates while it is read has no clock to compare with.
            var times = await Task.WhenAll(
                    frames.Select(async frame =>
                    {
                        try
                        {
                            return await WebClock.ReadClockNowAsync(frame).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                        {
                            return null;
                        }
                    })
                )
                .ConfigureAwait(false);
            var read = times.Where(time => time is not null).Select(time => time!.Value).ToArray();
            return read.Length == 0 ? _clockModel.Now : read.Max();
        }

        public Task KeyboardTypeAsync(string text, CancellationToken cancellationToken) =>
            GuardAsync("keyboard.type", cancellationToken, () =>
                InputAsync(() => Page.Keyboard.TypeAsync(text), "keyboard.type", cancellationToken)
            );

        public Task KeyboardDownAsync(string key, CancellationToken cancellationToken) =>
            GuardAsync("keyboard.down", cancellationToken, async () =>
            {
                var page = Page;
                await InputAsync(
                        () => SendKeyAsync("context.keyboard.down", () => page.Keyboard.DownAsync(key)),
                        "keyboard.down " + key,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                WebTouch.RecordKeyDown(page, key);
            });

        public Task KeyboardUpAsync(string key, CancellationToken cancellationToken) =>
            GuardAsync("keyboard.up", cancellationToken, async () =>
            {
                var page = Page;
                await InputAsync(
                        () => SendKeyAsync("context.keyboard.up", () => page.Keyboard.UpAsync(key)),
                        "keyboard.up " + key,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                WebTouch.RecordKeyUp(page, key);
            });

        public Task MouseMoveAsync(float x, float y, CancellationToken cancellationToken) =>
            GuardAsync("mouse.move", cancellationToken, () =>
                InputAsync(() => Page.Mouse.MoveAsync(x, y), "mouse.move", cancellationToken)
            );

        public Task MouseWheelAsync(float deltaX, float deltaY, CancellationToken cancellationToken) =>
            GuardAsync("mouse.wheel", cancellationToken, () =>
                InputAsync(() => Page.Mouse.WheelAsync(deltaX, deltaY), "mouse.wheel", cancellationToken)
            );

        public Task MouseDownAsync(CancellationToken cancellationToken) =>
            GuardAsync("mouse.down", cancellationToken, () =>
                InputAsync(
                    () => PressInputs.Of(Page).SendPressInputAsync(1, () => Page.Mouse.DownAsync()),
                    "mouse.down",
                    cancellationToken
                )
            );

        public Task MouseUpAsync(CancellationToken cancellationToken) =>
            GuardAsync("mouse.up", cancellationToken, () =>
                InputAsync(
                    () => PressInputs.Of(Page).SendPressInputAsync(1, () => Page.Mouse.UpAsync()),
                    "mouse.up",
                    cancellationToken
                )
            );

        /// <summary>Opens a clean context at the current viewport. Its first page opens on the first navigation.</summary>
        public async Task NewContextAsync(string? storageState = null)
        {
            await _networkGate.WaitAsync().ConfigureAwait(false);
            try
            {
                await NewContextCoreAsync(storageState).ConfigureAwait(false);
            }
            finally
            {
                _networkGate.Release();
            }
        }

        private async Task NewContextCoreAsync(string? storageState = null)
        {
            var options = ContextOptions(_options, _viewport, _credentials);
            options.StorageState = storageState;
            var context = await _browser.NewContextAsync(options).ConfigureAwait(false);
            try
            {
                await ConfigureAsync(context).ConfigureAwait(false);
            }
            catch
            {
                // Nothing owns the context yet, and a shared browser outlives this attempt.
                await CloseDroppedAsync(() => context.CloseAsync())
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            _context = context;
        }

        public Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken) =>
            SwipeAsync(swipe, OperationContext.Test, cancellationToken);

        /// <summary><see cref="SwipeAsync(LocatorAction.Swipe, CancellationToken)"/> on the tab <paramref name="context"/> names (<see cref="OperationContext.Screen"/>), else the one shown.</summary>
        public Task SwipeAsync(
            LocatorAction.Swipe swipe,
            OperationContext context,
            CancellationToken cancellationToken
        ) => OnTabAsync(context, () => SwipeOnTabAsync(swipe, cancellationToken), cancellationToken: cancellationToken);

        private Task SwipeOnTabAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken) =>
            ActedAsync(cancellationToken, () => GuardAsync("scroll", cancellationToken, async () =>
                {
                    var page = Page;
                    ThrowIfCrashed(page);
                    RequireObservation();
                    var budget = Budget("scroll", cancellationToken);
                    try
                    {
                        await UnlessCrashedAsync(
                                page,
                                budget.WithinAsync(
                                    _options.Touchscreen == true
                                        ? WebTouch.SwipeViewportAsync(page, swipe, budget, () => _dialogs.HasOpenDialog)
                                        : PerformViewportSwipeAsync(swipe, budget, cancellationToken)
                                ),
                                "scroll"
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(page))
                    {
                        throw WebErrors.PageCrashedWhileSent("scroll", ex);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                    {
                        throw WebErrors.NavigationStaleOr(ex, "scroll");
                    }
                    catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout)
                    {
                        // As upstream's viewport swipe, a scroll the deadline cut off may have moved the page.
                        throw WebErrors.ClassifyAction(ex, swipe, sent: budget.Sent);
                    }
                }));

        /// <summary>
        /// <see cref="LocatorAction.ScrollTo"/> on the screen, upstream's <c>perform(root, scrollTo)</c>: scrolls the page, else the container under
        /// the viewport's center, to the edge (<see cref="WebScrollTo"/>).
        /// </summary>
        public Task ScrollToAsync(ScrollEdge edge, OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(
                context,
                () => ScrollToOnTabAsync(edge, context, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task ScrollToOnTabAsync(
            ScrollEdge edge,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ActedAsync(cancellationToken, () => GuardAsync("scrollTo", cancellationToken, async () =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    var page = Page;
                    ThrowIfCrashed(page);
                    RequireObservation();
                    var budget = Budget("scrollTo", cancellationToken, context.Timeout);
                    try
                    {
                        await UnlessCrashedAsync(
                                page,
                                WebScrollTo.ScrollToEdgeAsync(page, null, edge, budget),
                                "scrollTo"
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex) && Crashed(page))
                    {
                        throw WebErrors.PageCrashedWhileSent("scrollTo", ex);
                    }
                    catch (Exception ex)
                        when (WebErrors.IsPlaywright(ex)
                            || ex is EngineException { Code: EngineErrorCodes.OperationTimeout }
                        )
                    {
                        throw WebErrors.ClassifyAction(ex, new LocatorAction.ScrollTo(edge), sent: budget.Sent);
                    }
                }));

        /// <summary>
        /// Upstream's <c>swipeViewport</c>: a wheel at the viewport's center, sized by the scroll container under it. The page needs no observation
        /// named behind it.
        /// </summary>
        private async Task PerformViewportSwipeAsync(
            LocatorAction.Swipe swipe,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var viewport = await WebSupport.CurrentViewportAsync(Page, budget).ConfigureAwait(false);
            await PerformPointSwipeAsync(
                    new Point(viewport.Width / 2.0, viewport.Height / 2.0),
                    swipe.Direction,
                    swipe.Distance,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Upstream's <c>performPointSwipe</c>: sends a wheel event at <paramref name="point"/> for <paramref name="distance"/> of the nearest
        /// element under it that scrolls in <paramref name="direction"/>, or the viewport if none does. Sends no further input once
        /// <paramref name="cancellationToken"/> is cancelled.
        /// </summary>
        private async Task PerformPointSwipeAsync(
            Point point,
            ScrollDirection direction,
            double distance,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Page.Mouse.MoveAsync((float)point.X, (float)point.Y).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var measured = await PageWorld
                .PageEvaluateAsync<WebTouch.ScrollExtentDto>(
                    Page,
                    PageScript.ScrollExtent,
                    new
                    {
                        direction = DirectionName(direction),
                        at = new { x = point.X, y = point.Y },
                        closedRootsKey = DocumentScripts.ClosedShadowRootsKey,
                    }
                )
                .ConfigureAwait(false);
            var extent = measured?.Extent ?? 0;
            cancellationToken.ThrowIfCancellationRequested();
            var (deltaX, deltaY) = WheelDelta(
                direction,
                Math.Max(1, Math.Round(extent * distance, MidpointRounding.AwayFromZero))
            );
            await WheelRenderedAsync(deltaX, deltaY).ConfigureAwait(false);
        }

        private static string DirectionName(ScrollDirection direction) =>
            direction switch
            {
                ScrollDirection.Up => "up",
                ScrollDirection.Down => "down",
                ScrollDirection.Left => "left",
                _ => "right",
            };

        // Upstream's notActionable of swipeBox's final failure (actionableTarget).
        private static EngineException NoBoxToSwipe() =>
            new(
                EngineErrorCodes.NotActionable,
                "the element cannot take the action: it has no box on screen to swipe",
                retryable: false
            );

        /// <summary>
        /// Upstream's <c>swipeNode</c> (<c>web/src/chromium/actions.ts</c>): a wheel gesture over the node, sized by its own box, aimed by
        /// <c>actionableTarget</c>'s swipe form. The node is waited on, scrolled into view, aimed at with covered-retry alignments, and a
        /// point the wheel reaches is picked when a scroll container inside it covers the centre.
        /// </summary>
        private async Task PerformElementSwipeAsync(
            IElementHandle element,
            LocatorAction.Swipe swipe,
            OperationBudget budget
        )
        {
            var found = await WebTouch
                .ActionableTargetAsync(
                    Page,
                    element,
                    budget,
                    enabled: false,
                    scroll: true,
                    () => _dialogs.HasOpenDialog,
                    swipe: swipe.Direction
                )
                .ConfigureAwait(false);
            budget.ThrowIfExpired();
            // Upstream's swipeNode refuses a node it found no box for; swipeBox reports the display: contents case as NOT_ACTIONABLE.
            if (found.OwnBox is not { } box)
            {
                throw NoBoxToSwipe();
            }

            var extent = swipe.Direction is ScrollDirection.Up or ScrollDirection.Down ? box.Height : box.Width;
            var distance = Math.Max(1, Math.Round(extent * swipe.Distance, MidpointRounding.AwayFromZero));
            var (deltaX, deltaY) = WheelDelta(swipe.Direction, distance);
            // Playwright wheels where the pointer is; upstream's wheelAt names the point.
            await Page.Mouse.MoveAsync((float)found.Point.X, (float)found.Point.Y).ConfigureAwait(false);
            await WheelRenderedAsync(deltaX, deltaY).ConfigureAwait(false);
        }

        /// <summary>Wheels the page and resolves once a frame rendered the scroll it caused, since the scroll reaches script on the next frame.</summary>
        private async Task WheelRenderedAsync(double deltaX, double deltaY)
        {
            await Page.Mouse.WheelAsync((float)deltaX, (float)deltaY).ConfigureAwait(false);
            await PageWorld.PageRunAsync(Page, PageScript.NextRenderedFrame).ConfigureAwait(false);
        }

        public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
            ScreenshotAsync(OperationContext.Test, cancellationToken);

        /// <summary>Upstream's <c>artifacts.screenshot</c> bounded by <paramref name="context"/>'s timeout.</summary>
        public Task<EngineScreenshot> ScreenshotAsync(OperationContext context, CancellationToken cancellationToken) =>
            OnTabAsync(
                context,
                () => ScreenshotOnTabAsync(context, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task<EngineScreenshot> ScreenshotOnTabAsync(
            OperationContext context,
            CancellationToken cancellationToken
        ) => GuardAsync("screenshot", cancellationToken, async () =>
            {
                var budget = Budget("screenshot", cancellationToken, context.Timeout);
                try
                {
                    var page = Page;
                    ThrowIfCrashed(page);
                    await WebObserve.SettleFrameFontsAsync(page, budget).ConfigureAwait(false);
                    var pageHold = WebObserve.UsesPageHold(page);
                    var held = pageHold ? await WebObserve.HoldStillAsync(page, budget).ConfigureAwait(false) : [];
                    byte[] png;
                    try
                    {
                        // The adopted stylesheet hides the caret where Playwright's own option would write an inline style a hydrating framework flags.
                        Task<byte[]> Shoot() =>
                            WebObserve.ShootShownAsync(
                                page,
                                new PageScreenshotOptions
                                {
                                    Type = ScreenshotType.Png,
                                    Animations = pageHold ? ScreenshotAnimations.Allow : ScreenshotAnimations.Disabled,
                                    Caret = Microsoft.Playwright.ScreenshotCaret.Initial,
                                    Timeout = budget.PlaywrightTimeout,
                                },
                                budget,
                                shown =>
                                    budget.WithinAsync(
                                        CaptureScreenshotWithFallbackAsync(
                                            page,
                                            shown,
                                            budget,
                                            cancellationToken,
                                            static (candidate, options) => candidate.ScreenshotAsync(options)
                                        )
                                    )
                            );
                        png = pageHold
                            ? await Shoot().ConfigureAwait(false)
                            : await ScreenshotCaret.WithHiddenCaretAsync(page, Shoot).ConfigureAwait(false);
                    }
                    finally
                    {
                        await WebObserve.LetGoAsync(held).ConfigureAwait(false);
                    }

                    var scale = await ScreenshotDevicePixelRatioAsync(page, budget, cancellationToken)
                        .ConfigureAwait(false);
                    return new EngineScreenshot(png, scale > 0 ? scale : 1);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.NavigationStaleOr(ex, "screenshot");
                }
            });

        /// <summary>The artifact screenshot of a page held still by the in-page script (<see cref="WebObserve.HoldStillAsync"/>).</summary>
        private async Task<byte[]> ScreenshotHeldRegionAsync(
            IPage page,
            EngineScreenshotOptions? screenshotOptions,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var held = await WebObserve.HoldStillAsync(page, budget).ConfigureAwait(false);
            try
            {
                var options = WebScreenshotRegion.Apply(
                    new PageScreenshotOptions
                    {
                        Type = ScreenshotType.Png,
                        Animations = ScreenshotAnimations.Allow,
                        Caret = Microsoft.Playwright.ScreenshotCaret.Initial,
                        Timeout = budget.PlaywrightTimeout,
                    },
                    screenshotOptions
                );
                return await WebObserve
                    .ShootShownAsync(page, options, budget, shown =>
                        budget.WithinAsync(
                            CaptureScreenshotWithFallbackAsync(
                                page,
                                shown,
                                budget,
                                cancellationToken,
                                _seams.CapturePage
                            )
                        )
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                await WebObserve.LetGoAsync(held).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// The screenshot capture the attempt uses: the engine's own seam, or, under touchscreen emulation, one that restores touch
        /// emulation after the capture, which Chromium can clear during a beyond-viewport screenshot (upstream's <c>restoreTouchEmulation</c>).
        /// </summary>
        private Func<IPage, PageScreenshotOptions, Task<byte[]>> CaptureForScreenshot =>
            _options.Touchscreen == true ? CaptureRestoringTouchAsync : _seams.CapturePage;

        private Task<byte[]> CaptureRestoringTouchAsync(IPage page, PageScreenshotOptions options) =>
            CaptureWithTouchRestoreAsync(page, options, _seams.CapturePage);

        // Captures through the page's Playwright screenshot, and on Chromium re-runs a capture that Playwright's in-page utility script
        // failed (a page that deleted or replaced a built-in) over CDP.
        private Task<byte[]> CaptureScreenshotWithFallbackAsync(
            IPage page,
            PageScreenshotOptions options,
            OperationBudget budget,
            CancellationToken cancellationToken,
            Func<IPage, PageScreenshotOptions, Task<byte[]>> capture
        )
        {
            async Task<byte[]> AttemptAsync(IPage candidate, PageScreenshotOptions candidateOptions)
            {
                try
                {
                    return await capture(candidate, candidateOptions).ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (_options.BrowserName == BrowserName.Chromium
                        && WebErrors.IsPlaywright(ex)
                        && WebErrors.IsPageUtilityFailure(ex)
                    )
                {
                    return await CaptureViaCdpAsync(candidate, candidateOptions, budget, cancellationToken)
                        .ConfigureAwait(false);
                }
            }

            return _options.Touchscreen == true
                ? CaptureWithTouchRestoreAsync(page, options, AttemptAsync)
                : AttemptAsync(page, options);
        }

        private async Task<byte[]> CaptureViaCdpAsync(
            IPage page,
            PageScreenshotOptions options,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var session = await budget.WithinAsync(page.Context.NewCDPSessionAsync(page)).ConfigureAwait(false);
                try
                {
                    var parameters = new Dictionary<string, object> { ["format"] = "png", ["optimizeForSpeed"] = true };
                    if (options.FullPage == true)
                    {
                        var metrics = (
                            await budget.WithinAsync(session.SendAsync("Page.getLayoutMetrics")).ConfigureAwait(false)
                        )!.Value;
                        var viewport = metrics.GetProperty("cssVisualViewport");
                        var content = metrics.GetProperty("cssContentSize");
                        var zoom =
                            viewport.TryGetProperty("zoom", out var zoomValue)
                            && zoomValue.ValueKind is JsonValueKind.Number
                                ? zoomValue.GetDouble()
                                : 1;
                        var wholeWidth = Math.Ceiling(content.GetProperty("width").GetDouble());
                        var wholeHeight = Math.Ceiling(content.GetProperty("height").GetDouble());
                        var keptX = 0d;
                        var keptY = 0d;
                        var keptWidth = wholeWidth;
                        var keptHeight = wholeHeight;
                        if (options.Clip is { } clip)
                        {
                            keptX = Math.Max((double)clip.X, 0);
                            keptY = Math.Max((double)clip.Y, 0);
                            keptWidth = Math.Min((double)clip.X + clip.Width, wholeWidth) - keptX;
                            keptHeight = Math.Min((double)clip.Y + clip.Height, wholeHeight) - keptY;
                            if (keptWidth <= 0 || keptHeight <= 0)
                            {
                                throw WebScreenshotRegion.OutsidePage(
                                    new BoundingBox(clip.X, clip.Y, clip.Width, clip.Height)
                                );
                            }
                        }

                        parameters["clip"] = new Dictionary<string, object>
                        {
                            ["x"] = keptX * zoom,
                            ["y"] = keptY * zoom,
                            ["width"] = keptWidth * zoom,
                            ["height"] = keptHeight * zoom,
                            ["scale"] = 1,
                        };
                        parameters["captureBeyondViewport"] = true;
                    }

                    var response = await budget
                        .WithinAsync(session.SendAsync("Page.captureScreenshot", parameters))
                        .ConfigureAwait(false);
                    return Convert.FromBase64String(response!.Value.GetProperty("data").GetString()!);
                }
                finally
                {
                    await DetachQuietlyAsync(session).ConfigureAwait(false);
                }
            }
            catch (PlaywrightException ex)
            {
                throw WebErrors.Translate(ex, "screenshot");
            }
        }

        private async Task<double> ScreenshotDevicePixelRatioAsync(
            IPage page,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            try
            {
                return await budget
                    .WithinAsync(PageWorld.PageEvaluateAsync<double>(page, "() => window.devicePixelRatio"))
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException ex)
                when (_options.BrowserName == BrowserName.Chromium && WebErrors.IsPageUtilityFailure(ex))
            {
                var report = await EvaluateViaCdpAsync(
                        "() => window.devicePixelRatio",
                        null,
                        false,
                        budget,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                var value = Evaluation.DecodeEvaluation(report);
                return value is { } element && element.ValueKind is JsonValueKind.Number ? element.GetDouble() : 1;
            }
        }

        private async Task<byte[]> CaptureWithTouchRestoreAsync(
            IPage page,
            PageScreenshotOptions options,
            Func<IPage, PageScreenshotOptions, Task<byte[]>> capture
        )
        {
            if (_options.Touchscreen != true)
            {
                return await capture(page, options).ConfigureAwait(false);
            }

            try
            {
                var png = await capture(page, options).ConfigureAwait(false);
                await WebTouch.RestoreTouchEmulationAsync(page, touchscreen: true).ConfigureAwait(false);
                return png;
            }
            catch
            {
                // The capture's own failure is the one to report.
                await WebTouch.RestoreTouchEmulationAsync(page, touchscreen: true, quiet: true).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// A screenshot artifact. The file is written through a unique temporary name and moved into place (upstream's <c>screenshot</c> in
        /// <c>web/src/surface.ts</c>).
        /// </summary>
        public Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken) =>
            ScreenshotArtifactAsync(label, OperationContext.Test, cancellationToken);

        public Task<string> ScreenshotArtifactAsync(
            string? label,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ScreenshotArtifactCoreAsync(label, context, null, cancellationToken);

        /// <summary>The whole page, cut to the clip when there is one; <c>INVALID_ARGUMENT</c> when none of the clip is on the page.</summary>
        public Task<string> ScreenshotArtifactAsync(
            string? label,
            EngineScreenshotOptions options,
            OperationContext context,
            CancellationToken cancellationToken
        ) => ScreenshotArtifactCoreAsync(label, context, options, cancellationToken);

        private async Task<string> ScreenshotArtifactCoreAsync(
            string? label,
            OperationContext context,
            EngineScreenshotOptions? screenshotOptions,
            CancellationToken cancellationToken
        )
        {
            var png = await CaptureScreenshotPngAsync(context, screenshotOptions, cancellationToken)
                .ConfigureAwait(false);
            var (relative, absolute) = ArtifactPath("screenshots", label, ".png");
            var temporary = absolute + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, png, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, absolute, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }

            return relative;
        }

        /// <summary>The screenshot as a PNG <see cref="Blob"/>; the session writes the file (upstream's <c>screenshot</c> in <c>web/src/surface.ts</c>).</summary>
        public async Task<Blob?> ScreenshotBlobAsync(
            EngineScreenshotOptions? options,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            Blob.FromBytes(
                await CaptureScreenshotPngAsync(context, options, cancellationToken).ConfigureAwait(false),
                "image/png"
            );

        private Task<byte[]> CaptureScreenshotPngAsync(
            OperationContext context,
            EngineScreenshotOptions? screenshotOptions,
            CancellationToken cancellationToken
        ) =>
            OnTabAsync(
                context,
                () => ScreenshotPngOnTabAsync(context, screenshotOptions, cancellationToken),
                cancellationToken: cancellationToken
            );

        private Task<byte[]> ScreenshotPngOnTabAsync(
            OperationContext context,
            EngineScreenshotOptions? screenshotOptions,
            CancellationToken cancellationToken
        ) => GuardAsync("screenshot", cancellationToken, async () =>
            {
                var budget = Budget("screenshot", cancellationToken, context.Timeout);
                ThrowIfCrashed(Page);

                // A capture that fails while the page replaces the document is taken of the replacing one, within the step's own deadline.
                try
                {
                    return await NavigationReads
                        .ReadThroughNavigationAsync(Page, budget, cancellationToken, "screenshot", async read =>
                        {
                            var page = Page;
                            try
                            {
                                await WebObserve.SettleFrameFontsAsync(page, read).ConfigureAwait(false);
                                if (WebObserve.UsesPageHold(page))
                                {
                                    return await ScreenshotHeldRegionAsync(
                                            page,
                                            screenshotOptions,
                                            read,
                                            cancellationToken
                                        )
                                        .ConfigureAwait(false);
                                }

                                return await read.WithinAsync(
                                        CaptureScreenshotWithFallbackAsync(
                                            page,
                                            WebScreenshotRegion.Apply(
                                                new PageScreenshotOptions
                                                {
                                                    Type = ScreenshotType.Png,
                                                    Timeout = read.PlaywrightTimeout,
                                                },
                                                screenshotOptions
                                            ),
                                            read,
                                            cancellationToken,
                                            _seams.CapturePage
                                        )
                                    )
                                    .ConfigureAwait(false);
                            }
                            catch (Exception ex)
                                when (ex is not (System.TimeoutException or OperationCanceledException)
                                    && WebScreenshotRegion.ClipOutsidePage(ex, screenshotOptions) is not null
                                )
                            {
                                throw WebScreenshotRegion.ClipOutsidePage(ex, screenshotOptions)!;
                            }
                        })
                        .ConfigureAwait(false);
                }
                catch (PlaywrightException ex) when (WebObserve.PastPaintedSize(ex) is { } refused)
                {
                    throw refused;
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "screenshot");
                }
            });

        /// <summary>Waits for the route and dialog handlers still running, whose failures go out as <c>error</c> events; never throws. Upstream's <c>flush</c>.</summary>
        public async Task SettleAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            await _handlers.FlushAsync(timeout, cancellationToken).ConfigureAwait(false);
            await Task.WhenAll(_networkTraces.Keys.Select(AppLog.FlushAsync))
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
            await Task.WhenAll(_networkTraces.Values.Select(trace => trace.FlushAsync(cancellationToken)))
                .ConfigureAwait(false);
        }

        /// <inheritdoc />
        public Func<(BrowserName Name, string Version)> BrowserIdentity(Func<CancellationToken> ended)
        {
            return () =>
            {
                if (_disposed || ended().IsCancellationRequested)
                {
                    throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        "the attempt this browser belongs to has ended"
                    );
                }
                if (_failure is not null)
                {
                    throw _failure;
                }

                var name = _browser.BrowserType.Name;
                if (!BrowserConnection.IsBrowserName(name))
                {
                    throw new EngineException(
                        EngineErrorCodes.EngineFailure,
                        $"the driver reported an unknown browser \"{name}\"",
                        retryable: false
                    );
                }

                return (BrowserConnection.BrowserNameOf(name), _browser.Version);
            };
        }

        public ValueTask DisposeAsync()
        {
            lock (_disposeGate)
            {
                // A second caller waits for the close in flight, so an engine dispose never returns before a leased browser is given back.
                if (_disposing is { IsCompleted: false } running)
                {
                    // Its failure is the first caller's to report, as upstream's `.catch` on the shared promise.
                    return new ValueTask(
                        running.ContinueWith(
                            static close => _ = close.Exception,
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        )
                    );
                }

                if (_disposed)
                {
                    return default;
                }

                _disposing = CloseHandleAsync();
                return new ValueTask(_disposing);
            }
        }

        private async Task CloseHandleAsync()
        {
            // Late recovery and page work can only reach this retired session.
            _disposed = true;
            RequestTrackers.Dispose();
            Invalidate();
            ForgetTabs();
            var connected = _lease is not null && _browser.IsConnected;
            await _lifetime.CancelAsync().ConfigureAwait(false);
            try
            {
                if (_recovery is { } recovery)
                {
                    await recovery.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }

                await AbandonVideoAsync().ConfigureAwait(false);

                // An ordinary context is engine-owned; a persistent browser belongs to the host, so only the connection closes.
                if (_context is not null && _persistent is null)
                {
                    await CloseDroppedAsync(() => _context.CloseAsync()).ConfigureAwait(false);
                }
            }
            finally
            {
                try
                {
                    // A browser the engine's connection shares outlives the attempt: the engine's dispose closes it.
                    if (OwnsBrowser)
                    {
                        await CloseDroppedAsync(() => _browser.CloseAsync()).ConfigureAwait(false);
                        if (Dedicated is { } dedicated)
                        {
                            await dedicated.DisposeAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                        }
                    }
                }
                finally
                {
                    try
                    {
                        if (OwnsBrowser)
                        {
                            _playwright.Dispose();
                        }

                        _lifetime.Dispose();
                        DeleteDownloads();
                        DeleteVideoScratch();

                        // A leased browser is released after its connection closes, whether or not the close succeeded.
                        if (_lease is not null)
                        {
                            await _lease.CloseAsync(connected).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        try
                        {
                            if (ReleaseShared is { } release)
                            {
                                await release().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                            }
                        }
                        finally
                        {
                            // The engine may start its next attempt only once this one has closed everything it owned.
                            Retired?.Invoke();
                        }
                    }
                }
            }
        }

        /// <summary>Runs once, after this session closed its own resources: lets an engine nobody disposes close its shared connection. .NET-only.</summary>
        internal Func<Task>? ReleaseShared { get; set; }

        /// <summary>The connection of a dedicated client's own browser, closed with the client (upstream's <c>dedicated</c> of the surface); null for a client on the worker's.</summary>
        internal BrowserConnection? Dedicated { get; init; }

        /// <summary>Whether this session closes its browser and stops its driver when it ends. False for a session on the engine's shared <see cref="BrowserConnection"/>.</summary>
        internal bool OwnsBrowser { get; init; } = true;

        /// <summary>Launches the local browser again after it dropped (upstream's <c>worker.acquireBrowser</c>); null over a remote one.</summary>
        internal Func<CancellationToken, Task<IBrowser>>? AcquireLocalBrowser { get; init; }

        /// <summary>Runs once, when this session is disposed: the engine uses it to end the attempt it held (upstream's <c>endAttempt</c>). .NET-only: upstream's engine tracks its attempt itself.</summary>
        internal Action? Retired { get; set; }

        /// <summary>
        /// Runs a close that finds its target already gone: a grid that dropped the session before the connection noticed answers the close with
        /// a closed-target error, and a browser that is gone is as closed as the close would leave it. .NET-only (upstream has no Playwright-protocol lease).
        /// </summary>
        private static async Task CloseDroppedAsync(Func<Task> close)
        {
            try
            {
                await close().ConfigureAwait(false);
            }
            // Playwright for .NET keeps TargetClosedException internal, so it is told by name.
            catch (PlaywrightException ex) when (ex.GetType().Name == "TargetClosedException") { }
        }

        /// <summary>Nested iframe capture depth (upstream's <c>MAX_FRAME_DEPTH</c>); a child document deeper than this stays a boundary node and marks the walk truncated.</summary>
        private const int MaxFrameDepth = 4;

        /// <summary>
        /// Reads one frame's document, then each child frame's into the iframe
        /// node that owns it, sharing one node budget across all of them. A
        /// frame that detaches or navigates mid-read is left empty.
        ///
        /// <paramref name="framePath"/> is the selector of each iframe that encloses <paramref name="frame"/>, outermost first (upstream's
        /// <c>framePath</c>): empty for the page's main frame. Every node the frame's document reads carries it as its <c>FramePath</c>.
        ///
        /// <paramref name="mainDocument"/> is the document the main document's location names (upstream's <c>CaptureOptions.mainDocument</c>): unset when
        /// reading the main document itself. A frame the page filled with <c>document.open()</c> has this URL, and its content is the page's own.
        /// Returns null for a child whose read found a document off the app's site (upstream's <c>OffSiteDocument</c>): a boundary node, with nothing published.
        /// </summary>
        private async Task<List<WebNode>?> CollectAsync(
            IFrame frame,
            FrameWalk walk,
            OperationBudget budget,
            List<string> framePath,
            string? mainDocument = null
        )
        {
            if (walk.Remaining <= 0)
            {
                walk.Truncated = true;
                return [];
            }

            // A read the budget abandons keeps minting refs in the page, so the ids it can mint are reserved before it starts: the next
            // read never starts from a number the abandoned one is still handing out.
            var seed = Refs.ReserveIds(walk.Remaining);

            WebObservation? dto;
            ElementList? list;
            try
            {
                (dto, list) = await ReadDocumentAsync(frame, walk, seed, budget).ConfigureAwait(false);
            }
            catch (Exception cause)
                when (framePath.Count > 0
                    && (cause is PlaywrightException || cause is EngineException { Code: EngineErrorCodes.NodeStale })
                )
            {
                // A page that crashed or closed fails the capture; only a frame that is gone, or whose reader was lost twice, is left empty
                // (upstream's checkReaderPage in the child capture's catch).
                DocumentReader.CheckReaderPage(frame.Page, cause);
                walk.Truncated = true;
                return [];
            }

            if (dto is null)
            {
                return [];
            }

            // The reader may stamp more refs than the walk reserved (an inline text node has a ref of its own and counts against no budget), so what it minted past the
            // reservation is taken too: the next document never starts inside this one's range. Port only; upstream reserves the budget alone.
            var overrun = dto.Next - (seed + walk.Remaining);
            if (overrun > 0)
            {
                Refs.ReserveIds(overrun);
            }

            if (dto.Href is not { } href)
            {
                list?.Dispose();
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    "observation names no document",
                    retryable: false
                );
            }

            // Decided before anything else is read, while the browser still shows the document read.
            string location;
            try
            {
                location = framePath.Count == 0 ? ObservedLocation(href, _seams.FrameUrl(frame), walk.Site) : href;
            }
            catch
            {
                list?.Dispose();
                throw;
            }

            var main = mainDocument ?? DocumentOf(location);

            // A frame can navigate between the check on its URL and its read: it stays in only if the document read is the app's and the
            // browser still shows it on the site, blank, or srcdoc.
            if (
                framePath.Count > 0
                && !(AdmitsFrame(href, walk.Site, main) && IsOnSiteFrame(_seams.FrameUrl(frame), walk.Site))
            )
            {
                list?.Dispose();
                return null;
            }

            if (framePath.Count == 0)
            {
                walk.Location = location;
            }

            if (list is not null)
            {
                if (dto.Ids is not { Count: > 0 })
                {
                    // A document that listed nothing leaves no id to reach its array by.
                    list.Dispose();
                }
                else
                {
                    walk.Lists.Add(list);
                    for (var index = 0; index < dto.Ids.Count; index++)
                    {
                        walk.Generation[dto.Ids[index]] = new ListedTarget(list, index);
                    }
                }
            }

            walk.Remaining -= dto.Count;
            walk.Truncated |= dto.Truncated;
            if (frame.ParentFrame is null)
            {
                walk.Viewport = dto.Viewport is { Width: > 0, Height: > 0 } size
                    ? new TraceViewport(size.Width, size.Height)
                    : null;
            }

            var roots = dto.Roots ?? [];
            // Every node this document read is in its frame: before any child frame attaches, so only this document's nodes are stamped.
            SetFramePath(roots, framePath);
            var owners = new Dictionary<string, WebNode>(StringComparer.Ordinal);
            Index(roots, owners);
            foreach (var child in frame.ChildFrames.ToArray())
            {
                // Only frames on the app's site enter the observation. A third-party frame (an ad, a tracker, an embed) stays a boundary
                // node and is left out by design: leaving it out is not truncation, and it costs no budget (upstream's isOnSiteFrame).
                // Checked before the owner lookup, so a skipped frame costs no round trip.
                // The read checks the document it found again.
                if (!IsOnSiteFrame(_seams.FrameUrl(child), walk.Site))
                {
                    continue;
                }

                var (owner, geometry) = await budget.WithinAsync(OwnerOfAsync(child, budget)).ConfigureAwait(false);
                if (owner is not null && owners.TryGetValue(owner, out var node))
                {
                    // A frame whose navigation has not committed shows nothing yet.
                    if (!await budget.WithinAsync(FrameDocument.HasReadableDocumentAsync(child)).ConfigureAwait(false))
                    {
                        continue;
                    }

                    // A document past the depth limit is content the model should see but the walk does not read, so the snapshot says it is cut.
                    if (framePath.Count >= MaxFrameDepth)
                    {
                        walk.Truncated = true;
                        continue;
                    }

                    // The child measured its nodes against its own viewport. Every box in the tree is in the top-level viewport's CSS pixels.
                    // The selector is read only for a frame that is read, and a frame whose selector cannot be read is left out as one whose element is gone.
                    var selector = await budget
                        .WithinAsync(SelectorOfAsync(child, _testIdAttribute))
                        .ConfigureAwait(false);
                    if (selector is null)
                    {
                        continue;
                    }

                    var read = await CollectAsync(child, walk, budget, [.. framePath, selector], main)
                        .ConfigureAwait(false);
                    if (read is null)
                    {
                        // Off the site by the time it was read: a boundary like any off-site frame.
                        continue;
                    }

                    node.Children = PlaceInFrame(read, node, geometry);
                    if (node.Hidden)
                    {
                        // The frame element's own hidden state, read in the document around it, counts for every node in its document.
                        HideAll(node.Children);
                    }
                }
            }

            return roots;
        }

        /// <summary>Whether the document <paramref name="expression"/> searches recorded a closed shadow root. .NET-only.</summary>
        [SlopwatchSuppress(
            "SW003",
            "A frame that goes away under the read is waited on; a closed page's failure is reported"
        )]
        private async Task<bool> HasClosedShadowRootsAsync(
            LocatorExpression expression,
            OperationBudget budget,
            IFrame? frame = null
        )
        {
            var frames = WebLocators.FrameSelectors(expression);
            if (PageWorld.UsesEngineWorld(Page))
            {
                // On Chromium the engine's isolated reader keeps the document's closed roots in the same world the selector engines and
                // the reads run in, fed from the main-world hook: no closed root is out of their reach (e2e-inc/e2e#3954).
                return false;
            }

            // A plain evaluate, not a locator's: Playwright's injected script does not start in a main world whose built-ins the page
            // replaced.
            // A frame the page remounts takes a new IFrame and utility world: resolve it again until the budget runs out.
            while (true)
            {
                budget.ThrowIfExpired();
                var targetFrame = frame;
                try
                {
                    if (targetFrame is null || targetFrame.IsDetached)
                    {
                        targetFrame =
                            frames.Count == 0
                                ? Page.MainFrame
                                : (await FrameOfAsync(frames, budget).ConfigureAwait(false)).Frame;
                    }

                    if (targetFrame is not null && !targetFrame.IsDetached)
                    {
                        return await budget
                            .WithinAsync(
                                PageWorld.FrameEvaluateAsync<bool>(
                                    targetFrame,
                                    ReadSelector.HasClosedShadowRootsFrameFunction
                                )
                            )
                            .ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                    when (ex is PlaywrightException or EngineException
                        && ex is not EngineException { Code: EngineErrorCodes.OperationTimeout }
                    )
                {
                    if (Page.IsClosed)
                    {
                        throw;
                    }

                    // The frame went away under the read; wait for the frame that replaces it.
                }

                await budget.DelayAsync(TimeSpan.FromMilliseconds(20)).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// A node located as the only match of its locator keeps that locator strict, as upstream's does. When a second element now matches
        /// it, the node is ambiguous: acting could hit the wrong element, so it is stale. A node the observation listed, or one of several
        /// matches, names its own element and is never ambiguous.
        /// </summary>
        private async Task RequireNoNewTwinAsync(NodeRef node, OperationBudget budget)
        {
            if (!_strict.TryGetValue(node.Id, out var expression, out var locatedOffPage))
            {
                return;
            }

            try
            {
                // As upstream's strict locator: the locator is counted in the page, and a second match is a twin.
                // Counted in the world it was located in; a closed shadow root the utility world cannot search moves it to the main world.
                var offPage =
                    locatedOffPage && !await HasClosedShadowRootsAsync(expression, budget).ConfigureAwait(false);
                var projected = WebLocators.ProjectExpression(
                    Page,
                    expression,
                    new ProjectionOptions(_testIdAttribute, FrameHidden: false, expression.IncludeHidden)
                    {
                        OffPage = offPage,
                    }
                );
                if (await budget.WithinAsync(projected.Locator.CountAsync()).ConfigureAwait(false) > 1)
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        $"Node {node.Id} now matches more than one element. Observe again.",
                        retryable: true
                    );
                }
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                throw WebErrors.NavigationStaleOr(ex, "locate " + node);
            }
        }

        /// <summary>One operation's budget: the action timeout, shared by every page call in the operation.</summary>
        private OperationBudget Budget(string label, CancellationToken cancellationToken, TimeSpan? timeout = null) =>
            new(timeout ?? _actionTimeout, label, cancellationToken, _seams.Clock, _operationStart.Value);

        /// <summary>Sends one keystroke or pointer event, with no element behind it, within its budget, and classifies its failure.</summary>
        private Task InputAsync(
            Func<Task> input,
            string label,
            CancellationToken cancellationToken,
            TimeSpan? timeout = null
        ) => InputAsync(_ => input(), label, cancellationToken, timeout);

        /// <summary><see cref="InputAsync(Func{Task}, string, CancellationToken, TimeSpan?)"/> for an input that checks its own budget between steps.</summary>
        private async Task InputAsync(
            Func<OperationBudget, Task> input,
            string label,
            CancellationToken cancellationToken,
            TimeSpan? timeout = null
        )
        {
            var page = Page;
            ThrowIfCrashed(page);
            var budget = Budget(label, cancellationToken, timeout);
            try
            {
                await UnlessCrashedAsync(page, budget.WithinAsync(input(budget)), label).ConfigureAwait(false);
            }
            catch (Exception ex) when (Crashed(page) && WebErrors.IsPlaywright(ex))
            {
                throw WebErrors.PageCrashedWhileSent(label, ex);
            }
            catch (Exception ex)
                when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.OperationTimeout })
            {
                throw WebErrors.ClassifyInput(ex, label);
            }

            // The renderer can crash with the input answered: it may have reached the app all the same.
            if (Crashed(page))
            {
                throw WebErrors.PageCrashedWhileSent(label);
            }
        }

        // A check for between the steps of one input: a delayed focus read or key must not continue input past the operation's end
        // or into a retired connection (upstream's `AttemptSession.checkpoint`).
        private Action Checkpoint(OperationBudget budget, CancellationToken cancellationToken)
        {
            if (_scope.Value is { } target)
            {
                return target.Checkpoint(budget, cancellationToken);
            }

            var token = Token();
            var shown = _shownEpoch;
            return () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                budget.ThrowIfExpired();
                Check(token);

                // A call that names no tab belongs to the one shown when it began: input must not follow another tab's showing.
                if (!ReferenceEquals(_shownEpoch, shown))
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "the tab changed while reading the screen",
                        retryable: true
                    );
                }
            };
        }

        // Captures an immutable connection generation for publication after asynchronous reads (upstream's `AttemptSession.token`).
        private object Token() => _generation;

        // Rejects work belonging to a superseded connection or an ended attempt (upstream's `AttemptSession.check`).
        private void Check(object token)
        {
            if (!ReferenceEquals(_generation, token) || _disposed)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the connection changed while reading the screen",
                    retryable: true
                );
            }
        }

        // Invalidates every asynchronous read and reference at a connection or page transition (upstream's `AttemptSession.invalidate`).
        private void Invalidate()
        {
            _generation = new object();
            ClearRefs();
        }

        // Releases every tab's refs, and a tab's own on its close (upstream's `invalidate`, which clears each tab's registry).
        private void ClearRefs()
        {
            _noTabRefs.Clear();
            foreach (var tab in _tabs.Open)
            {
                tab.Refs.Clear();
            }
        }

        /// <summary>
        /// Whether the action is a touch tap or long press, whose gesture marks its own input as sent: the waits ahead of the finger send
        /// nothing.
        /// </summary>
        private bool SendsByTouch(LocatorAction action) =>
            _options.Touchscreen == true
            && action
                is LocatorAction.Tap { Pointer: not TapPointer.Mouse }
                    or LocatorAction.DoubleTap { Pointer: not TapPointer.Mouse }
                    or LocatorAction.MultiTap { Pointer: not TapPointer.Mouse }
                    or LocatorAction.LongPress;

        /// <summary>Sends one action to the element, each Playwright call within what is left of the operation's budget.</summary>
        private async Task DispatchAsync(IElementHandle element, LocatorAction action, OperationBudget budget)
        {
            switch (action)
            {
                case LocatorAction.Tap tap when _options.Touchscreen == true && tap.Pointer != TapPointer.Mouse:
                    await WebTouch
                        .TapNodeAsync(Page, element, 1, tap.Modifiers, budget, () => _dialogs.HasOpenDialog)
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.Tap tap:
                    await ClickControlAsync(element, "tap", budget, Held(tap.Modifiers)).ConfigureAwait(false);
                    break;
                case LocatorAction.DoubleTap doubleTap
                    when _options.Touchscreen == true && doubleTap.Pointer != TapPointer.Mouse:
                    await WebTouch
                        .TapNodeAsync(Page, element, 2, doubleTap.Modifiers, budget, () => _dialogs.HasOpenDialog)
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.DoubleTap doubleTap:
                    var dblClick = new ElementHandleDblClickOptions
                    {
                        Timeout = budget.PlaywrightTimeout,
                        Modifiers = Held(doubleTap.Modifiers),
                    };
                    if (await SubframePositionAsync(element, budget).ConfigureAwait(false) is { } dblPosition)
                    {
                        dblClick.Position = dblPosition.Position;
                        dblClick.Force = dblPosition.Force;
                    }

                    if (
                        !await ClickNodeAsync(element, null, new(dblClick.Modifiers, Count: 2), budget)
                            .ConfigureAwait(false)
                    )
                    {
                        dblClick.Timeout = budget.PlaywrightTimeout;
                        await element.DblClickAsync(dblClick).ConfigureAwait(false);
                    }
                    break;
                case LocatorAction.MultiTap multi
                    when _options.Touchscreen == true && multi.Pointer != TapPointer.Mouse:
                    await WebTouch
                        .TapNodeAsync(Page, element, multi.Count, multi.Modifiers, budget, () => _dialogs.HasOpenDialog)
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.MultiTap multi:
                    if (multi.Count > int.MaxValue)
                    {
                        // .NET-only: Playwright's click count is an int, where upstream's is a number.
                        throw new EngineException(
                            EngineErrorCodes.UnsupportedCapability,
                            $"the browser clicks at most {int.MaxValue} times in a row; got a count of {multi.Count}"
                        );
                    }

                    // One click sequence with a rising `detail`, as a person's triple click is.
                    var multiClick = new ElementHandleClickOptions
                    {
                        Timeout = budget.PlaywrightTimeout,
                        ClickCount = (int)multi.Count,
                        Modifiers = Held(multi.Modifiers),
                    };
                    if (await SubframePositionAsync(element, budget).ConfigureAwait(false) is { } multiPosition)
                    {
                        multiClick.Position = multiPosition.Position;
                        multiClick.Force = multiPosition.Force;
                    }

                    if (
                        !await ClickNodeAsync(element, null, new(multiClick.Modifiers, Count: (int)multi.Count), budget)
                            .ConfigureAwait(false)
                    )
                    {
                        multiClick.Timeout = budget.PlaywrightTimeout;
                        await element.ClickAsync(multiClick).ConfigureAwait(false);
                    }
                    break;
                case LocatorAction.SecondaryTap secondary:
                    var secondaryClick = new ElementHandleClickOptions
                    {
                        Timeout = budget.PlaywrightTimeout,
                        Button = MouseButton.Right,
                        Modifiers = Held(secondary.Modifiers),
                    };
                    if (await SubframePositionAsync(element, budget).ConfigureAwait(false) is { } secondaryPosition)
                    {
                        secondaryClick.Position = secondaryPosition.Position;
                        secondaryClick.Force = secondaryPosition.Force;
                    }

                    if (
                        !await ClickNodeAsync(element, null, new(secondaryClick.Modifiers, MouseButton.Right), budget)
                            .ConfigureAwait(false)
                    )
                    {
                        secondaryClick.Timeout = budget.PlaywrightTimeout;
                        await element.ClickAsync(secondaryClick).ConfigureAwait(false);
                    }
                    break;
                case LocatorAction.LongPress press when _options.Touchscreen == true:
                    await WebTouch
                        .LongPressNodeAsync(Page, element, press.Duration ?? DefaultLongPress, budget, () =>
                            _dialogs.HasOpenDialog
                        )
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.LongPress press:
                    var longAim = await SubframePositionAsync(element, budget).ConfigureAwait(false);
                    if (
                        await MoveOverNodeAsync(
                                element,
                                longAim?.Position,
                                new(null, Hold: press.Duration ?? DefaultLongPress),
                                budget
                            )
                            .ConfigureAwait(false)
                    )
                    {
                        break;
                    }

                    // Upstream's <c>longPressNode</c>, not Playwright's click with a delay: that click takes no cancellation token and
                    // sends no release on a timeout, so a given-up call could still press, hold and click.
                    var held = await WebTouch
                        .ActionableTargetAsync(Page, element, budget, enabled: true, scroll: true, () =>
                            _dialogs.HasOpenDialog
                        )
                        .ConfigureAwait(false);
                    budget.ThrowIfExpired();
                    await WebTouch
                        .MoveOverNodeAsync(Page, element, held, budget, point => MoveOntoAsync(element, point, budget))
                        .ConfigureAwait(false);
                    await PressAsync(Page, new(null, Hold: press.Duration ?? DefaultLongPress), budget)
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.Hover:
                    await HoverElementAsync(element, budget).ConfigureAwait(false);
                    break;
                case LocatorAction.Fill fill:
                    await FillElementAsync(element, fill.Value, budget).ConfigureAwait(false);
                    break;
                case LocatorAction.Press press:
                    Keys.RequirePlaywrightChord(press.Key, "keyboard.press");
                    if (await PageWorld.HasCustomFocusAsync(element).ConfigureAwait(false))
                    {
                        // A custom element's own focus() lives in the page's main world: focus there, then press on what holds focus.
                        await PageWorld.FocusCustomAsync(element, resetSelection: true).ConfigureAwait(false);
                        await budget.WithinAsync(Page.Keyboard.PressAsync(press.Key)).ConfigureAwait(false);
                    }
                    else if (
                        await PageWorld
                            .ElementEvaluateAsync<bool>(element, PageScript.IsPartOfFocusedEditor)
                            .ConfigureAwait(false)
                    )
                    {
                        await budget.WithinAsync(Page.Keyboard.PressAsync(press.Key)).ConfigureAwait(false);
                    }
                    else
                    {
                        await element
                            .PressAsync(press.Key, new ElementHandlePressOptions { Timeout = budget.PlaywrightTimeout })
                            .ConfigureAwait(false);
                    }

                    break;
                case LocatorAction.Select select:
                    var chosen = new ElementHandleSelectOptionOptions { Timeout = budget.PlaywrightTimeout };
                    if (select.Option is { } form)
                    {
                        await element
                            .SelectOptionAsync(
                                [
                                    new SelectOptionValue
                                    {
                                        Label = form.Label,
                                        Value = form.Value,
                                        Index = form.Index,
                                    },
                                ],
                                chosen
                            )
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await element.SelectOptionAsync(select.Text!, chosen).ConfigureAwait(false);
                    }

                    break;
                case LocatorAction.SetInputFiles files:
                    await UploadFilesAsync(element, files.Paths, budget).ConfigureAwait(false);
                    break;
                case LocatorAction.SetInputFilePayloads payloads:
                    await UploadFilesAsync(element, payloads.Files, budget).ConfigureAwait(false);
                    break;
                case LocatorAction.Check:
                    await SetCheckedAsync(element, true, budget).ConfigureAwait(false);
                    break;
                case LocatorAction.Uncheck:
                    await SetCheckedAsync(element, false, budget).ConfigureAwait(false);
                    break;
                case LocatorAction.Clear:
                    await FillElementAsync(element, "", budget).ConfigureAwait(false);
                    break;
                case LocatorAction.Focus:
                    if (await PageWorld.HasCustomFocusAsync(element).ConfigureAwait(false))
                    {
                        await PageWorld.FocusCustomAsync(element, resetSelection: false).ConfigureAwait(false);
                    }
                    else
                    {
                        var hadFocus = await PageWorld
                            .ElementEvaluateAsync<bool>(element, PageScript.CaretToEndBeforeFocus)
                            .ConfigureAwait(false);
                        await element.FocusAsync().ConfigureAwait(false);
                        if (!hadFocus)
                        {
                            await CaretToEndAfterFocusAsync(element).ConfigureAwait(false);
                        }
                    }

                    break;
                case LocatorAction.Blur:
                    if (!await PageWorld.ElementEvaluateAsync<bool>(element, PageScript.Blur).ConfigureAwait(false))
                    {
                        throw new EngineException(EngineErrorCodes.NodeStale, "element is detached", retryable: true);
                    }

                    break;
                case LocatorAction.ScrollIntoView:
                    await element
                        .ScrollIntoViewIfNeededAsync(
                            new ElementHandleScrollIntoViewIfNeededOptions { Timeout = budget.PlaywrightTimeout }
                        )
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.Swipe swipe when _options.Touchscreen == true:
                    await WebTouch
                        .SwipeNodeAsync(Page, element, swipe, budget, () => _dialogs.HasOpenDialog)
                        .ConfigureAwait(false);
                    break;
                case LocatorAction.Swipe swipe:
                    await PerformElementSwipeAsync(element, swipe, budget).ConfigureAwait(false);
                    break;
                default:
                    throw new EngineException(
                        EngineErrorCodes.UnsupportedCapability,
                        "Web engine cannot perform " + action.GetType().Name + "."
                    );
            }
        }

        /// <summary>
        /// Fills <paramref name="element"/> and, when the app swaps the field in as it takes focus, fills the copy that has focus
        /// (e2e-inc/e2e#4018 and #4034). .NET-only: Playwright keeps writing into the detached original.
        /// </summary>
        private static async Task FillElementAsync(IElementHandle element, string value, OperationBudget budget)
        {
            var token = Guid.NewGuid().ToString("N");
            await StartFocusWatchAsync(element, token).ConfigureAwait(false);
            Exception? failure = null;
            var replaced = false;
            try
            {
                await RequireFocusInHostAsync(element, budget).ConfigureAwait(false);
                await element
                    .FillAsync(value, new ElementHandleFillOptions { Timeout = budget.PlaywrightTimeout })
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                await RefuseSelectFillAsync(element, ex).ConfigureAwait(false);
                failure = ex;
            }
            finally
            {
                replaced = await StopFocusWatchAsync(element, token).ConfigureAwait(false);
            }

            if (replaced && !await ConnectedAsync(element).ConfigureAwait(false))
            {
                budget.ThrowIfExpired();
                var focused = await FocusedHandleAsync(element).ConfigureAwait(false);
                try
                {
                    if (focused is IElementHandle replacement)
                    {
                        await replacement
                            .FillAsync(value, new ElementHandleFillOptions { Timeout = budget.PlaywrightTimeout })
                            .ConfigureAwait(false);
                        return;
                    }
                }
                finally
                {
                    if (focused is not null)
                    {
                        WebSupport.DisposeQuietly(focused);
                    }
                }
            }

            if (failure is not null)
            {
                throw failure;
            }
        }

        // The focus already happened: a handler that navigated, closed the page or replaced the element leaves no caret to move (upstream's
        // focus does both in one page call).
        private static async Task CaretToEndAfterFocusAsync(IElementHandle element)
        {
            try
            {
                await PageWorld
                    .ElementEvaluateAsync<JsonElement?>(element, PageScript.CaretToEndAfterFocus)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (ex is EngineException { Code: EngineErrorCodes.NodeStale }
                    || (
                        WebErrors.IsPlaywright(ex)
                        && (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex) || WebErrors.IsTargetClosed(ex))
                    )
                )
            {
                return;
            }
        }

        // Upstream's checkEditable points a fill of a <select> at selectOption. Playwright refuses it without the hint.
        private static async Task RefuseSelectFillAsync(IElementHandle element, Exception failure)
        {
            if (!failure.Message.Contains("Element is not an <input>", StringComparison.Ordinal))
            {
                return;
            }

            var isSelect = await PageWorld
                .ElementEvaluateAsync<bool>(element, "(node) => node instanceof HTMLSelectElement")
                .ConfigureAwait(false);
            if (isSelect)
            {
                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    "Element is not an <input>, <textarea> or [contenteditable] element: it is a <select>, so select one of its options instead",
                    retryable: false,
                    failure
                );
            }
        }

        /// <summary>
        /// Refuses a fill or clear of an editor that moves focus to a control or field inside or outside it, before any input is sent
        /// (upstream's <c>lostFocus</c>). Playwright would report success, or write into the field that took focus.
        /// </summary>
        private static async Task RequireFocusInHostAsync(IElementHandle element, OperationBudget budget)
        {
            budget.ThrowIfExpired();
            var isPart = await budget
                .WithinAsync(PageWorld.ElementEvaluateAsync<bool>(element, PageScript.IsEditorPart))
                .ConfigureAwait(false);
            var check = PageWorld.ElementEvaluateAsync<bool>(element, PageScript.FocusInHost);
            await budget.WithinAsync(check).ConfigureAwait(false);
            if (!await check.ConfigureAwait(false))
            {
                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    "the element did not keep keyboard focus (the app moved it), so the input would reach another element",
                    retryable: false
                );
            }

            // An editor that rebuilt its content as it took focus leaves this part detached, and Playwright would fill the whole editor
            // (upstream's live() in fill): the locator finds the rebuilt part again.
            if (isPart && !await ConnectedAsync(element).ConfigureAwait(false))
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the editor rebuilt its content as it took focus; locate the part again",
                    retryable: true
                );
            }

            budget.ThrowIfExpired();
        }

        private static async Task StartFocusWatchAsync(IElementHandle element, string token)
        {
            try
            {
                await PageWorld
                    .ElementEvaluateAsync<object>(element, PageScript.StartFocusWatch, token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                return;
            }
        }

        private static async Task<bool> StopFocusWatchAsync(IElementHandle element, string token)
        {
            try
            {
                return await PageWorld
                    .ElementEvaluateAsync<bool>(element, PageScript.StopFocusWatch, token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                return false;
            }
        }

        /// <summary>
        /// Hovers <paramref name="element"/>, through its label when the label is the only part a pointer can reach (e2e-inc/e2e#4020).
        /// .NET-only: Playwright refuses a checkbox or radio its own label draws or covers.
        /// </summary>
        private async Task HoverElementAsync(IElementHandle element, OperationBudget budget)
        {
            var label = await HoverLabelAsync(element).ConfigureAwait(false);
            try
            {
                // Playwright's hover cannot scroll a display: contents element's content into view: upstream's <c>hover</c> moves the pointer.
                if (label is null && await WebTouch.IsDisplayContentsAsync(element, budget).ConfigureAwait(false))
                {
                    await WebTouch
                        .HoverNodeAsync(
                            Page,
                            element,
                            budget,
                            () => _dialogs.HasOpenDialog,
                            point => MoveOntoAsync(element, point, budget)
                        )
                        .ConfigureAwait(false);
                    return;
                }

                var hover = new ElementHandleHoverOptions
                {
                    Timeout = budget.PlaywrightTimeout,
                    Force = label is not null,
                };
                if (label is null && await SubframePositionAsync(element, budget).ConfigureAwait(false) is { } position)
                {
                    hover.Position = position.Position;
                    hover.Force = position.Force;
                }

                await (label ?? element).HoverAsync(hover).ConfigureAwait(false);
            }
            finally
            {
                if (label is not null)
                {
                    WebSupport.DisposeQuietly(label);
                }
            }
        }

        private static async Task<IElementHandle?> HoverLabelAsync(IElementHandle element)
        {
            try
            {
                var picked = await PageWorld
                    .ElementEvaluateHandleAsync(element, PageScript.PickStandIn, Unrendered)
                    .ConfigureAwait(false);
                if (picked is IElementHandle label)
                {
                    if (await LabelCentreHitAsync(label).ConfigureAwait(false))
                    {
                        return label;
                    }

                    WebSupport.DisposeQuietly(label);
                }
                else if (picked is not null)
                {
                    WebSupport.DisposeQuietly(picked);
                }
            }
            catch (PlaywrightException ex) when (WebErrors.Message(ex).Contains(Unrendered, StringComparison.Ordinal))
            {
                return null;
            }

            var fallback = await PageWorld
                .ElementEvaluateHandleAsync(
                    element,
                    """
                    (node) => {
                      const type = node instanceof HTMLInputElement ? Reflect.get(HTMLInputElement.prototype, "type", node) : undefined;
                      if (!(node instanceof HTMLInputElement) || (type !== "checkbox" && type !== "radio")) return null;
                      const box = node.getBoundingClientRect();
                      if (box.width > 1 || box.height > 1) return null;
                      return [...(node.labels ?? [])].find((label) => {
                        const rect = label.getBoundingClientRect();
                        if (!(rect.width > 0 && rect.height > 0 && label.checkVisibility({ visibilityProperty: true }))) return false;
                        const hit = label.ownerDocument.elementsFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2)[0];
                        return hit !== undefined && (hit === label || label.contains(hit));
                      }) ?? null;
                    }
                    """
                )
                .ConfigureAwait(false);
            if (fallback is IElementHandle fallbackLabel)
            {
                return fallbackLabel;
            }

            if (fallback is not null)
            {
                WebSupport.DisposeQuietly(fallback);
            }

            return null;
        }

        private static async Task<bool> LabelCentreHitAsync(IElementHandle label)
        {
            try
            {
                return await PageWorld
                    .ElementEvaluateAsync<bool>(
                        label,
                        """
                        (label) => {
                          const rect = label.getBoundingClientRect();
                          if (!(rect.width > 0 && rect.height > 0)) return false;
                          const hit = label.ownerDocument.elementsFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2)[0];
                          return hit !== undefined && (hit === label || label.contains(hit));
                        }
                        """
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                return false;
            }
        }

        private static async Task<IJSHandle?> FocusedHandleAsync(IElementHandle element)
        {
            try
            {
                return await PageWorld
                    .ElementEvaluateJsHandleAsync(
                        element,
                        """
                        (el) => {
                          const roots = globalThis[Symbol.for("e2e.closedShadowRoots")];
                          let active = el.ownerDocument?.activeElement ?? null;
                          while (active !== null && active !== undefined) {
                            const leaf = (active.shadowRoot ?? roots?.get(active))?.activeElement;
                            if (leaf === null || leaf === undefined) break;
                            active = leaf;
                          }
                          return active !== null && active !== undefined && active !== el.ownerDocument?.body ? active : null;
                        }
                        """
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.NodeStale })
            {
                return null;
            }
        }

        private static async Task<bool> ConnectedAsync(IElementHandle element)
        {
            try
            {
                return await PageWorld
                    .ElementEvaluateAsync<bool>(element, "el => el.isConnected")
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                return false;
            }
        }

        private async Task<(string? Ref, FrameRead? Geometry)> OwnerOfAsync(IFrame frame, OperationBudget budget)
        {
            try
            {
                var element = await PageWorld.FrameElementAsync(frame).ConfigureAwait(false);
                await using var dispose = element.ConfigureAwait(false);
                var owner = await PageWorld
                    .ElementEvaluateAsync<string?>(element, PageScript.RefOf)
                    .ConfigureAwait(false);
                return (owner, await ReadFrameElementAsync(element, budget).ConfigureAwait(false));
            }
            catch (PlaywrightException)
            {
                return (null, null);
            }
        }

        /// <summary>The selector that re-enters a frame (upstream's <c>frameSelector</c>), or null when the frame element is gone.</summary>
        private static async Task<string?> SelectorOfAsync(IFrame frame, string testIdAttribute)
        {
            try
            {
                var element = await PageWorld.FrameElementAsync(frame).ConfigureAwait(false);
                await using var dispose = element.ConfigureAwait(false);
                return await PageWorld
                    .ElementEvaluateAsync<string?>(element, PageScript.FrameSelector, testIdAttribute)
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                return null;
            }
        }

        /// <summary>Stamps every node of a document, and of the inline text under it, with the frame chain it is read in (upstream's <c>framePath</c>); none for the main document.</summary>
        private static void SetFramePath(List<WebNode>? nodes, List<string> framePath)
        {
            foreach (var node in nodes ?? [])
            {
                node.FramePath = framePath.Count > 0 ? framePath : null;
                SetFramePath(node.Inline, framePath);
                SetFramePath(node.Children, framePath);
            }
        }

        /// <summary>
        /// Moves a child document's boxes into the top-level viewport's space: scaled by the transform the frame element is drawn
        /// with, shifted by the frame element's content box and clipped to it, so a node that overflows its frame claims no point of the
        /// page around it. A box left empty by the clip, or inside a frame with no box or one a transform does more to than move and
        /// scale, is dropped. The frame node itself takes the box it is drawn in (upstream's <c>withFrameBox</c>, <c>scaledChild</c> and
        /// <c>withoutBoxes</c>).
        /// </summary>
        private static List<WebNode> PlaceInFrame(List<WebNode> nodes, WebNode frame, FrameRead? geometry)
        {
            if (frame.Rect is null || geometry is null)
            {
                Place(nodes, null, null);
                return nodes;
            }

            var box = geometry.Box;
            if (frame.Origin is { } corner)
            {
                frame.Origin = box is null
                    ? null
                    : new WebPoint { X = corner.X + box.X - frame.Rect.X, Y = corner.Y + box.Y - frame.Rect.Y };
            }

            frame.Rect = box is null
                ? null
                : new WebRect
                {
                    X = box.X,
                    Y = box.Y,
                    Width = box.Width,
                    Height = box.Height,
                };
            if (box is null || geometry.Scale is not { } scale)
            {
                Place(nodes, null, null);
                return nodes;
            }

            ScaleBoxes(nodes, scale);
            var inset = FrameTransform.ScaleRect(geometry.Inset, scale);
            var content = new WebRect
            {
                X = box.X + inset.X,
                Y = box.Y + inset.Y,
                Width = inset.Width,
                Height = inset.Height,
            };
            Place(nodes, content, content);
            return nodes;
        }

        /// <summary>Scales the boxes of every node, and of the nodes inside it, about the origin of their viewport (upstream's <c>scaledChild</c>).</summary>
        private static void ScaleBoxes(List<WebNode>? nodes, FrameScale scale)
        {
            if (scale.X == 1 && scale.Y == 1)
            {
                return;
            }

            foreach (var node in nodes ?? [])
            {
                if (node.Rect is { } rect)
                {
                    node.Rect = new WebRect
                    {
                        X = rect.X * scale.X,
                        Y = rect.Y * scale.Y,
                        Width = rect.Width * scale.X,
                        Height = rect.Height * scale.Y,
                    };
                }

                if (node.Origin is { } origin)
                {
                    node.Origin = new WebPoint { X = origin.X * scale.X, Y = origin.Y * scale.Y };
                }

                ScaleBoxes(node.Children, scale);
                ScaleBoxes(node.Inline, scale);
            }
        }

        /// <summary>Reads every node of a hidden frame's document as hidden, the frames nested in it included.</summary>
        private static void HideAll(List<WebNode>? nodes)
        {
            foreach (var node in nodes ?? [])
            {
                node.Hidden = true;
                HideAll(node.Children);
                HideAll(node.Inline);
            }
        }

        private static void Place(List<WebNode>? nodes, WebRect? frame, WebRect? bounds)
        {
            foreach (var node in nodes ?? [])
            {
                if (frame is null || bounds is null || node.Rect is not { } rect)
                {
                    node.Rect = null;
                    node.Origin = null;
                }
                else
                {
                    var (placed, origin) = FramePlacement.PlaceBoxInFrame(
                        new BoundingBox(rect.X, rect.Y, rect.Width, rect.Height),
                        node.Origin is { } corner ? new Point(corner.X, corner.Y) : null,
                        new BoundingBox(frame.X, frame.Y, frame.Width, frame.Height),
                        new BoundingBox(bounds.X, bounds.Y, bounds.Width, bounds.Height)
                    );
                    node.Rect = placed is { } box
                        ? new WebRect
                        {
                            X = box.X,
                            Y = box.Y,
                            Width = box.Width,
                            Height = box.Height,
                        }
                        : null;
                    node.Origin = origin is { } at ? new WebPoint { X = at.X, Y = at.Y } : null;
                }

                Place(node.Children, frame, bounds);
                Place(node.Inline, frame, bounds);
            }
        }

        private static void Index(List<WebNode> nodes, Dictionary<string, WebNode> owners)
        {
            foreach (var node in nodes)
            {
                if (node.Frame)
                {
                    owners[node.Ref] = node;
                }

                Index(node.Children ?? [], owners);
                Index(node.Inline ?? [], owners);
            }
        }

        /// <summary>
        /// Runs the reader on one document. A publishing read leaves its elements in one in-page array, kept behind the returned
        /// <see cref="ElementList"/>; a handle abandoned by the deadline is released when it arrives.
        /// </summary>
        private async Task<(WebObservation? Observation, ElementList? List)> ReadDocumentAsync(
            IFrame frame,
            FrameWalk walk,
            int seed,
            OperationBudget budget
        )
        {
            // The compilation and the read are each bounded by the budget inside, and a handle either abandons is released when it arrives.
            var readOptions = new
            {
                seed,
                max = walk.Remaining,
                testIdAttribute = _testIdAttribute,
                publish = walk.Publish,
            };
            var result = await DocumentReader
                .ReadDocumentAsync(frame, readOptions, budget, _seams.CompileReader, _seams.ReadFrame, () =>
                    _scope.Value?.Check()
                )
                .ConfigureAwait(false);

            IJSHandle? elements = null;
            try
            {
                // The metadata is data and the elements are handles: reading them apart keeps a property handle from outliving the result.
                var sent = await budget
                    .WithinAsync(
                        PageWorld.HandleEvaluateAsync<System.Text.Json.JsonElement>(
                            result,
                            frame.Page,
                            ReadNode.TransferDocumentMetadataFunction,
                            Transfer.PrefersBase64Transfer(_options.BrowserName)
                        )
                    )
                    .ConfigureAwait(false);
                var dto = Transfer.DecodeJsonTransfer<WebObservation>(sent, JsonDefaults.ObservationOptions);
                // A JSON text answer carries no tag, so a page attribute named `$id` stays; only a structured answer, the one a page that
                // overrides JSON.stringify leaves, is tagged.
                DropReferenceTags(dto?.Roots, sent.ValueKind != System.Text.Json.JsonValueKind.String);
                if (dto is null || !walk.Publish)
                {
                    return (dto, null);
                }

                var reading = result.GetPropertyAsync("elements");
                try
                {
                    elements = await budget.WithinAsync(reading).ConfigureAwait(false);
                }
                catch
                {
                    WebSupport.DisposeWhenSettled(reading);
                    throw;
                }

                var list = new ElementList(elements);
                elements = null;
                return (dto, list);
            }
            finally
            {
                if (elements is not null)
                {
                    WebSupport.DisposeQuietly(elements);
                }

                WebSupport.DisposeQuietly(result);
            }
        }

        /// <summary>
        /// Opens the active page once; concurrent callers share it. With <paramref name="first"/>, a missing first tab is replaced while other tabs
        /// are open, and the call stops at <paramref name="cancellationToken"/> (upstream's <c>ensurePage(first, signal)</c>).
        /// </summary>
        internal Task<IPage> EnsurePageAsync(
            bool first = false,
            CancellationToken cancellationToken = default,
            bool needsNavigation = false
        )
        {
            lock (_pageLock)
            {
                if (_page is { IsClosed: false } open && (!first || _tabs.FirstOpen))
                {
                    return Task.FromResult(open);
                }

                if (first && _tabs.AnyOpen)
                {
                    return OpenReplacementFirstTabAsync(cancellationToken);
                }

                if (_pendingPage is { Work.IsCompleted: false } pending)
                {
                    return JoinPendingPageAsync(pending, first, cancellationToken, needsNavigation);
                }

                var work = NewPageAsync(RequireContext(), cancellationToken, needsNavigation);
                _pendingPage = (work, cancellationToken);
                return work;
            }
        }

        private async Task<IPage> JoinPendingPageAsync(
            (Task<IPage> Work, CancellationToken Signal) pending,
            bool first,
            CancellationToken cancellationToken,
            bool needsNavigation
        )
        {
            try
            {
                return await pending.Work.ConfigureAwait(false);
            }
            catch when (pending.Signal.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                // The call that opened the page gave up on its own budget; this one has its own left.
                return await EnsurePageAsync(first, cancellationToken, needsNavigation).ConfigureAwait(false);
            }
        }

        private async Task<IPage> OpenReplacementFirstTabAsync(CancellationToken cancellationToken) =>
            (await OpenFirstTabAsync(cancellationToken).ConfigureAwait(false)).Page;

        private async Task<IPage> NewPageAsync(
            IBrowserContext context,
            CancellationToken cancellationToken = default,
            bool needsNavigation = false
        )
        {
            Invalidate();
            var generation = Token();
            var page = await NextPageAsync(context).ConfigureAwait(false);
            try
            {
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();
                page.SetDefaultTimeout(ActionMs);
                var attachedViewport = _viewport;
                if (attachedViewport is not null)
                {
                    await SetViewportAsync(page, attachedViewport.Width, attachedViewport.Height).ConfigureAwait(false);
                }

                // A size set while the page opened reaches it too.
                if (!ReferenceEquals(_viewport, attachedViewport) && _viewport is { } latest)
                {
                    await SetViewportAsync(page, latest.Width, latest.Height).ConfigureAwait(false);
                }

                await (_emulated.TryGetValue(page, out var emulated) ? emulated : ApplyMediaAsync(page)).ConfigureAwait(
                    false
                );

                if (_persistent is not null)
                {
                    var target = await TargetIdentityAsync(page).ConfigureAwait(false);

                    // An identity that arrives after the attempt ended or its surface moved on belongs to no page of it.
                    Check(generation);
                    cancellationToken.ThrowIfCancellationRequested();
                    _target = target;
                }

                await VideoPageOpenedAsync(page).ConfigureAwait(false);
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();

                // A context replaced while this page opened (a storage clear or set), or a surface that moved on while it opened
                // (a close, restart, reset or dispose), leaves the page on a superseded surface: it must not become the shown one.
                bool replaced;
                bool superseded;
                lock (_pageLock)
                {
                    replaced = !ReferenceEquals(_context, context);
                    superseded = !ReferenceEquals(_generation, generation) || _disposed;
                    if (!replaced && !superseded)
                    {
                        _page = page;
                        var tab = Adopt(page, null, _target, TabOrigin.Attempt);
                        tab.NeedsNavigation = needsNavigation;
                        tab.ShownAt = Interlocked.Increment(ref _shownCount);
                    }
                }

                if (replaced)
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "the context was replaced while the page opened",
                        retryable: true
                    );
                }

                if (superseded)
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "the connection changed while reading the screen",
                        retryable: true
                    );
                }

                return page;
            }
            catch
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }
        }

        /// <summary>
        /// The page the attempt shows next. A persistent browser is fresh for the
        /// attempt, so its own first tab serves as the attempt's first page instead
        /// of a second tab beside it, which a hosted browser's live view would show
        /// behind the test's. The tab is navigated to <c>about:blank</c> first, so its
        /// document runs the context's init scripts as a new tab's does; the navigation
        /// is bounded by <see cref="AttachTimeoutMs"/>, not the action timeout, and one
        /// that fails or does not finish opens a new tab instead (upstream's fallback).
        /// Every later page is a new tab.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A first tab that does not reach about:blank in time leaves its document alone and a new tab serves the attempt, as upstream falls back"
        )]
        private async Task<IPage> NextPageAsync(IBrowserContext context)
        {
            var first = _firstPage;
            _firstPage = false;
            if (
                first
                && _persistent is not null
                && context.Pages.FirstOrDefault(page => !page.IsClosed && _pageLogs.IsLeftOutUntilTaken(page))
                    is { } initial
            )
            {
                try
                {
                    await initial
                        .GotoAsync("about:blank", new PageGotoOptions { Timeout = AttachTimeoutMs })
                        .ConfigureAwait(false);
                    _pageLogs.Take(initial);
                    return initial;
                }
                catch (Exception)
                {
                    // The tab stayed on its earlier document: it is left out for good, and a new tab serves the attempt.
                }
            }

            return await CreatePageAsync(context).ConfigureAwait(false);
        }

        /// <summary>
        /// Leaves out what a persistent browser's tabs log or throw before the
        /// attempt, from before <c>configure</c> reports the context's console messages
        /// and errors: its own tab's until the attempt's first page moves it off
        /// that document (<see cref="NextPageAsync"/>), and every other tab's for good,
        /// since none of them is ever one of the attempt's.
        /// </summary>
        private async Task LeaveOutEarlierTabsAsync(IBrowserContext context)
        {
            var pages = context.Pages.Where(page => !page.IsClosed).ToList();
            if (pages.Count == 0)
            {
                return;
            }

            foreach (var page in pages.Skip(1))
            {
                if (await OpenTargetIdentityAsync(page).ConfigureAwait(false) is { } identity)
                {
                    _pageLogs.Ignore(page, identity.TargetId);
                }
            }

            if (await OpenTargetIdentityAsync(pages[0]).ConfigureAwait(false) is { } initial)
            {
                _pageLogs.LeaveOutUntilTaken(pages[0], initial.TargetId);
            }
        }

        /// <summary>
        /// Installs what every context of the attempt carries: the closed-root hook, the
        /// init scripts configured then added, the configured headers, and the test's routes.
        /// </summary>
        private async Task ConfigureAsync(IBrowserContext context, bool leaveOutEarlier = false)
        {
            PageWorld.MarkEngineContext(context);
            // What a page logs before it joins the tabs waits for its screen. A page that opens while the attempt reads
            // which tabs are already open and configures the context, as another client's tab may, waits until then to
            // be sorted.
            var gate = new object();
            List<IPage>? opening = [];
            context.Page += (_, page) =>
            {
                _pageLogs.Hold(page);
                lock (gate)
                {
                    if (opening is not null)
                    {
                        opening.Add(page);
                        return;
                    }
                }

                WatchPage(page);
            };
            if (leaveOutEarlier)
            {
                await LeaveOutEarlierTabsAsync(context).ConfigureAwait(false);
            }

            if (PageWorld.UsesEngineWorld(context))
            {
                // The reader's records live in the engine's isolated world on Chromium, fed by this main-world hook (upstream's
                // isolatedReaderScripts); the page never sees them. The frame channel lets the engine world's frame waits follow the
                // page clock while it runs (e2e-inc/e2e#3954).
                await context.AddInitScriptAsync(DocumentScripts.IsolatedReaderHook).ConfigureAwait(false);
                await context.AddInitScriptAsync(DocumentScripts.FrameChannelListener).ConfigureAwait(false);
            }
            else
            {
                // First, so it keeps the browser's own built-ins: the reader runs in the main world here.
                await context.AddInitScriptAsync(OwnBuiltins.KeepBuiltinsInitScript).ConfigureAwait(false);
                foreach (var script in DocumentScripts.ReaderInitScripts)
                {
                    await context.AddInitScriptAsync(script).ConfigureAwait(false);
                }

                // Where the reader stays in the main world (Firefox and WebKit), the utility-world selector engines reach its closed
                // shadow roots through the bridge; on Chromium's engine world the isolated reader keeps them where the engines run.
                await context
                    .AddInitScriptAsync(DocumentScripts.ClosedShadowRootsBridgeInitScript)
                    .ConfigureAwait(false);
                if (PageWorld.ReadsByText(context))
                {
                    await MainWorldChannel.ConfigureAsync(context).ConfigureAwait(false);
                }
            }
            // A fresh context has no document yet, so a clock call only registers the clock's script and its log.
            foreach (var setup in _documentSetup.ToArray())
            {
                if (setup.Script is { } script)
                {
                    await context.AddInitScriptAsync(script).ConfigureAwait(false);
                }
                else
                {
                    await WebClock
                        .ApplyClockCallAsync(context, setup.Clock!.Value, CancellationToken.None)
                        .ConfigureAwait(false);
                }
            }

            await _setUpContext(context).ConfigureAwait(false);

            // Every dialog of every page, the app's own tabs included, goes to the router: one nobody handles fails the next step.
            context.Dialog += (_, dialog) => _ = _dialogs.DispatchAsync(dialog);
            var networkTrace = AppLog.Install(
                context,
                entry => _appLog?.Invoke(entry),
                new NavigationLog(
                    line => _navigation?.Invoke(line),
                    Navigates,
                    OpenPage,
                    _pageLogs.IsLeftOut,
                    (page, kind, chars, deliver) => _pageLogs.WithScreen(page, kind, chars, deliver)
                ),
                ReportNetwork,
                () => _traced,
                _options.BrowserName
            );
            _networkTraces[context] = networkTrace;
            context.Close += (_, _) =>
            {
                if (_networkTraces.TryRemove(context, out var closed))
                {
                    _ = closed.FlushAsync(new CancellationToken(canceled: true));
                }
            };
            var untracked = RequestTrackers.AddSource(() =>
                Network.FeedTrackedRequests(context, RequestTrackers, _pageLogs.IsLeftOut)
            );
            context.Close += (_, _) => untracked();
            (Func<string, bool> Matches, Func<IRoute, Task> PlaywrightHandler)[] replay;
            lock (_routes)
            {
                replay = [.. _routes.Select(stored => (stored.Matches, stored.PlaywrightHandler))];
            }

            foreach (var (matches, playwrightHandler) in replay)
            {
                await Network.RedirectHeaders.AttachAsync(context).ConfigureAwait(false);
                await context.RouteAsync(matches, playwrightHandler).ConfigureAwait(false);

                // A route whose `times` were spent while it was being added here is gone already.
                bool listed;
                lock (_routes)
                {
                    listed = _routes.Exists(stored => stored.PlaywrightHandler == playwrightHandler);
                }

                if (!listed)
                {
                    await context
                        .UnrouteAsync(matches, playwrightHandler)
                        .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }

            List<IPage> opened;
            lock (gate)
            {
                opened = opening ?? [];
                opening = null;
            }

            foreach (var page in opened)
            {
                if (!_pageLogs.IsLeftOut(page))
                {
                    WatchPage(page);
                }
            }

            // Offline belongs to the context and to the CDP session that set it, so a replaced context and a new transport take it again.
            if (_offline)
            {
                await AppLog.SetContextOfflineAsync(context, true).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Opens an attempt on a fresh remote browser provisioned by <c>cdpEndpoint</c>,
        /// riding its default context. A browser an earlier attempt rode is refused.
        /// The first page opens on the first navigation.
        /// </summary>
        public static async Task<WebSession> StartPersistentAsync(
            IPlaywright playwright,
            PersistentConnect persistent,
            TimeSpan actionTimeout,
            WebEngineOptions engineOptions,
            EngineStartOptions options,
            List<DocumentSetup> documentSetup,
            Func<IBrowserContext, Task> setUpContext,
            Func<string, IReadOnlyDictionary<string, string>?> configuredHeaders,
            string? site,
            SessionSeams seams,
            LeaseScope? lease,
            VideoSetup video,
            CancellationToken cancellationToken
        )
        {
            SessionBinding binding;
            try
            {
                await BrowserConnection
                    .RegisterSelectorEnginesAsync(playwright, engineOptions.BrowserName)
                    .ConfigureAwait(false);

                // As upstream, attaching a persistent attempt has the browser launch budget.
                binding = await AttachWithinAsync(
                        playwright,
                        seams,
                        persistent.Provision,
                        E2EDefaults.LaunchTimeout,
                        seams.Clock.GetTimestamp(),
                        null,
                        "connection",
                        cancellationToken,
                        CancellationToken.None,
                        static _ => Task.CompletedTask
                    )
                    .ConfigureAwait(false);
            }
            catch
            {
                playwright.Dispose();
                throw;
            }

            var session = new WebSession(
                playwright,
                binding.Browser,
                actionTimeout,
                engineOptions,
                documentSetup,
                setUpContext,
                configuredHeaders,
                seams,
                persistent,
                lease: lease
            )
            {
                Video = video,
                ArtifactsDir = video.ArtifactsDir,
                Site = site,
            };
            try
            {
                if (!persistent.Claim(binding.ContextId))
                {
                    throw RecoveryFailed(
                        "cdpEndpoint reused a browser from a previous attempt; provision a fresh browser"
                    );
                }

                session._context = binding.Context;
                session._contextId = binding.ContextId;
                // The attempt's sinks are installed before the context's dialog listener is enabled (upstream's surface constructor).
                session.TraceTo(options);
                await session.ConfigureAsync(binding.Context, leaveOutEarlier: true).ConfigureAwait(false);
                return session;
            }
            catch
            {
                await session.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>Observation-backed input needs evidence captured after a reconnect.</summary>
        private void RequireObservation()
        {
            if (CurrentTab() is { Observed: false })
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "observe the screen again after CDP recovery before acting",
                    retryable: true
                );
            }
        }

        public Task GuardAsync(string label, CancellationToken cancellationToken, Func<Task> work) =>
            GuardAsync(label, cancellationToken, async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            });

        /// <summary>
        /// The single entry of every operation (upstream's <c>PlaywrightSurface.guard</c>): refuses a cancelled operation, and stops waiting on the call once the
        /// operation aborts, so an abort mid-call surfaces as <c>CANCELLED</c> instead of waiting out Playwright. On a
        /// persistent context whose transport dropped, it first shares one reconnect, then dispatches once with the time
        /// that remains. An operation is never retried.
        /// </summary>
        internal async Task<T> GuardAsync<T>(string label, CancellationToken cancellationToken, Func<Task<T>> work)
        {
            if (_request.Value is { } request && request.Take())
            {
                var named = work;
                work = () => RunOnTabAsync(request, named, cancellationToken);
            }

            try
            {
                if (_failure is not null)
                {
                    throw _failure;
                }

                cancellationToken.ThrowIfCancellationRequested();

                // A tab change already queued (a tab that closed, one a test showed) lands before the operation reads or acts on one.
                await SettleTabsAsync(label, cancellationToken).ConfigureAwait(false);
                var running = _persistent is null ? work() : RunPersistentAsync(label, cancellationToken, work);
                try
                {
                    return await running.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested && !running.IsCompleted)
                {
                    // .NET-only: work that honours the token gets a moment to undo itself (a drag releases the button) before
                    // the step reports; work that does not is left behind, its failure observed.
                    _ = running.ContinueWith(static task => task.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    await Task.WhenAny(running, Task.Delay(CancelGrace, CancellationToken.None)).ConfigureAwait(false);
                    throw;
                }
            }
            catch (Exception ex)
            {
                // A persistent context keeps the port's OperationCanceledException for a caller's cancel (see COMPATIBILITY.md).
                if (
                    _persistent is null
                    && ex is OperationCanceledException
                    && cancellationToken.IsCancellationRequested
                )
                {
                    throw new EngineException(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false, ex);
                }

                if (ClassifyFailure(ex, label) is { } lost)
                {
                    throw lost;
                }

                throw;
            }
        }

        /// <summary>
        /// A call that fails because its tab is gone, on a browser that dropped, is the engine's fault and not the test's (upstream's
        /// <c>classifyFailure</c>). Null for any other failure, which stays as it is.
        /// </summary>
        private EngineException? ClassifyFailure(Exception cause, string label)
        {
            var tabClosed =
                cause is TestException { Code: "ACTION_FAILED" }
                && (
                    cause.Message.Contains("the tab closed", StringComparison.OrdinalIgnoreCase)
                    || cause.Message.Contains("the tab has closed", StringComparison.OrdinalIgnoreCase)
                );
            var noPage =
                cause is EngineException { Code: EngineErrorCodes.InvalidState }
                && cause.Message.Contains(TabSet.NoPageOpen, StringComparison.Ordinal);
            // The browser is asked last: only a failure about the tab is worth the question.
            return (tabClosed || noPage) && _failure is null && !_disposed && !_browser.IsConnected
                ? new EngineException(
                    EngineErrorCodes.EngineFailure,
                    label + ": CDP transport disconnected (" + cause.Message.Split('\n', 2)[0] + ")",
                    retryable: false,
                    cause
                )
                : null;
        }

        /// <summary>
        /// Upstream's <c>guard</c> bound as a mutation: the operation keeps its turn until <paramref name="work"/> settles, even when
        /// <paramref name="cancellationToken"/> ends at the deadline, so a page that opens late retires itself instead of joining a
        /// superseded surface. A cancelled caller is left to the queue's caller.
        /// </summary>
        private Task GuardMutationAsync(string label, CancellationToken cancellationToken, Func<Task> work) =>
            GuardMutationAsync(label, cancellationToken, async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            });

        /// <inheritdoc cref="GuardMutationAsync(string, CancellationToken, Func{Task})"/>
        private async Task<T> GuardMutationAsync<T>(
            string label,
            CancellationToken cancellationToken,
            Func<Task<T>> work
        )
        {
            if (_request.Value is { } request && request.Take())
            {
                var named = work;
                work = () => RunOnTabAsync(request, named, cancellationToken);
            }

            if (_failure is not null)
            {
                throw _failure;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                // A tab change already queued (a tab that closed, one a test showed) lands before the operation reads or acts on one.
                await SettleTabsAsync(label, cancellationToken).ConfigureAwait(false);
                var running = _persistent is null ? work() : RunPersistentAsync(label, cancellationToken, work);
                return await running.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // A persistent context keeps the port's OperationCanceledException for a caller's cancel (see COMPATIBILITY.md).
                if (
                    _persistent is null
                    && ex is OperationCanceledException
                    && cancellationToken.IsCancellationRequested
                )
                {
                    throw new EngineException(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false, ex);
                }

                if (ClassifyFailure(ex, label) is { } lost)
                {
                    throw lost;
                }

                throw;
            }
        }

        /// <summary>
        /// Runs one lifecycle mutation in queue order (upstream's <c>mutate</c>): the wait, including admission, is bounded by the
        /// operation's timeout, but its turn keeps the queue until it settles, even after the caller timed out. The signal handed to
        /// <paramref name="work"/> ends with the call's deadline too, so work that checks it retires a late page.
        /// </summary>
        private async Task<T> MutateAsync<T>(
            string label,
            OperationContext operation,
            CancellationToken cancellationToken,
            Func<OperationContext, CancellationToken, Task<T>> work
        )
        {
            var timeout = operation.Timeout ?? _actionTimeout;
            var started = _seams.Clock.GetTimestamp();
            var timeoutCts = new CancellationTokenSource(timeout, _seams.Clock);
            var timeoutSignal = timeoutCts.Token;
            var deadline = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                operation.Signal,
                timeoutSignal
            );
            var signal = deadline.Token;
            TimeoutSignals.Set(signal, timeoutSignal);
            var turn = _lifecycle.RunAsync(
                async () =>
                {
                    signal.ThrowIfCancellationRequested();
                    var left = timeout - _seams.Clock.GetElapsedTime(started);
                    if (left <= TimeSpan.Zero)
                    {
                        throw new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            label + " timed out",
                            retryable: false
                        );
                    }

                    var current = operation with
                    {
                        Timeout = left < Time.Unbounded ? left : Time.Unbounded,
                        Signal = signal,
                        TimeoutSignal = timeoutSignal,
                    };
                    return await work(current, signal).ConfigureAwait(false);
                },
                signal
            );
            // The queue turn owns the signals until it settles, even after the caller stopped waiting for it.
            _ = turn.ContinueWith(
                done =>
                {
                    _ = done.Exception;
                    TimeoutSignals.Remove(signal);
                    deadline.Dispose();
                    timeoutCts.Dispose();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );

            try
            {
                return await turn.WaitAsync(signal).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (signal.IsCancellationRequested)
            {
                throw AbortedMutation(label, ex, cancellationToken, timeoutSignal);
            }
            catch (EngineException ex)
                when (ex.Code == EngineErrorCodes.Cancelled
                    && signal.IsCancellationRequested
                    && !cancellationToken.IsCancellationRequested
                    && timeoutSignal.IsCancellationRequested
                )
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    label + " timed out",
                    retryable: false,
                    ex
                );
            }
        }

        /// <inheritdoc cref="MutateAsync{T}(string, OperationContext, CancellationToken, Func{OperationContext, CancellationToken, Task{T}})"/>
        private Task MutateAsync(
            string label,
            OperationContext operation,
            CancellationToken cancellationToken,
            Func<OperationContext, CancellationToken, Task> work
        ) => MutateAsync(label, operation, cancellationToken, async (current, signal) =>
            {
                await work(current, signal).ConfigureAwait(false);
                return true;
            });

        /// <summary>
        /// Bounds one call by the operation's timeout the way a plain <c>guard</c> does (upstream's <c>withConnectionBudget</c>):
        /// the wait ends at the deadline with <c>OPERATION_TIMEOUT</c>, while the work keeps its signal and retires what it opened
        /// late.
        /// </summary>
        private async Task<T> DeadlineAsync<T>(
            string label,
            OperationContext operation,
            CancellationToken cancellationToken,
            Func<CancellationToken, Task<T>> work
        )
        {
            var timeout = operation.Timeout ?? _actionTimeout;
            var timeoutCts = new CancellationTokenSource(timeout, _seams.Clock);
            var timeoutSignal = timeoutCts.Token;
            var deadline = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                operation.Signal,
                timeoutSignal
            );
            var signal = deadline.Token;
            TimeoutSignals.Set(signal, timeoutSignal);
            Task<T> running;
            try
            {
                signal.ThrowIfCancellationRequested();
                running = work(signal);
            }
            catch (Exception ex)
            {
                TimeoutSignals.Remove(signal);
                deadline.Dispose();
                timeoutCts.Dispose();
                if (ex is OperationCanceledException && signal.IsCancellationRequested)
                {
                    throw AbortedMutation(label, ex, cancellationToken, timeoutSignal);
                }

                throw;
            }

            _ = running.ContinueWith(
                done =>
                {
                    _ = done.Exception;
                    TimeoutSignals.Remove(signal);
                    deadline.Dispose();
                    timeoutCts.Dispose();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );

            try
            {
                return await running.WaitAsync(signal).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (signal.IsCancellationRequested)
            {
                throw AbortedMutation(label, ex, cancellationToken, timeoutSignal);
            }
            catch (EngineException ex)
                when (ex.Code == EngineErrorCodes.Cancelled
                    && signal.IsCancellationRequested
                    && !cancellationToken.IsCancellationRequested
                    && timeoutSignal.IsCancellationRequested
                )
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    label + " timed out",
                    retryable: false,
                    ex
                );
            }
        }

        private Exception AbortedMutation(
            string label,
            Exception cause,
            CancellationToken cancellationToken,
            CancellationToken timeout
        )
        {
            if (cancellationToken.IsCancellationRequested)
            {
                // A persistent context keeps the port's OperationCanceledException for a caller's cancel (see COMPATIBILITY.md).
                return _persistent is null
                    ? new EngineException(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false, cause)
                    : new OperationCanceledException(label + " cancelled", cause, cancellationToken);
            }

            if (timeout.IsCancellationRequested)
            {
                return new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    label + " timed out",
                    retryable: false,
                    cause
                );
            }

            return new EngineException(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false, cause);
        }

        private static readonly TimeSpan CancelGrace = TimeSpan.FromSeconds(1);

        private async Task<T> RunPersistentAsync<T>(
            string label,
            CancellationToken cancellationToken,
            Func<Task<T>> work
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_failure is not null)
            {
                throw _failure;
            }

            if (_recovery is null && _browser.IsConnected)
            {
                return await work().ConfigureAwait(false);
            }

            var started = _seams.Clock.GetTimestamp();
            // Read now: the operation's timeout signal is forgotten when its turn settles, which can be before the reconnect, still running, fails.
            var timeoutSignal = TimeoutSignals.For(cancellationToken);
            Task recovery;
            lock (_recoveryLock)
            {
                // Started on the pool, so the resolver, which is user code, never runs under the lock.
                recovery = _recovery ??= Task.Run(
                    () => ReconnectAsync(label, started, cancellationToken, timeoutSignal),
                    CancellationToken.None
                );
            }

            try
            {
                await recovery.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && _failure is not null)
            {
                // The reconnect this operation waited on was cancelled by the operation that started it.
                throw _failure;
            }

            lock (_recoveryLock)
            {
                if (_recovery == recovery)
                {
                    _recovery = null;
                }
            }

            // Recovery is the engine's own work, so it counts against the operation's budget.
            _operationStart.Value = started;
            return await work().ConfigureAwait(false);
        }

        /// <summary>
        /// Reconnects through <c>reconnectEndpoint</c> to the same browser and page,
        /// within the budget of the operation that found the transport dropped. Every
        /// observed ref is retired. A failure ends the attempt: a failed reconnect never
        /// quietly provisions another session.
        /// </summary>
        private async Task ReconnectAsync(
            string label,
            long started,
            CancellationToken cancellationToken,
            CancellationToken timeoutSignal
        )
        {
            var acquired = false;
            try
            {
                var previous = (_contextId!, _target);
                var size = _page?.ViewportSize is { } current
                    ? new ViewportSize { Width = current.Width, Height = current.Height }
                    : _viewport;
                foreach (var tab in _tabs.Open)
                {
                    tab.Observed = false;
                }

                Invalidate();
                _strict.Clear();
                try
                {
                    using var waiting = CancellationTokenSource.CreateLinkedTokenSource(
                        cancellationToken,
                        _lifetime.Token
                    );
                    await _networkGate.WaitAsync(waiting.Token).ConfigureAwait(false);
                    acquired = true;
                    // The open documents keep their fake clock, but Playwright's clock script and state belonged to the old connection:
                    // replaying the calls would run their timers again, so the attempt fails instead.
                    if (_clockState.Used)
                    {
                        throw RecoveryFailed("the page clock cannot be carried across a reconnect");
                    }

                    await VideoPageClosingAsync().ConfigureAwait(false);
                    var binding = await AttachWithinAsync(
                            _playwright,
                            _seams,
                            _persistent!.Reconnect,
                            _actionTimeout,
                            started,
                            previous,
                            label,
                            cancellationToken,
                            _lifetime.Token,
                            async candidate =>
                            {
                                // What the pages a reconnect finds log waits, until `RemapTabsAsync` maps them.
                                foreach (var existing in candidate.Context.Pages)
                                {
                                    _pageLogs.Hold(existing);
                                }

                                await ConfigureAsync(candidate.Context).ConfigureAwait(false);
                                await RemapTabsAsync(candidate.Context).ConfigureAwait(false);
                                if (candidate.Page is { } page)
                                {
                                    page.SetDefaultTimeout(ActionMs);
                                    if (size is { } viewport)
                                    {
                                        await SetViewportAsync(page, viewport.Width, viewport.Height)
                                            .ConfigureAwait(false);
                                    }

                                    // Emulation belongs to the CDP session that set it, so the new transport sets it again, on the app's own tabs too.
                                    await ApplyMediaAsync(page).ConfigureAwait(false);
                                    await EmulateOnOthersAsync(candidate.Context, page, ApplyMediaAsync)
                                        .ConfigureAwait(false);
                                    await VideoPageOpenedAsync(page).ConfigureAwait(false);
                                }
                            }
                        )
                        .ConfigureAwait(false);
                    _browser = binding.Browser;
                    _context = binding.Context;
                    _page = binding.Page;
                    _target = binding.Target;
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested || _lifetime.IsCancellationRequested)
                {
                    _failure = timeoutSignal.IsCancellationRequested
                        ? new EngineException(EngineErrorCodes.OperationTimeout, label + " timed out", retryable: false)
                        : new EngineException(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false);
                    throw;
                }
                catch (Exception ex)
                {
                    _failure =
                        ex is EngineException ? ex
                        : WebErrors.IsPlaywright(ex) ? WebErrors.Translate(ex, "connection")
                        : ex;
                    throw _failure;
                }
            }
            finally
            {
                if (acquired)
                {
                    _networkGate.Release();
                }
            }
        }

        /// <summary>
        /// Attaches, then runs <paramref name="prepare"/> on the candidate, all within what is
        /// left of <paramref name="budget"/> since <paramref name="started"/>: a resolver, dial,
        /// or configuration still pending at the deadline is cancelled, and the operation fails
        /// with <c>OPERATION_TIMEOUT</c>. A candidate that fails or arrives late is closed.
        /// </summary>
        private static async Task<SessionBinding> AttachWithinAsync(
            IPlaywright playwright,
            SessionSeams seams,
            Func<CancellationToken, Task<CdpTarget>> resolve,
            TimeSpan budget,
            long started,
            (string ContextId, TargetIdentity? Target)? previous,
            string label,
            CancellationToken cancellationToken,
            CancellationToken lifetime,
            Func<SessionBinding, Task> prepare
        )
        {
            TimeSpan Remaining() => budget - seams.Clock.GetElapsedTime(started);
            using var timer = new CancellationTokenSource(
                Remaining() > TimeSpan.Zero ? Remaining() : TimeSpan.Zero,
                seams.Clock
            );
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                lifetime,
                timer.Token
            );
            var token = deadline.Token;
            async Task<SessionBinding> AttachAndPrepareAsync()
            {
                var candidate = await AttachPersistentAsync(
                        playwright,
                        seams,
                        resolve,
                        Remaining,
                        previous,
                        label,
                        token
                    )
                    .ConfigureAwait(false);
                try
                {
                    await prepare(candidate).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return candidate;
                }
                catch
                {
                    await CloseQuietlyAsync(candidate.Browser).ConfigureAwait(false);
                    throw;
                }
            }

            var attach = AttachAndPrepareAsync();
            try
            {
                return await attach.WaitAsync(deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // A connection that arrives once the attach was abandoned is closed; a failure has no one to reach.
                _ = attach.ContinueWith(
                    static abandoned =>
                        abandoned.IsCompletedSuccessfully
                            ? CloseQuietlyAsync(abandoned.Result.Browser)
                            : Task.FromResult(abandoned.Exception),
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                );
                if (cancellationToken.IsCancellationRequested || lifetime.IsCancellationRequested)
                {
                    throw;
                }

                throw new EngineException(EngineErrorCodes.OperationTimeout, label + " timed out", retryable: false);
            }
        }

        /// <summary>
        /// Owns an uncommitted connection until its identity is proven; a cancelled or
        /// late connection is closed. With <paramref name="previous"/>, the browser must
        /// be the one the attempt rode and must still hold its exact page.
        /// </summary>
        private static async Task<SessionBinding> AttachPersistentAsync(
            IPlaywright playwright,
            SessionSeams seams,
            Func<CancellationToken, Task<CdpTarget>> resolve,
            Func<TimeSpan> remaining,
            (string ContextId, TargetIdentity? Target)? previous,
            string label,
            CancellationToken token
        )
        {
            token.ThrowIfCancellationRequested();
            var connection = await resolve(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(connection?.Endpoint))
            {
                throw RecoveryFailed("the endpoint is empty");
            }

            // The resolver's time is spent from the dial's budget, as from the operation's.
            var left = remaining();
            if (left <= TimeSpan.Zero)
            {
                throw new EngineException(EngineErrorCodes.OperationTimeout, label + " timed out", retryable: false);
            }

            var browser = await seams.ConnectCdp(playwright, connection, left, token).ConfigureAwait(false);

            // A connection whose owner gave up is detached at once, not when its next read returns.
            using var detach = token.Register(() => _ = CloseQuietlyAsync(browser));
            try
            {
                token.ThrowIfCancellationRequested();
                var session = await browser.NewBrowserCDPSessionAsync().ConfigureAwait(false);
                string? contextId;
                try
                {
                    var contexts = (await session.SendAsync("Target.getBrowserContexts").ConfigureAwait(false))!.Value;
                    if (contexts.GetProperty("browserContextIds").GetArrayLength() > 0)
                    {
                        throw RecoveryFailed("the remote browser must contain only its dedicated default context");
                    }

                    contextId = contexts.TryGetProperty("defaultBrowserContextId", out var id) ? id.GetString() : null;
                }
                finally
                {
                    await DetachQuietlyAsync(session).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                var context = browser.Contexts.FirstOrDefault()
                    ?? throw RecoveryFailed("the default context is missing");
                if (string.IsNullOrEmpty(contextId))
                {
                    throw RecoveryFailed("the default context identity is unavailable");
                }

                if (previous is { } prior && !string.Equals(contextId, prior.ContextId, StringComparison.Ordinal))
                {
                    throw RecoveryFailed("reconnectEndpoint returned a different browser");
                }

                // Playwright seeds custom selectors only in new contexts, so the default context a CDP attach rides needs its own.
                await seams.RegisterCdpSelectors(context, remaining(), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                // The recovered page is checked in the engine's world, as the document that changed while disconnected is caught there.
                PageWorld.MarkEngineContext(context);

                if (previous?.Target is not { } original)
                {
                    token.ThrowIfCancellationRequested();
                    return new SessionBinding(browser, context, null, contextId, null);
                }

                foreach (var page in context.Pages)
                {
                    var target = await TargetIdentityAsync(page).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (!string.Equals(target.TargetId, original.TargetId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!string.Equals(target.BrowserContextId, original.BrowserContextId, StringComparison.Ordinal))
                    {
                        throw RecoveryFailed("the original page belongs to a different context");
                    }

                    await RequireShadowTrackingAsync(page, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return new SessionBinding(browser, context, page, contextId, target);
                }

                throw RecoveryFailed("the original page no longer exists");
            }
            catch
            {
                await CloseQuietlyAsync(browser).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// The target of <paramref name="page"/>, or null once it has closed: a tab that closes
        /// while it is looked up logs nothing more, so it needs no identity, and the
        /// attempt does not fail for it. A tab still open that cannot be read fails.
        /// </summary>
        private static async Task<TargetIdentity?> OpenTargetIdentityAsync(IPage page)
        {
            try
            {
                return await TargetIdentityAsync(page).ConfigureAwait(false);
            }
            catch (Exception) when (page.IsClosed)
            {
                return null;
            }
        }

        /// <summary>Reads protocol identity, independent of URL, document contents, and tab order.</summary>
        /// <param name="page">The page whose target's identity is read.</param>
        /// <param name="awaitDetach">Whether to await the detach of the page's session. False is required when the page
        /// holds a paused request, because that detach does not answer.</param>
        private static async Task<TargetIdentity> TargetIdentityAsync(IPage page, bool awaitDetach = true)
        {
            var session = await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false);
            try
            {
                var info = (await session.SendAsync("Target.getTargetInfo").ConfigureAwait(false))!.Value.GetProperty(
                    "targetInfo"
                );
                return new TargetIdentity(
                    info.GetProperty("targetId").GetString()!,
                    info.TryGetProperty("browserContextId", out var context) ? context.GetString() : null,
                    info.TryGetProperty("openerId", out var opener) ? opener.GetString() : null
                );
            }
            finally
            {
                if (awaitDetach)
                {
                    await DetachQuietlyAsync(session).ConfigureAwait(false);
                }
                else
                {
                    _ = DetachQuietlyAsync(session);
                }
            }
        }

        /// <summary>A document that changed while disconnected never ran the closed-root hook, which observation needs.</summary>
        private static async Task RequireShadowTrackingAsync(IPage page, CancellationToken token)
        {
            foreach (var frame in page.Frames)
            {
                var tracked = await PageWorld
                    .FrameEvaluateAsync<bool>(frame, PageScript.TracksClosedShadowRoots)
                    .ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!tracked)
                {
                    throw new EngineException(
                        EngineErrorCodes.EngineFailure,
                        "CDP recovery failed: closed shadow root tracking is unavailable after a document changed while disconnected; locators need it",
                        retryable: false
                    );
                }
            }
        }

        /// <summary>A failed reconnect must never quietly provision another session.</summary>
        private static EngineException RecoveryFailed(string detail) =>
            new(EngineErrorCodes.EngineFailure, "CDP recovery failed: " + detail, retryable: false);

        private static async Task CloseQuietlyAsync(IBrowser browser)
        {
            try
            {
                await browser.CloseAsync().ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                // The connection is already gone.
            }
        }

        private static async Task DetachQuietlyAsync(ICDPSession session)
        {
            try
            {
                await session.DetachAsync().ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                // The target or connection is already gone.
            }
        }

        private IBrowserContext RequireContext()
        {
            if (_failure is not null)
            {
                throw _failure;
            }

            return _context ?? throw new EngineException(EngineErrorCodes.InvalidState, "The browser has no context.");
        }

        /// <summary>Hands one failure of a handler nobody awaits to the engine's event sink. Upstream's <c>emit({ type: 'error' })</c>.</summary>
        private void Report(Exception error) => _onEvent?.Invoke(new EngineEvent.Failure(error));

        /// <summary>
        /// Runs one handler on one request. The error is kept before an undecided
        /// request is aborted, so the step after the page saw the failure reports it.
        /// </summary>
        private async Task HandleRouteAsync(IRoute route, Func<IBrowserRoute, Task> handler)
        {
            var decision = new PlaywrightRoute(
                route,
                _configuredHeaders,
                _seams.FetchRoute,
                NoteRouteAbort,
                NoteRouteContinue,
                _context
            );
            try
            {
                await handler(decision).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _handlers.Fail(ex);
                if (!decision.Decided)
                {
                    await decision.AbortQuietlyAsync().ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Reads the body of a known response. A body the browser could not read
        /// faults with <c>ACTION_FAILED</c> naming the cause, never an empty string
        /// the server did not send. The browser reports the reason on the request
        /// (<c>net::ERR_CONTENT_LENGTH_MISMATCH</c> for a connection cut short of the
        /// declared length), and the error behind the read is the fallback, as for
        /// a redirect, whose body the browser never keeps.
        /// </summary>
        internal static async Task<byte[]> ReadResponseBodyAsync(
            string api,
            Func<Task<byte[]>> body,
            Func<string?> failure
        )
        {
            try
            {
                return await body().ConfigureAwait(false);
            }
            catch (PlaywrightException ex)
            {
                throw new TestException(
                    "ACTION_FAILED",
                    api + ": response body could not be read: " + (failure() ?? WebErrors.Message(ex)),
                    ex
                );
            }
        }

        /// <summary>The body read as UTF-8 text; a body that faults faults the text the same way, and the fault is observed here so an unread text does not report it again.</summary>
        internal static Task<string> AsText(Task<byte[]> bytes)
        {
            var text = bytes.ContinueWith(
                static done => Encoding.UTF8.GetString(done.GetAwaiter().GetResult()),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            _ = text.ContinueWith(
                static done => _ = done.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return text;
        }

        /// <summary>The most one upload carries to a browser on another machine (upstream's <c>MAX_REMOTE_UPLOAD_BYTES</c>, <c>actions.ts</c>).</summary>
        private const long MaxRemoteUploadBytes = 50L * 1024 * 1024;

        /// <summary>One file carried into the page by content, with the metadata a path carries (upstream's <c>FilePayload</c> of <c>actions.ts</c>).</summary>
        private sealed record UploadFile(
            string Name,
            string MimeType,
            byte[] Buffer,
            long? LastModified = null,
            string? RelativePath = null
        );

        /// <summary>
        /// Attaches files to a file input, or to a control that opens a native file chooser when clicked, such as a button over a
        /// hidden input (upstream's <c>uploadFiles</c>, <c>actions.ts</c>). A file input, or a node inside a <c>&lt;label&gt;</c> for
        /// one, takes the files directly, as Playwright retargets a label to its control. Anything else is clicked with the chooser
        /// already awaited, and fails <c>NOT_ACTIONABLE</c> if no chooser opens. Every step shares the operation's deadline, and a
        /// cancelled operation sets no files, even when its chooser opens after the cancel. A path that does not exist or sits
        /// under a directory the runner cannot search fails <c>INVALID_ARGUMENT</c> before anything is clicked. A path for a browser
        /// on another machine, and a directory for Firefox or WebKit on this one, is read here and carried to the page by content
        /// (upstream's <c>carryPaths</c> and <c>readForRemote</c>).
        /// </summary>
        private async Task UploadFilesAsync(IElementHandle element, IReadOnlyList<string> paths, OperationBudget budget)
        {
            var (resolved, directory) = ResolveUploadPaths(paths);
            var carried = await CarryPathsAsync(resolved, directory, budget.CancellationToken).ConfigureAwait(false);
            await UploadAsync(
                    element,
                    budget,
                    options => element.SetInputFilesAsync(resolved, options),
                    (chooser, options) => chooser.SetFilesAsync(resolved, options),
                    () => AttachAsync(element, resolved, directory, carried, budget),
                    input => AttachAsync(input, resolved, directory, carried, inDocument: false, budget),
                    preferAttach: carried is not null
                )
                .ConfigureAwait(false);
        }

        /// <summary>
        /// <see cref="UploadFilesAsync(IElementHandle, IReadOnlyList{string}, OperationBudget)"/> for in-memory files: upstream's one <c>uploadFiles</c>
        /// takes <c>string[] | payload[]</c>, and C# needs an overload for each. An empty MIME type takes upstream's <c>uploadMimeTypeForName</c>.
        /// </summary>
        private async Task UploadFilesAsync(
            IElementHandle element,
            IReadOnlyList<FilePayload> files,
            OperationBudget budget
        )
        {
            var uploaded = files
                .Select(file => new UploadFile(
                    file.Name,
                    string.IsNullOrEmpty(file.MimeType)
                        ? WebMime.UploadMimeTypeForName(file.Name) ?? "application/octet-stream"
                        : file.MimeType,
                    file.Buffer
                ))
                .ToList();
            var payloads = ToPlaywrightPayloads(uploaded);
            await UploadAsync(
                    element,
                    budget,
                    options => element.SetInputFilesAsync(payloads, options),
                    (chooser, options) => chooser.SetFilesAsync(payloads, options),
                    () => AttachAsync(element, null, false, uploaded, budget),
                    input => AttachAsync(input, null, false, uploaded, inDocument: false, budget)
                )
                .ConfigureAwait(false);
        }

        // Upstream's resolvePaths: the absolute paths, with their one directory or their files.
        private static (IReadOnlyList<string> Paths, bool Directory) ResolveUploadPaths(IReadOnlyList<string> paths)
        {
            var directories = 0;
            var resolved = new List<string>(paths.Count);
            foreach (var path in paths)
            {
                var absolute = ResolveUploadPath(path);
                if (WebSupport.StatPath(absolute, out var isFile) is { } failure)
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        "setInputFiles path does not exist or is under a directory the runner cannot search: "
                            + failure.Message,
                        failure
                    );
                }

                if (!isFile)
                {
                    directories++;
                }

                resolved.Add(absolute);
            }

            if (directories > 1)
            {
                throw new TestException("INVALID_ARGUMENT", "setInputFiles: Multiple directories are not supported");
            }

            if (directories == 1 && resolved.Count > 1)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "setInputFiles: File paths must be all files or a single directory"
                );
            }

            return (resolved, directories == 1);
        }

        private static string ResolveUploadPath(string path)
        {
            try
            {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            }
            catch (Exception cause) when (cause is ArgumentException or NotSupportedException or PathTooLongException)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "setInputFiles path does not exist or is under a directory the runner cannot search: "
                        + cause.Message,
                    cause
                );
            }
        }

        // Upstream's collectDirectoryFiles: every file under the directory, in name order, with its path from the root's own name.
        private static List<(string File, string? RelativePath)> CollectDirectoryFiles(string rootDir)
        {
            var rootName = Path.GetFileName(Path.TrimEndingDirectorySeparator(rootDir));
            var files = new List<(string File, string? RelativePath)>();
            void Walk(string directory, string prefix)
            {
                var entries = new DirectoryInfo(directory)
                    .EnumerateFileSystemInfos(
                        "*",
                        new EnumerationOptions
                        {
                            RecurseSubdirectories = false,
                            IgnoreInaccessible = false,
                            AttributesToSkip = 0,
                        }
                    )
                    .OrderBy(entry => entry.Name, StringComparer.CurrentCulture);
                foreach (var entry in entries)
                {
                    var full = Path.Combine(directory, entry.Name);
                    var relative = prefix + "/" + entry.Name;
                    var isLink = entry.LinkTarget is not null;
                    if (!isLink && entry is DirectoryInfo)
                    {
                        Walk(full, relative);
                    }
                    else if (!isLink || entry.ResolveLinkTarget(returnFinalTarget: true) is FileInfo)
                    {
                        files.Add((full, relative));
                    }
                }
            }

            Walk(rootDir, rootName);
            return files;
        }

        // Upstream's carryPaths: the contents to carry into the page, or null where the browser takes the paths themselves.
        private async Task<IReadOnlyList<UploadFile>?> CarryPathsAsync(
            IReadOnlyList<string> paths,
            bool directory,
            CancellationToken cancellationToken
        )
        {
            var remote = _options.Connect is not null || _options.Browser is not null;
            if (paths.Count == 0 || !(remote || (directory && _options.BrowserName != BrowserName.Chromium)))
            {
                return null;
            }

            var target =
                remote ? "a browser on another machine"
                : _options.BrowserName == BrowserName.Webkit ? "WebKit in a folder"
                : "Firefox in a folder";
            return await ReadForRemoteAsync(paths, directory, target, cancellationToken).ConfigureAwait(false);
        }

        // Upstream's readForRemote: the contents and metadata one upload carries into the page, within 50 MiB.
        private static async Task<IReadOnlyList<UploadFile>> ReadForRemoteAsync(
            IReadOnlyList<string> paths,
            bool directory,
            string target,
            CancellationToken cancellationToken
        )
        {
            var entries = directory
                ? CollectDirectoryFiles(paths[0])
                : paths.Select(file => (File: file, RelativePath: (string?)null)).ToList();
            var bytes = 0L;
            var carried = new List<UploadFile>(entries.Count);
            TestException TooLarge() =>
                new(
                    "INVALID_ARGUMENT",
                    $"setInputFiles: the files are larger than the {MaxRemoteUploadBytes / (1024 * 1024)} MB one upload carries to {target}"
                );
            foreach (var (file, relativePath) in entries)
            {
                byte[] content;
                long lastModified;
                try
                {
                    var info = new FileInfo(file);
                    var size = info.Length;
                    if (bytes + size > MaxRemoteUploadBytes)
                    {
                        throw TooLarge();
                    }

                    lastModified = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds();
                    content = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is not (E2EException or OperationCanceledException))
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"setInputFiles could not read {file}: {cause.Message}",
                        cause
                    );
                }

                bytes += content.Length;
                if (bytes > MaxRemoteUploadBytes)
                {
                    throw TooLarge();
                }

                carried.Add(
                    new UploadFile(
                        Path.GetFileName(file),
                        WebMime.MimeTypeForPath(file) ?? "",
                        content,
                        lastModified,
                        relativePath
                    )
                );
            }

            return carried;
        }

        private static List<Microsoft.Playwright.FilePayload> ToPlaywrightPayloads(IReadOnlyList<UploadFile> files) =>
            files
                .Select(file => new Microsoft.Playwright.FilePayload
                {
                    Name = file.Name,
                    MimeType = file.MimeType,
                    Buffer = file.Buffer,
                })
                .ToList();

        private static object[] ToScriptFiles(IReadOnlyList<UploadFile> files)
        {
            var script = new object[files.Count];
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                script[index] = new
                {
                    name = file.Name,
                    mimeType = file.MimeType,
                    base64 = Convert.ToBase64String(file.Buffer),
                    lastModified = file.LastModified,
                    relativePath = file.RelativePath,
                };
            }

            return script;
        }

        /// <summary>
        /// Sets the file input of <paramref name="element"/> in the page (upstream's <c>attach</c>, <c>actions.ts</c>), for a page whose
        /// built-in names break Playwright's own upload, and for files carried by content. Answers false, with nothing set, for local
        /// paths outside Chromium's engine world, which only CDP can set.
        /// </summary>
        private async Task<bool> AttachAsync(
            IElementHandle element,
            IReadOnlyList<string>? paths,
            bool directory,
            IReadOnlyList<UploadFile>? files,
            OperationBudget budget
        )
        {
            if (files is null && !PageWorld.IsTracked(element))
            {
                return false;
            }

            using var control = new ShownElement(
                await PageWorld.ElementEvaluateHandleAsync(element, PageScript.FileInputOf).ConfigureAwait(false)
                    ?? throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "setInputFiles: element is not attached to the DOM",
                        retryable: true
                    )
            );
            var input = await PageWorld.FileInputAsync(control.Element).ConfigureAwait(false);
            await AttachAsync(input, paths, directory, files, inDocument: true, budget).ConfigureAwait(false);
            return true;
        }

        // Upstream's <c>attach</c>. A file chooser's input need not be in the document (inDocument false).
        private static async Task AttachAsync(
            PageWorld.FileInput input,
            IReadOnlyList<string>? paths,
            bool directory,
            IReadOnlyList<UploadFile>? files,
            bool inDocument,
            OperationBudget budget
        )
        {
            var count = paths?.Count ?? files!.Count;
            budget.ThrowIfExpired();
            if (count == 0)
            {
                await budget
                    .WithinAsync(PageWorld.FileInputEvaluateAsync<object?>(input, PageScript.ClearFiles, inDocument))
                    .ConfigureAwait(false);
                return;
            }

            var kind = await budget
                .WithinAsync(PageWorld.FileInputEvaluateAsync<JsonElement>(input, PageScript.FileInputKind))
                .ConfigureAwait(false);
            var takesDirectory = kind.GetProperty("directory").GetBoolean();
            if (count > 1 && !kind.GetProperty("multiple").GetBoolean() && !takesDirectory)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "setInputFiles: Non-multiple file input can only accept single file"
                );
            }

            if (directory && !takesDirectory)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "setInputFiles: File input does not support directories, pass individual files instead"
                );
            }

            if (!directory && takesDirectory)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "setInputFiles: [webkitdirectory] input requires passing a path to a directory"
                );
            }

            if (files is null)
            {
                await budget
                    // Local paths reach only the engine world's inputs.
                    .WithinAsync(
                        PageWorld.SetFileInputFilesAsync((PageWorld.IsolatedFileInput)input, paths!, directory, budget)
                    )
                    .ConfigureAwait(false);
                return;
            }

            var scriptFiles = ToScriptFiles(files);

            // A cancelled or timed-out upload sets no files.
            budget.ThrowIfExpired();
            var inDirectory = input.IsolatedEngine && files.Any(file => file.RelativePath is not null);
            if (!inDirectory)
            {
                await budget
                    .WithinAsync(
                        PageWorld.FileInputEvaluateAsync<JsonElement?>(
                            input,
                            PageScript.SetFiles,
                            new
                            {
                                files = scriptFiles,
                                fireEvents = true,
                                inDocument,
                            }
                        )
                    )
                    .ConfigureAwait(false);
                return;
            }

            var attached = await budget
                .WithinAsync(
                    PageWorld.FileInputEvaluateAsync<JsonElement?>(
                        input,
                        PageScript.SetFiles,
                        new
                        {
                            files = scriptFiles,
                            fireEvents = false,
                            inDocument,
                        }
                    )
                )
                .ConfigureAwait(false);
            var stamped = await budget
                .WithinAsync(
                    PageWorld.FileInputEvaluateMainWorldAsync<bool>(
                        (PageWorld.IsolatedFileInput)input,
                        PageScript.SetRelativePaths,
                        attached
                    )
                )
                .ConfigureAwait(false);
            if (!stamped)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the file input selection changed before relative paths were set",
                    retryable: true
                );
            }

            var fired = await budget
                .WithinAsync(PageWorld.FileInputEvaluateAsync<bool>(input, PageScript.FireInputEvents, inDocument))
                .ConfigureAwait(false);
            if (!fired)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the file input selection changed before events were dispatched",
                    retryable: true
                );
            }
        }

        /// <summary>Waits until the file input takes files: enabled and not inert. Upstream's <c>waitReady(step, 'checkFileInput')</c>.</summary>
        private static async Task WaitForFileInputAsync(IElementHandle element, OperationBudget budget)
        {
            while (true)
            {
                var reason = await PageWorld
                    .ElementEvaluateAsync<string?>(element, PageScript.FileInputBlocked)
                    .ConfigureAwait(false);
                if (reason is null)
                {
                    return;
                }

                if (budget.PollWindowLeft <= TimeSpan.Zero)
                {
                    throw WebTouch.NotActionable("the element cannot take the action: " + reason);
                }

                await budget.DelayAsync(TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
            }
        }

        private async Task UploadAsync(
            IElementHandle element,
            OperationBudget budget,
            Func<ElementHandleSetInputFilesOptions, Task> setOnInput,
            Func<IFileChooser, FileChooserSetFilesOptions, Task> setOnChooser,
            Func<Task<bool>> attach,
            Func<PageWorld.FileInput, Task> attachToChooser,
            bool preferAttach = false
        )
        {
            if (await PageWorld.ElementEvaluateAsync<bool>(element, PageScript.IsFileInput).ConfigureAwait(false))
            {
                budget.ThrowIfExpired();
                await WaitForFileInputAsync(element, budget).ConfigureAwait(false);
                if (preferAttach && await attach().ConfigureAwait(false))
                {
                    return;
                }

                try
                {
                    await setOnInput(new ElementHandleSetInputFilesOptions { Timeout = budget.PlaywrightTimeout })
                        .ConfigureAwait(false);
                }
                catch (PlaywrightException ex) when (WebErrors.IsPageUtilityFailure(ex))
                {
                    // Playwright's ElementHandle upload runs in the page's main world, which the page's own built-in names broke before
                    // any file was set.
                    if (!await attach().ConfigureAwait(false))
                    {
                        throw;
                    }
                }

                return;
            }

            budget.ThrowIfExpired();
            if (PageWorld.IsTracked(element))
            {
                // Upstream's <c>withFileChooser</c>: the chooser's input is read over CDP and set in the engine world.
                await PageWorld
                    .WithFileChooserAsync(Page, ClickAsync, attachToChooser, budget, () => NoFileChooser(null))
                    .ConfigureAwait(false);
                return;

                // Upstream's <c>primaryTap</c>.
                Task ClickAsync() =>
                    _options.Touchscreen == true
                        ? WebTouch.TapNodeAsync(Page, element, 1, null, budget, () => _dialogs.HasOpenDialog)
                        : ClickControlAsync(element, "tap", budget, null);
            }

            var opened = Page.WaitForFileChooserAsync(
                new PageWaitForFileChooserOptions { Timeout = budget.PlaywrightTimeout }
            );

            // A click that fails first leaves this wait to time out on its own; nothing awaits it then, so its failure is observed here.
            _ = opened.ContinueWith(
                static wait => _ = wait.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            if (_options.Touchscreen == true)
            {
                await WebTouch
                    .TapNodeAsync(Page, element, 1, null, budget, () => _dialogs.HasOpenDialog)
                    .ConfigureAwait(false);
            }
            else
            {
                var uploadClick = new ElementHandleClickOptions { Timeout = budget.PlaywrightTimeout };
                if (await SubframePositionAsync(element, budget).ConfigureAwait(false) is { } uploadPosition)
                {
                    uploadClick.Position = uploadPosition.Position;
                    uploadClick.Force = uploadPosition.Force;
                }

                await element.ClickAsync(uploadClick).ConfigureAwait(false);
            }
            IFileChooser chooser;
            try
            {
                // On a loaded machine the deadline that wraps this upload can fire together with Playwright's timeout, which is the lead sooner.
                // Upstream's earlier timer always wins that race; here that deadline gives the same answer.
                chooser = await budget.AwaitingAsync(opened, () => NoFileChooser(null)).ConfigureAwait(false);
            }
            catch (System.TimeoutException ex)
            {
                throw NoFileChooser(ex);
            }

            budget.ThrowIfExpired();
            if (preferAttach)
            {
                // Files carried by content go to the chooser's input as to any other (upstream's <c>withFileChooser</c>).
                var input = await PageWorld.FileInputAsync(chooser.Element).ConfigureAwait(false);
                await attachToChooser(input).ConfigureAwait(false);
                return;
            }

            await setOnChooser(chooser, new FileChooserSetFilesOptions { Timeout = budget.PlaywrightTimeout })
                .ConfigureAwait(false);
        }

        private static EngineException NoFileChooser(Exception? cause) =>
            new(
                EngineErrorCodes.NotActionable,
                "upload clicked the control but it opened no file chooser",
                retryable: false,
                cause
            );

        /// <summary>What the page throws while a checkbox or radio and every one of its labels are unrendered, so a click could reach none of them yet (upstream's <c>UNRENDERED</c>).</summary>
        private const string Unrendered = "the control and its labels are not visible";

        /// <summary>
        /// Clicks a control with Playwright's actionability checks, through its own label when <c>PageScript.PickStandIn</c> names one
        /// (upstream's <c>clickControl</c>, <c>actions.ts</c>). The checks then run on the label, so anything else on top, such as a modal,
        /// still fails <c>NOT_ACTIONABLE</c>. The choice is read again until the control or a label renders, within the deadline.
        /// <paramref name="skip"/> is read once the pressed element is actionable: true presses nothing (upstream's <c>skip</c>).
        /// </summary>
        private async Task ClickControlAsync(
            IElementHandle element,
            string verb,
            OperationBudget budget,
            IEnumerable<KeyboardModifier>? modifiers,
            Func<Task<bool>>? skip = null
        )
        {
            IElementHandle? label = null;
            while (true)
            {
                // A cancelled operation reads and clicks nothing.
                budget.ThrowIfExpired();
                try
                {
                    var picked = await PageWorld
                        .ElementEvaluateHandleAsync(element, PageScript.PickStandIn, Unrendered)
                        .ConfigureAwait(false);
                    label = picked as IElementHandle;
                    if (label is null && picked is not null)
                    {
                        WebSupport.DisposeQuietly(picked);
                    }

                    break;
                }
                catch (PlaywrightException ex)
                    when (WebErrors.Message(ex).Contains(Unrendered, StringComparison.Ordinal))
                {
                    var left = budget.PollWindowLeft;
                    if (left <= TimeSpan.Zero)
                    {
                        throw new EngineException(
                            EngineErrorCodes.NotActionable,
                            verb + " did not become actionable in time: " + Unrendered,
                            retryable: false
                        );
                    }

                    var wait = TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds));
                    await budget.DelayAsync(wait < CheckPollInterval ? wait : CheckPollInterval).ConfigureAwait(false);
                }
            }

            if (label is null)
            {
                // The operation abandons this call when cancelled; a read still in flight then must not lead to a click (upstream's signal.throwIfAborted()).
                budget.ThrowIfExpired();
                var contentPoint = await PageWorld
                    .ElementEvaluateAsync<System.Text.Json.JsonElement?>(element, PageScript.FirstContentPoint)
                    .ConfigureAwait(false);
                budget.ThrowIfExpired();
                var options = new ElementHandleClickOptions
                {
                    Timeout = budget.PlaywrightTimeout,
                    Modifiers = modifiers,
                };
                Position? ownPosition = null;
                if (contentPoint is { ValueKind: System.Text.Json.JsonValueKind.Object } position)
                {
                    options.Position = ownPosition = new Position
                    {
                        X = (float)position.GetProperty("x").GetDouble(),
                        Y = (float)position.GetProperty("y").GetDouble(),
                    };
                }
                else if (await SubframePositionAsync(element, budget).ConfigureAwait(false) is { } subframePosition)
                {
                    options.Position = subframePosition.Position;
                    options.Force = subframePosition.Force;
                }

                if (await ClickNodeAsync(element, ownPosition, new(modifiers), budget, skip).ConfigureAwait(false))
                {
                    return;
                }

                options.Timeout = budget.PlaywrightTimeout;
                await element.ClickAsync(options).ConfigureAwait(false);
                return;
            }

            try
            {
                var point = await PageWorld
                    .ElementEvaluateAsync<System.Text.Json.JsonElement?>(label, PageScript.ControlPoint)
                    .ConfigureAwait(false);
                budget.ThrowIfExpired();
                var options = new ElementHandleClickOptions
                {
                    Timeout = budget.PlaywrightTimeout,
                    Modifiers = modifiers,
                };
                if (point is { ValueKind: System.Text.Json.JsonValueKind.Object } position)
                {
                    options.Position = new Position
                    {
                        X = (float)position.GetProperty("x").GetDouble(),
                        Y = (float)position.GetProperty("y").GetDouble(),
                    };
                }

                if (await ClickNodeAsync(label, options.Position, new(modifiers), budget, skip).ConfigureAwait(false))
                {
                    return;
                }

                options.Timeout = budget.PlaywrightTimeout;
                await label.ClickAsync(options).ConfigureAwait(false);
            }
            finally
            {
                WebSupport.DisposeQuietly(label);
            }
        }

        /// <summary>A press of the mouse: what <see cref="MoveOverNodeAsync"/> sends where the pointer is.</summary>
        private readonly record struct MousePress(
            IEnumerable<KeyboardModifier>? Modifiers,
            MouseButton Button = MouseButton.Left,
            int Count = 1,
            TimeSpan Hold = default
        );

        /// <summary>
        /// Moves the pointer onto an element in a child frame whose parent document shows a layer over it as the pointer enters the frame,
        /// as a video player shows its controls, or that the pointer's arrival disables, waits for the layer to go and presses there (upstream's <c>moveOverNode</c> and the press
        /// after it). False, with nothing pressed, for every other element: its Playwright click presses it. Playwright's click checks the
        /// parents before it moves, and each of its moves announces the pointer to the frame again, which shows the layer again. Upstream
        /// does not move a pointer that is already at the point either.
        /// </summary>
        [SlopwatchSuppress("SW003", "A watch whose document went away took its observer with it")]
        private static async Task<bool> MoveOverNodeAsync(
            IElementHandle element,
            Position? position,
            MousePress press,
            OperationBudget budget
        )
        {
            var frame = await PageWorld.OwnerFrameAsync(element).ConfigureAwait(false);
            budget.ThrowIfExpired();
            if (frame?.ParentFrame is not { } parent)
            {
                return false;
            }

            var watches = new List<IJSHandle>();
            try
            {
                // Playwright's click waits for an element to show, which a move alone does not.
                // A display: contents element is aimed by the caller's actionability check: Playwright's hover cannot scroll to it.
                if (
                    !await element.IsVisibleAsync().ConfigureAwait(false)
                    || await WebTouch.IsDisplayContentsAsync(element, budget).ConfigureAwait(false)
                )
                {
                    return false;
                }

                // In script: Playwright's scroll first waits for the element to be stable, which a frame the browser does not draw while it is off
                // screen never is. The page's own `scrollIntoView` is not the browser's.
                await PageWorld
                    .ElementEvaluateAsync<object?>(
                        element,
                        "(element) => Element.prototype.scrollIntoView.call(element, { block: 'nearest', inline: 'nearest', behavior: 'instant' })"
                    )
                    .ConfigureAwait(false);
                await WatchPointerAsync(element, frame, position, watches).ConfigureAwait(false);
                if (watches.Count == 0)
                {
                    return false;
                }

                // Playwright's click waits for a disabled element to be enabled.
                if (!await element.IsEnabledAsync().ConfigureAwait(false))
                {
                    return false;
                }

                // A layer that is there before the pointer arrives is the press's own check's to wait for and report.
                if ((await HitTestAsync(watches, frame.Page).ConfigureAwait(false)).Covered)
                {
                    return false;
                }

                // Only the move: what takes the pointer is checked below, or by the press's own click.
                await element
                    .HoverAsync(
                        new ElementHandleHoverOptions
                        {
                            Timeout = budget.PlaywrightTimeout,
                            Position = position,
                            Modifiers = press.Modifiers,
                            Force = true,
                        }
                    )
                    .ConfigureAwait(false);

                // The parent hears of the pointer after the frame does: give it two frames to show what it shows.
                await PageWorld.FrameRunAsync(parent, TwoFrames).ConfigureAwait(false);
                var hovered = await element.BoundingBoxAsync().ConfigureAwait(false);
                // With no layer, the press is Playwright's, unless the pointer's arrival disabled the element: it takes the press it had accepted,
                // as upstream's <c>moveOverNode</c> then presses without reading its state again.
                if (
                    !await ConfirmUnderPointerAsync(watches, frame.Page, budget).ConfigureAwait(false)
                    && await element.IsEnabledAsync().ConfigureAwait(false)
                )
                {
                    return false;
                }

                // The press goes where the pointer is, so the element must still be there and take it.
                var now = await element.BoundingBoxAsync().ConfigureAwait(false);
                if (
                    hovered is null
                    || now is null
                    || (now.X, now.Y, now.Width, now.Height) != (hovered.X, hovered.Y, hovered.Width, hovered.Height)
                    || (await HitTestAsync(watches, frame.Page).ConfigureAwait(false)).Covered
                    || !await PageWorld
                        .ElementEvaluateAsync<bool>(
                            element,
                            """
                            (element, at) => {
                              const rect = element.getBoundingClientRect();
                              const hit = element.getRootNode().elementFromPoint(rect.left + (at?.x ?? 0.5) * rect.width, rect.top + (at?.y ?? 0.5) * rect.height);
                              return hit !== null && (element === hit || element.contains(hit) || [...(element.labels ?? [])].some((label) => label.contains(hit)));
                            }
                            """,
                            position is null ? null : new { x = position.X / now.Width, y = position.Y / now.Height }
                        )
                        .ConfigureAwait(false)
                )
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "another element is under the pointer",
                        retryable: true
                    );
                }
            }
            catch (PlaywrightException ex) when (WebErrors.IsPageUtilityFailure(ex))
            {
                // The page shadows the built-ins Playwright's helpers read with: nothing was pressed, and the press goes on as for any element.
                return false;
            }
            finally
            {
                foreach (var watch in watches)
                {
                    try
                    {
                        await watch.EvaluateAsync("(watch) => watch.observer.disconnect()").ConfigureAwait(false);
                    }
                    catch (PlaywrightException)
                    {
                        // The document that held it went away, and the observer with it.
                    }

                    WebSupport.DisposeQuietly(watch);
                }
            }

            budget.ThrowIfExpired();
            await PressAsync(frame.Page, press, budget).ConfigureAwait(false);
            return true;
        }

        /// <summary>
        /// Presses an element itself (upstream's <c>clickNode</c>): after <see cref="MoveOverNodeAsync"/>, or else with the mouse at the
        /// point upstream's actionability check finds, under upstream's press guard. A press the guard kept from the app is made again;
        /// one that may have reached it is not. False, with nothing pressed, only for a page whose built-ins defeat the guard: its
        /// Playwright click presses it.
        /// </summary>
        [SlopwatchSuppress("SW003", "A page the press closed holds no key left to release")]
        private async Task<bool> ClickNodeAsync(
            IElementHandle element,
            Position? position,
            MousePress press,
            OperationBudget budget,
            Func<Task<bool>>? skip = null
        )
        {
            if (skip is not null)
            {
                await WebTouch
                    .ActionableTargetAsync(
                        Page,
                        element,
                        budget,
                        enabled: true,
                        scroll: true,
                        () => _dialogs.HasOpenDialog,
                        followFrame: true
                    )
                    .ConfigureAwait(false);
                if (await skip().ConfigureAwait(false))
                {
                    return true;
                }
            }

            if (await MoveOverNodeAsync(element, position, press, budget).ConfigureAwait(false))
            {
                return true;
            }

            if (press.Modifiers?.ToList() is not { Count: > 0 } modifiers)
            {
                return await ClickGuardedAsync().ConfigureAwait(false);
            }

            // The node is checked before the modifiers go down, so a page that enables it while one is held does not get the press.
            await WebTouch
                .ActionableTargetAsync(Page, element, budget, enabled: true, scroll: true, () => _dialogs.HasOpenDialog)
                .ConfigureAwait(false);
            var page = Page;
            bool? clicked = null;
            try
            {
                // Upstream's <c>withModifiers</c> with <c>replace</c>: a modifier the caller already holds stays down afterwards.
                await WebTouch
                    .WithModifiersAsync(
                        page,
                        modifiers.ConvertAll(static modifier => Enum.Parse<KeyModifier>(modifier.ToString())),
                        replace: true,
                        async () => clicked = await ClickGuardedAsync().ConfigureAwait(false)
                    )
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException) when (clicked is not null && page.IsClosed)
            {
                // The press closed its page, which holds no key anymore.
            }

            return clicked == true;

            // A look or a guard call the deadline or a cancel gave up on can still start the guard in the page: stop it, so it
            // never keeps a later press from another element. Not awaited, since a stuck page answers no call.
            async Task<bool> ClickGuardedAsync()
            {
                try
                {
                    return await GuardedClickAsync(element, position, press, budget, skip).ConfigureAwait(false);
                }
                catch
                {
                    _ = PressGuardedAsync(element);
                    throw;
                }
            }
        }

        /// <summary>The loop of <see cref="ClickNodeAsync"/>, with the modifiers held (upstream's <c>run</c> in <c>clickNode</c>).</summary>
        [SlopwatchSuppress("SW003", "A press that closed its page was taken, as upstream counts it")]
        private async Task<bool> GuardedClickAsync(
            IElementHandle element,
            Position? position,
            MousePress press,
            OperationBudget budget,
            Func<Task<bool>>? skip
        )
        {
            var page = Page;
            var presses = PressInputs.Of(page);
            var inputs = 2 * press.Count;
            var misses = 0;
            while (true)
            {
                // .NET-only: the port's calls are slower than upstream's DevTools ones, so a page that reacts to the scroll that
                // found the element (turns off pointer events) can do so before every press. A growing pause lets it finish.
                if (misses > 0)
                {
                    await WebTouch.CoveredPauseAsync(misses, budget).ConfigureAwait(false);
                }

                // A caller's own position, or a `skip` to read first, is pressed after its own guard call.
                var target = await WebTouch
                    .ActionableTargetAsync(
                        page,
                        element,
                        budget,
                        enabled: true,
                        scroll: true,
                        () => _dialogs.HasOpenDialog,
                        followFrame: true,
                        // A `skip` to read first is pressed after its own guard call.
                        guard: skip is null,
                        position: position
                    )
                    .ConfigureAwait(false);

                // Upstream reads `skip` again after each new look: the app can have changed the state between two presses.
                if (misses > 0 && skip is not null && await skip().ConfigureAwait(false))
                {
                    return true;
                }

                if (target.Framed)
                {
                    await MoveOntoAsync(element, target.Point, budget).ConfigureAwait(false);
                }

                var settledBefore = presses.PressInputsSettled;
                string? missed;
                try
                {
                    // The point is known in the element's own frame.
                    missed = target.Guarded
                        ? ""
                        : await budget.WithinAsync(GuardPressAsync(element, target.Local)).ConfigureAwait(false);
                }
                catch (PlaywrightException ex) when (WebErrors.IsPageUtilityFailure(ex))
                {
                    // The page shadows the built-ins Playwright's helpers read with: nothing was pressed, and the press goes on as for any element.
                    return false;
                }

                // Upstream's missedUnderPointer: nothing is sent to an element that moved or was covered since it was found.
                if (missed is { Length: > 0 })
                {
                    if (budget.PollWindowLeft <= TimeSpan.Zero)
                    {
                        throw WebTouch.NotActionable(
                            "the element cannot take the action: the element moved, was covered, or stopped taking the action as the pointer reached it: "
                                + missed
                        );
                    }

                    misses++;
                    continue;
                }

                PressVerdict verdict;
                EngineException? timeout = null;
                var replaced = false;
                try
                {
                    budget.ThrowIfExpired();
                    replaced = await WebTouch
                        .AfterActionAsync(
                            page,
                            budget,
                            () => _dialogs.HasOpenDialog,
                            // The lead ahead of the deadline, as Playwright's own timeout has: the guard's verdict is still read and
                            // answers, not the deadline around the whole action.
                            () =>
                                presses
                                    .ClickAsync(page, target.Point, press.Button, press.Count)
                                    .WaitAsync(
                                        TimeSpan.FromMilliseconds(budget.PlaywrightTimeout),
                                        budget.CancellationToken
                                    )
                        )
                        .ConfigureAwait(false);
                }
                catch (PlaywrightException) when (page.IsClosed && page.Context.Browser is not { IsConnected: false })
                {
                    // The press was sent and closed its page: it was taken, as a press that took its document away is.
                }
                catch (PlaywrightException ex) when (WebErrors.IsTargetClosed(ex))
                {
                    // The browser went away with the press on its way.
                    throw new EngineException(
                        EngineErrorCodes.ActionMayHaveCommitted,
                        "the browser closed during the press",
                        retryable: false,
                        ex
                    );
                }
                catch (System.TimeoutException ex)
                {
                    timeout = new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        "the press timed out before the page answered",
                        retryable: false,
                        ex
                    );
                }
                finally
                {
                    // A new document took the guard with it: a press that took its document away counts as taken, and asking the element
                    // that is gone would spend the time the action has left.
                    verdict = replaced
                        ? new PressVerdict(true, "", 0)
                        : await PressGuardedAsync(element).ConfigureAwait(false);
                }

                var mayHaveLanded = verdict.Blocked < inputs || presses.PressInputsSent - settledBefore != inputs;
                if (timeout is not null && (verdict.Ok || mayHaveLanded))
                {
                    ExceptionDispatchInfo.Throw(timeout);
                }

                if (verdict.Ok)
                {
                    return true;
                }

                missed =
                    "the element moved, was covered, or stopped taking the action as the pointer pressed it: "
                    + verdict.Reason;
                if (mayHaveLanded)
                {
                    throw new EngineException(
                        EngineErrorCodes.ActionMayHaveCommitted,
                        "a press may have landed elsewhere: " + missed,
                        retryable: false
                    );
                }

                if (timeout is not null)
                {
                    throw WebTouch.NotActionable("the element cannot take the action: " + missed);
                }

                if (budget.PollWindowLeft <= TimeSpan.Zero)
                {
                    throw WebTouch.NotActionable("the element cannot take the action: " + missed);
                }

                misses++;
            }
        }

        /// <summary>
        /// Moves the pointer onto an element of a frame another renderer draws until that frame gets the moves (upstream's
        /// <c>moveOnto</c> and <c>parentCaughtMove</c>): a browser still drawing the frame sends the pointer to its parent, where a press
        /// would land unseen by the guard.
        /// </summary>
        private async Task MoveOntoAsync(IElementHandle element, Point point, OperationBudget budget)
        {
            var frame = await PageWorld.OwnerFrameAsync(element).ConfigureAwait(false);
            while (frame is not null && await ParentCaughtMoveAsync(frame, point, budget).ConfigureAwait(false))
            {
                if (budget.PollWindowLeft < TimeSpan.FromMilliseconds(2 * WebTouch.FrameMs))
                {
                    throw WebTouch.NotActionable(
                        "the element cannot take the action: the browser does not send the pointer to its frame yet"
                    );
                }

                await budget.DelayAsync(TimeSpan.FromMilliseconds(WebTouch.FrameMs)).ConfigureAwait(false);
            }
        }

        /// <summary>Whether a move to <paramref name="point"/> reached a parent document's frame element instead of the frame it holds.</summary>
        private static async Task<bool> ParentCaughtMoveAsync(IFrame frame, Point point, OperationBudget budget)
        {
            var watches = new List<IJSHandle>();
            try
            {
                for (var child = frame; child.ParentFrame is not null; child = child.ParentFrame)
                {
                    if (!await PageWorld.IsOutOfProcessAsync(child).ConfigureAwait(false))
                    {
                        continue;
                    }

                    var owner = await PageWorld.FrameElementAsync(child).ConfigureAwait(false);
                    try
                    {
                        watches.Add(
                            await budget
                                .WithinAsync(
                                    PageWorld.ElementEvaluateJsHandleAsync(
                                        owner,
                                        OwnBuiltins.WithOwnBuiltins(WatchFrameMoves)
                                    )
                                )
                                .ConfigureAwait(false)
                        );
                    }
                    finally
                    {
                        WebSupport.DisposeQuietly(owner);
                    }
                }

                if (watches.Count == 0)
                {
                    return false;
                }

                await budget
                    .WithinAsync(frame.Page.Mouse.MoveAsync((float)point.X, (float)point.Y))
                    .ConfigureAwait(false);
                var caught = false;
                foreach (var watch in watches)
                {
                    caught |= await budget
                        .WithinAsync(watch.EvaluateAsync<bool>("(watch) => watch.stop()"))
                        .ConfigureAwait(false);
                }

                return caught;
            }
            finally
            {
                foreach (var watch in watches)
                {
                    WebSupport.DisposeQuietly(watch);
                }
            }
        }

        private const string WatchFrameMoves = """
            (frame) => {
              const types = ['pointerover', 'pointermove'];
              const watch = { reached: false, stop: () => {
                for (const type of types) frame.removeEventListener(type, record, true);
                return watch.reached;
              } };
              const record = (event) => { if (event.isTrusted) watch.reached = true; };
              for (const type of types) frame.addEventListener(type, record, true);
              return watch;
            }
            """;

        /// <summary>
        /// Starts the watch on the element's document that judges its next press (upstream's <c>guardPress</c>). With
        /// <paramref name="point"/>, in the element's frame, the element is first checked to take a press there still (upstream's
        /// <c>checkPressable</c>): the reason it does not is returned and no watch starts. Empty once the watch runs.
        /// </summary>
        private static Task<string?> GuardPressAsync(IElementHandle element, Point? point) =>
            PageWorld.ElementEvaluateAsync<string?>(
                element,
                PageScript.TouchProbe,
                new
                {
                    op = "guardPress",
                    closedRootsKey = DocumentScripts.ClosedShadowRootsKey,
                    x = point?.X,
                    y = point?.Y,
                }
            );

        /// <summary>
        /// The verdict of <see cref="GuardPressAsync"/>'s watch, which is stopped (upstream's <c>pressGuarded</c>). A press that took
        /// its document away, or one that left a dialog open that blocks the page, counts as taken; the watch is stopped all the same,
        /// once the page answers.
        /// </summary>
        private async Task<PressVerdict> PressGuardedAsync(IElementHandle element)
        {
            var read = PageWorld.ElementEvaluateAsync<JsonElement>(
                element,
                PageScript.TouchProbe,
                new { op = "pressGuarded" }
            );
            if (_dialogs.HasOpenDialog)
            {
                _ = read.ContinueWith(
                    static done => _ = done.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                return new PressVerdict(true, "", 0);
            }

            try
            {
                var verdict = await read.ConfigureAwait(false);
                return new PressVerdict(
                    verdict.GetProperty("ok").GetBoolean(),
                    verdict.GetProperty("reason").GetString()!,
                    verdict.GetProperty("blocked").GetInt32()
                );
            }
            // The press took its document away (upstream's <c>.catch</c> counts any failed read as taken).
            catch (Exception ex)
                when (ex is PlaywrightException or EngineException { Code: EngineErrorCodes.NodeStale })
            {
                return new PressVerdict(true, "", 0);
            }
        }

        /// <summary>Upstream's <c>PressVerdict</c>: whether the press was judged to reach the element, and how many of its inputs were kept from the app.</summary>
        private sealed record PressVerdict(bool Ok, string Reason, int Blocked);

        /// <summary>
        /// Whether a parent document drew a layer over the point as the pointer moved there, once it is gone (upstream's
        /// <c>confirmUnderPointer</c>). False for a point no layer covered. A layer that stays fails the press when the operation's time ends.
        /// </summary>
        private static async Task<bool> ConfirmUnderPointerAsync(
            List<IJSHandle> watches,
            IPage page,
            OperationBudget budget
        )
        {
            var (shown, covered) = await HitTestAsync(watches, page).ConfigureAwait(false);
            while (covered)
            {
                if (budget.PollWindowLeft <= TimeSpan.Zero)
                {
                    throw new EngineException(
                        EngineErrorCodes.NotActionable,
                        "the element cannot take the action: a parent document draws another element over its frame",
                        retryable: false
                    );
                }

                await budget.DelayAsync(TimeSpan.FromMilliseconds(WebTouch.FrameMs)).ConfigureAwait(false);
                (_, covered) = await HitTestAsync(watches, page).ConfigureAwait(false);
            }

            return shown;
        }

        /// <summary>Starts, in each parent document, a watch for a layer drawn over the point a press of the element would use.</summary>
        private static async Task WatchPointerAsync(
            IElementHandle element,
            IFrame frame,
            Position? position,
            List<IJSHandle> watches
        )
        {
            if (await element.BoundingBoxAsync().ConfigureAwait(false) is not { } box)
            {
                return;
            }

            var x = box.X + (position?.X ?? box.Width / 2);
            var y = box.Y + (position?.Y ?? box.Height / 2);
            for (var child = frame; child.ParentFrame is not null; child = child.ParentFrame)
            {
                var owner = await PageWorld.FrameElementAsync(child).ConfigureAwait(false);
                try
                {
                    if (await owner.BoundingBoxAsync().ConfigureAwait(false) is { Width: > 0, Height: > 0 } drawn)
                    {
                        watches.Add(
                            await PageWorld
                                .ElementEvaluateJsHandleAsync(
                                    owner,
                                    """
                                    (frame, at) => {
                                      const covered = () => {
                                        const rect = frame.getBoundingClientRect();
                                        const hit = frame.getRootNode().elementFromPoint(rect.left + at.x * rect.width, rect.top + at.y * rect.height);
                                        return hit !== null && hit !== frame;
                                      };
                                      const watch = { shown: false, covered, observer: new MutationObserver(() => { watch.shown ||= covered(); }) };
                                      watch.observer.observe(frame.getRootNode(), { subtree: true, childList: true, attributes: true });
                                      return watch;
                                    }
                                    """,
                                    new { x = (x - drawn.X) / drawn.Width, y = (y - drawn.Y) / drawn.Height }
                                )
                                .ConfigureAwait(false)
                        );
                    }
                }
                finally
                {
                    WebSupport.DisposeQuietly(owner);
                }
            }
        }

        private static async Task<(bool Shown, bool Covered)> HitTestAsync(List<IJSHandle> watches, IPage page)
        {
            var shown = false;
            var covered = false;
            foreach (var watch in watches)
            {
                var state = await PageWorld
                    .HandleEvaluateAsync<bool[]>(
                        watch,
                        page,
                        "(watch) => { const now = watch.covered(); watch.shown ||= now; return [watch.shown, now]; }"
                    )
                    .ConfigureAwait(false);
                shown |= state[0];
                covered |= state[1];
            }

            return (shown, covered);
        }

        private static async Task PressAsync(IPage page, MousePress press, OperationBudget budget)
        {
            var presses = PressInputs.Of(page);
            async Task ClicksAsync()
            {
                for (var click = 1; click <= press.Count; click++)
                {
                    budget.ThrowIfExpired();
                    var down = new MouseDownOptions { Button = press.Button, ClickCount = click };
                    await presses.SendPressInputAsync(1, () => page.Mouse.DownAsync(down)).ConfigureAwait(false);
                    if (press.Hold > TimeSpan.Zero)
                    {
                        // Upstream's <c>longPress</c>: a hold the budget cuts short is released without a click.
                        try
                        {
                            // Read inside the try: it throws on a cancel, with the button already down.
                            var time = TimeSpan.FromTicks(Math.Min(press.Hold.Ticks, budget.PollWindowLeft.Ticks));
                            await budget.DelayAsync(time).ConfigureAwait(false);
                            if (time < press.Hold)
                            {
                                throw new EngineException(
                                    EngineErrorCodes.OperationTimeout,
                                    $"the press was released after {Math.Round(time.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture)}ms of {Math.Round(press.Hold.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture)}ms: the step's timeout ran out",
                                    retryable: false
                                );
                            }
                        }
                        catch
                        {
                            await ReleaseGivenUpPressAsync(page).ConfigureAwait(false);
                            throw;
                        }
                    }

                    var up = new MouseUpOptions { Button = press.Button, ClickCount = click };
                    await presses.SendPressInputAsync(1, () => page.Mouse.UpAsync(up)).ConfigureAwait(false);
                }
            }

            if (press.Modifiers?.ToList() is not { Count: > 0 } modifiers)
            {
                await ClicksAsync().ConfigureAwait(false);
                return;
            }

            // Upstream's <c>withModifiers</c> with <c>replace</c>: a modifier the caller already holds stays down afterwards.
            await WebTouch
                .WithModifiersAsync(
                    page,
                    modifiers.ConvertAll(static modifier => Enum.Parse<KeyModifier>(modifier.ToString())),
                    replace: true,
                    ClicksAsync
                )
                .ConfigureAwait(false);
        }

        private const string TwoFrames =
            "() => new Promise((done) => { requestAnimationFrame(() => requestAnimationFrame(() => done())); setTimeout(done, 100); })";

        /// <summary>The <see cref="Position"/> Playwright aims at for a child-frame target, and whether it must skip its own hit test (<c>Force</c>).</summary>
        private sealed record SubframeAim(Position Position, bool Force);

        /// <summary>
        /// The padding-box <see cref="Position"/> Playwright's pointer action takes (its own border box plus
        /// <c>getElementBorderWidth</c>), so Playwright aims <see cref="WebTouch.TrySubframeClickPointAsync"/>'s page point while keeping
        /// its actionability checks and retries. <c>Force</c> is set when the frame is drawn scaled (CSS zoom, scale or rotate on the frame
        /// element or an ancestor): Playwright's hit-target check subtracts the frame's box from the page point without undoing that scale,
        /// so it would hit the wrong point in the frame (e2e-inc/e2e#4031, issue #4505). Null for a main-frame target or when the frame
        /// could not be read. .NET-only: upstream's CDP engine dispatches input at the page point itself.
        /// </summary>
        private async Task<SubframeAim?> SubframePositionAsync(IElementHandle element, OperationBudget budget)
        {
            if (
                await WebTouch.TrySubframeClickPointAsync(Page, element, budget).ConfigureAwait(false) is not { } target
            )
            {
                return null;
            }

            try
            {
                var box = await budget.WithinAsync(element.BoundingBoxAsync()).ConfigureAwait(false);
                if (box is null)
                {
                    return null;
                }

                var border = await budget
                    .WithinAsync(PageWorld.ElementEvaluateAsync<JsonElement>(element, PageScript.BorderWidth))
                    .ConfigureAwait(false);
                var left =
                    border.ValueKind == JsonValueKind.Object && border.TryGetProperty("left", out var l)
                        ? l.GetDouble()
                        : 0;
                var top =
                    border.ValueKind == JsonValueKind.Object && border.TryGetProperty("top", out var t)
                        ? t.GetDouble()
                        : 0;
                return new SubframeAim(
                    new Position
                    {
                        X = (float)(target.Point.X - box.X - left),
                        Y = (float)(target.Point.Y - box.Y - top),
                    },
                    target.Scaled
                );
            }
            catch (Exception ex) when (ex is EngineException || WebErrors.IsPlaywright(ex))
            {
                // Playwright's own click handles a detached or gone element with its own wording; a failed read leaves the point it computes.
                return null;
            }
        }

        /// <summary>How often a check or uncheck reads the control's state after the click.</summary>
        private static readonly TimeSpan CheckPollInterval = TimeSpan.FromMilliseconds(100);

        /// <summary>
        /// Sets a checkbox, switch, or radio to <paramref name="checked"/> with one click, as
        /// Playwright's <c>check</c> does, apart from the reads after the click. Playwright
        /// reads the state once; here it is polled until just before the operation's deadline, so a
        /// control that commits its new state after an await or a timer passes, and one that
        /// never changes fails at the deadline. A control that is gone by the first read (an
        /// app that swaps a picked radio for its selected view, or navigates on change) took
        /// the click, so the action is done, where Playwright reports it detached as if the
        /// click never happened. One that goes later, still in its old state, may have been
        /// replaced for any reason, so it fails rather than passing on a click the app
        /// rejected. Whatever took its place is not read: the next observation or assertion
        /// shows it, as it does after a tap. The reads and the click share one element, so
        /// the state before and after the click is one control's.
        /// </summary>
        private async Task SetCheckedAsync(IElementHandle element, bool @checked, OperationBudget budget)
        {
            var verb = @checked ? "check" : "uncheck";
            IElementHandle? control = null;
            IJSHandle? watch = null;
            var settled = false;
            try
            {
                control = await CheckControlAsync(element, verb).ConfigureAwait(false);
                async Task<(bool Checked, string? Radio)> ReadAsync()
                {
                    var state = await PageWorld
                        .ElementEvaluateAsync<System.Text.Json.JsonElement>(control!, PageScript.CheckedState)
                        .ConfigureAwait(false);
                    if (state.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        if (state.GetString() == "detached")
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                verb + ": element is not attached to the DOM",
                                retryable: true
                            );
                        }

                        var known = await PageWorld.CheckedInAxTreeAsync(control!).ConfigureAwait(false);
                        return known is { } stated
                            ? (stated, null)
                            : throw new EngineException(
                                EngineErrorCodes.NotActionable,
                                verb + ": Not a checkbox or radio button",
                                retryable: false
                            );
                    }

                    var now = state.GetProperty("checked").GetBoolean();
                    if (state.TryGetProperty("unstated", out var unstated) && unstated.GetBoolean())
                    {
                        now = await PageWorld.CheckedInAxTreeAsync(control!).ConfigureAwait(false) ?? false;
                    }

                    return (now, state.GetProperty("radio").GetString());
                }

                var (initialChecked, radio) = await ReadAsync().ConfigureAwait(false);
                if (initialChecked == @checked)
                {
                    return;
                }

                void RefuseNativeRadioUncheck()
                {
                    if (!@checked && radio == "native")
                    {
                        throw new EngineException(
                            EngineErrorCodes.NotActionable,
                            "uncheck cannot clear a radio button; select another radio in its group",
                            retryable: false
                        );
                    }
                }

                RefuseNativeRadioUncheck();
                var frame = await PageWorld.OwnerFrameAsync(element).ConfigureAwait(false)
                    ?? throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        "element is detached from every frame",
                        retryable: false
                    );
                var page = frame.Page;
                var inChildFrame = frame != page.MainFrame;

                // A native box reports the state it ends in from its change event, before its page can close under the click.
                Task<bool?> report = null!;
                async Task WatchControlAsync()
                {
                    if (watch is not null)
                    {
                        ReleaseWatch(watch, settled);
                        watch = null;
                    }

                    settled = false;
                    watch = await PageWorld
                        .ElementEvaluateJsHandleAsync(
                            control!,
                            PageScript.WatchChange,
                            Math.Max(1, budget.Left.TotalMilliseconds)
                        )
                        .ConfigureAwait(false);
                    var reading = ReadReportAsync(watch, page);
                    report = reading;
                    _ = reading.ContinueWith(
                        _ => settled |= reading == report,
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                }

                var hint =
                    radio == "aria" ? "; a radio usually clears only when another radio in its group is selected" : "";
                EngineException Unchanged(string detail = "") =>
                    new(
                        EngineErrorCodes.NotActionable,
                        verb + " clicked the control but its checked state did not change" + detail + hint,
                        retryable: false
                    );
                async Task ClosedOutcomeAsync(Exception cause)
                {
                    var reported = await report.ConfigureAwait(false);
                    if (reported == @checked)
                    {
                        return;
                    }

                    if (reported == !@checked)
                    {
                        throw Unchanged(" before its page closed");
                    }

                    throw new EngineException(
                        EngineErrorCodes.NotActionable,
                        verb
                            + " clicked the control, but its page closed before its checked state could be read"
                            + hint,
                        retryable: false,
                        cause
                    );
                }

                try
                {
                    // The app can set the state while the control waits to become actionable, as a settings page that enables a box
                    // once it loaded the saved value does: a press then would reverse it. A label may name another control by then too.
                    async Task<bool> AlreadyAsync()
                    {
                        var named = await CheckControlAsync(element, verb).ConfigureAwait(false);
                        WebSupport.DisposeQuietly(control);
                        control = named;
                        (var now, radio) = await ReadAsync().ConfigureAwait(false);
                        if (now != @checked)
                        {
                            RefuseNativeRadioUncheck();
                        }

                        await WatchControlAsync().ConfigureAwait(false);
                        return now == @checked;
                    }

                    if (_options.Touchscreen == true)
                    {
                        await WebTouch
                            .TapNodeAsync(Page, element, 1, null, budget, () => _dialogs.HasOpenDialog, AlreadyAsync)
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await ClickControlAsync(element, verb, budget, null, AlreadyAsync).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex) && WebErrors.DispatchedInput(ex))
                {
                    if (!await ClosedUnderAsync(page, ex, budget).ConfigureAwait(false))
                    {
                        throw;
                    }

                    await ClosedOutcomeAsync(ex).ConfigureAwait(false);
                    return;
                }

                var firstRead = true;
                while (true)
                {
                    var first = firstRead;
                    firstRead = false;
                    try
                    {
                        if ((await ReadAsync().ConfigureAwait(false)).Checked == @checked)
                        {
                            return;
                        }
                    }
                    catch (Exception ex)
                        when (WebErrors.IsPlaywright(ex) || ex is EngineException { Code: EngineErrorCodes.NodeStale })
                    {
                        if (
                            await ClosedUnderAsync(
                                    page,
                                    ex,
                                    budget,
                                    first
                                        && inChildFrame
                                        && (
                                            WebErrors.IsNavigationRace(ex)
                                            || ex is EngineException { Code: EngineErrorCodes.NodeStale }
                                        )
                                )
                                .ConfigureAwait(false)
                        )
                        {
                            if (!first)
                            {
                                throw Unchanged(" before its page closed");
                            }

                            await ClosedOutcomeAsync(ex).ConfigureAwait(false);
                            return;
                        }

                        // The engine world says an element whose document went away is stale.
                        if (
                            !WebErrors.IsDetached(ex)
                            && !WebErrors.IsNavigationRace(ex)
                            && ex is not EngineException { Code: EngineErrorCodes.NodeStale }
                        )
                        {
                            throw;
                        }

                        if (first)
                        {
                            return;
                        }

                        throw Unchanged(" before the control was replaced");
                    }

                    // No sleep runs past the poll window, so the last read starts at its end and never sees a state that arrived later.
                    var left = budget.PollWindowLeft;
                    if (left <= TimeSpan.Zero)
                    {
                        throw Unchanged();
                    }

                    // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the window ends.
                    var wait = TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds));
                    await budget.DelayAsync(wait < CheckPollInterval ? wait : CheckPollInterval).ConfigureAwait(false);
                }
            }
            finally
            {
                if (watch is not null)
                {
                    ReleaseWatch(watch, settled);
                }

                if (control is not null)
                {
                    WebSupport.DisposeQuietly(control);
                }
            }
        }

        /// <summary>The control a check or uncheck of <paramref name="element"/> acts on (upstream's <c>checkControl</c>).</summary>
        private static async Task<IElementHandle> CheckControlAsync(IElementHandle element, string verb)
        {
            return await PageWorld.ElementEvaluateHandleAsync(element, PageScript.CheckControl).ConfigureAwait(false)
                ?? throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    verb + ": element is not attached to the DOM",
                    retryable: true
                );
        }

        /// <summary>The state the watch reports, or null when its box never changed in time, was not a native box, or the page is gone (upstream's <c>report</c>).</summary>
        private static async Task<bool?> ReadReportAsync(IJSHandle watch, IPage page)
        {
            try
            {
                return await PageWorld
                    .HandleEvaluateAsync<bool?>(watch, page, "(entry) => (entry === null ? null : entry.promise)")
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                return null;
            }
        }

        /// <summary>Releases the watch: one still waiting takes its listener off first.</summary>
        private static void ReleaseWatch(IJSHandle watch, bool settled)
        {
            if (settled)
            {
                WebSupport.DisposeQuietly(watch);
                return;
            }

            _ = StopAndDisposeAsync(watch);

            static async Task StopAndDisposeAsync(IJSHandle handle)
            {
                try
                {
                    await handle.EvaluateAsync("(entry) => entry?.stop()").ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    // The page is gone, so its listener went with it.
                    return;
                }
                finally
                {
                    WebSupport.DisposeQuietly(handle);
                }
            }
        }

        /// <summary>
        /// Whether <paramref name="page"/> closed as a tab does, with the browser still connected, after <paramref name="cause"/> failed an
        /// action on it (upstream's <c>closedUnder</c>). A failure that says the target closed waits for the close event for up to a second,
        /// and a failure in a child frame that may have left with its process (<paramref name="frameGone"/>) probes the page first.
        /// </summary>
        private static async Task<bool> ClosedUnderAsync(
            IPage page,
            Exception cause,
            OperationBudget budget,
            bool frameGone = false
        )
        {
            var signal = budget.CancellationToken;
            if (!page.IsClosed && !signal.IsCancellationRequested)
            {
                var waitForClose = WebErrors.IsTargetClosed(cause);
                if (!waitForClose && frameGone)
                {
                    try
                    {
                        await PageWorld.PageEvaluateAsync<JsonElement?>(page, "() => 0").ConfigureAwait(false);
                        return false;
                    }
                    catch (Exception probe) when (WebErrors.IsPlaywright(probe))
                    {
                        waitForClose = WebErrors.IsTargetClosed(probe);
                    }
                }

                if (!page.IsClosed && !signal.IsCancellationRequested && waitForClose)
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void Done(object? sender, IPage closing) => closed.TrySetResult();
                    page.Close += Done;
                    using var cancelled = signal.Register(() => closed.TrySetResult());
                    using var bounded = new CancellationTokenSource();
                    try
                    {
                        if (!page.IsClosed)
                        {
                            var bound = TimeSpan.FromMilliseconds(
                                Math.Min(Math.Max(1, budget.Left.TotalMilliseconds), CloseEventWait.TotalMilliseconds)
                            );
                            await Task.WhenAny(closed.Task, Task.Delay(bound, bounded.Token)).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        page.Close -= Done;
                        bounded.Cancel();
                    }
                }
            }

            if (!page.IsClosed)
            {
                return false;
            }

            await Task.Delay(0).ConfigureAwait(false);
            return page.Context.Browser?.IsConnected != false;
        }

        /// <summary>How long a failure that says its page closed waits for the close event (upstream's <c>CLOSE_EVENT_WAIT_MS</c>).</summary>
        private static readonly TimeSpan CloseEventWait = TimeSpan.FromSeconds(1);

        // How long a long press holds the button when the action names no duration, as upstream's DEFAULT_LONG_PRESS_MS.
        private static readonly TimeSpan DefaultLongPress = TimeSpan.FromMilliseconds(500);

        /// <summary>How long <see cref="CoverForReleaseAsync"/> waits for one frame.</summary>
        private static readonly TimeSpan ReleaseCoverBound = TimeSpan.FromSeconds(1);

        // The keys Playwright holds for a click. Null holds none.
        private static IEnumerable<KeyboardModifier>? Held(IReadOnlyList<KeyModifier>? modifiers) =>
            modifiers?.Select(modifier =>
                modifier switch
                {
                    KeyModifier.Shift => KeyboardModifier.Shift,
                    KeyModifier.Control => KeyboardModifier.Control,
                    KeyModifier.Alt => KeyboardModifier.Alt,
                    KeyModifier.Meta => KeyboardModifier.Meta,
                    _ => KeyboardModifier.ControlOrMeta,
                }
            );

        // Upstream's wheelDelta.
        private static (double X, double Y) WheelDelta(ScrollDirection direction, double distance) =>
            direction switch
            {
                ScrollDirection.Up => (0, -distance),
                ScrollDirection.Left => (-distance, 0),
                ScrollDirection.Right => (distance, 0),
                _ => (0, distance),
            };

        // Playwright for .NET tags each object it returns with a reference id (`$id`) that differs on every read. Nothing of the page says
        // it, and the read is JSON the page can shadow (JSON.stringify), so the tag is dropped after deserializing. The page script
        // escapes a `$`-leading attribute name with one more `$`, so a page attribute named `$id` is told apart from the tag; this takes
        // that `$` back. A JSON text answer carries no tag, so only a structured read (tagged) drops one.
        private static void DropReferenceTags(List<WebNode>? nodes, bool tagged)
        {
            if (nodes is null)
            {
                return;
            }

            foreach (var node in nodes)
            {
                if (node.Attributes is { } attributes)
                {
                    if (tagged)
                    {
                        attributes.Remove("$id");
                    }

                    var unescaped = attributes.ToDictionary(
                        pair => pair.Key.StartsWith("$$", StringComparison.Ordinal) ? pair.Key[1..] : pair.Key,
                        pair => pair.Value,
                        StringComparer.Ordinal
                    );
                    attributes.Clear();
                    foreach (var pair in unescaped)
                    {
                        attributes[pair.Key] = pair.Value;
                    }
                }

                DropReferenceTags(node.Inline, tagged);
                DropReferenceTags(node.Children, tagged);
            }
        }

        // The engine's own projection of one read. A node of the observation lists the text it owns, so a container does not repeat its
        // children's; a node Locate returns keeps the whole text and the whole href, and reports the test-id attribute, which is what
        // getAttribute reads of it.
        private static SemanticNode ToNode(WebNode dto, string testIdAttribute, bool located)
        {
            var attributes = dto.Attributes ?? new Dictionary<string, string>(StringComparer.Ordinal);
            if (located && (dto.WholeHref is not null || dto.TestId is not null))
            {
                attributes = new Dictionary<string, string>(attributes, StringComparer.Ordinal);
                if (dto.WholeHref is not null)
                {
                    attributes["href"] = dto.WholeHref;
                }

                if (dto.TestId is not null && !attributes.ContainsKey(testIdAttribute))
                {
                    attributes[testIdAttribute] = dto.TestId;
                }
            }

            if (dto.Placeholder is not null && !attributes.ContainsKey("placeholder"))
            {
                attributes = new Dictionary<string, string>(attributes, StringComparer.Ordinal)
                {
                    ["placeholder"] = dto.Placeholder,
                };
            }

            return new SemanticNode(
                new NodeRef(dto.Ref, ""),
                dto.Role,
                dto.Name,
                dto.Children?.Select(child => ToNode(child, testIdAttribute, located)).ToArray() ?? [],
                new SemanticNodeStates(
                    Secure: dto.Secure ? true : null,
                    Hidden: dto.Hidden ? true : null,
                    Checked: dto.Checked,
                    Disabled: dto.Disabled ? true : null,
                    Selected: dto.Selected ? true : null,
                    Expanded: dto.ExpandedAbsent ? null : dto.Expanded,
                    Pressed: dto.Pressed,
                    Focused: dto.Focused ? true : null,
                    Readonly: dto.Readonly,
                    Empty: located && !dto.Secure ? dto.Empty : null
                ),
                located ? dto.Text : dto.OwnText ?? dto.Text,
                dto.Secure ? null : dto.Value,
                dto.Secure ? null : dto.Selection,
                dto.TestId,
                dto.InputPurpose,
                dto.Level,
                attributes.Count == 0 ? null : attributes,
                dto.Rect is { } rect ? new BoundingBox(rect.X, rect.Y, rect.Width, rect.Height) : null,
                dto.Origin is { } origin ? new Point(origin.X, origin.Y) : null,
                null,
                dto.FramePath
            );
        }
    }

    /// <summary>One intercepted request, decided through Playwright.</summary>
    private sealed class PlaywrightRoute : IBrowserRoute
    {
        private readonly IRoute _route;
        private readonly Func<string, IReadOnlyDictionary<string, string>?> _configuredHeaders;
        private readonly Func<IRoute, RouteFetchOptions, Task<IAPIResponse>> _fetch;

        private readonly Action<IRequest> _noteAbort;
        private readonly Action<IRequest> _noteContinue;
        private readonly IBrowserContext? _context;

        public PlaywrightRoute(
            IRoute route,
            Func<string, IReadOnlyDictionary<string, string>?> configuredHeaders,
            Func<IRoute, RouteFetchOptions, Task<IAPIResponse>> fetch,
            Action<IRequest> noteAbort,
            Action<IRequest> noteContinue,
            IBrowserContext? context
        )
        {
            _context = context;
            _route = route;
            _configuredHeaders = configuredHeaders;
            _fetch = fetch;
            _noteAbort = noteAbort;
            _noteContinue = noteContinue;
            Request = Network.RequestView(route.Request);
        }

        public WebRequest Request { get; }

        /// <summary>Set the moment a decision starts, before it reaches Playwright.</summary>
        public bool Decided { get; private set; }

        // Noted before the abort, so a navigation it fails reads as aborted by the test.
        private Task AbortAsyncCore()
        {
            _noteAbort(_route.Request);
            return _route.AbortAsync();
        }

        public async Task AbortQuietlyAsync()
        {
            try
            {
                await AbortAsyncCore().ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                // The request is already settled, or its page closed.
            }
        }

        public Task FulfillAsync(RouteFulfillResponse response) =>
            DecideAsync("route.fulfill", () => _route.FulfillAsync(
                    new RouteFulfillOptions
                    {
                        Status = response.Status,
                        Headers = response.Headers,
                        ContentType = response.ContentType,
                        Body = response.Body,
                        BodyBytes = response.BodyBytes,
                        Path = response.Path,
                    }
                ));

        public Task ContinueAsync(RouteContinueOverrides overrides)
        {
            // Continue skips every route registered before this one, the site-header
            // route included, so it merges those headers itself.
            var site = _configuredHeaders(overrides.Url ?? Request.Url);
            Dictionary<string, string>? headers = null;
            // The headers beneath the site's: what a redirect off the allowed origins goes back to.
            Dictionary<string, string>? given = null;
            if (overrides.Headers is not null || overrides.DropHeaders is { Count: > 0 } || site is not null)
            {
                headers = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (name, value) in overrides.Headers ?? Request.Headers)
                {
                    headers[name.ToLowerInvariant()] = value;
                }

                // Dropped before the site's headers go on top, which stay.
                foreach (var name in overrides.DropHeaders ?? [])
                {
                    headers.Remove(name.ToLowerInvariant());
                }

                given = new(headers, StringComparer.Ordinal);
                foreach (var (name, value) in site ?? Enumerable.Empty<KeyValuePair<string, string>>())
                {
                    headers[name] = value;
                }
            }

            return DecideAsync("route.continue", async () =>
            {
                await Network.RedirectHeaders.WatchAsync(_context?.Browser, headers).ConfigureAwait(false);
                if (headers is not null)
                {
                    Network.RedirectHeaders.Continued(
                        _context,
                        _route.Request,
                        overrides.Url ?? Request.Url,
                        overrides.Method ?? Request.Method,
                        headers,
                        site,
                        given
                    );
                }

                var continued = _route.ContinueAsync(
                    new RouteContinueOptions
                    {
                        Url = overrides.Url,
                        Method = overrides.Method,
                        Headers = headers,
                        PostData = overrides.PostData is null ? null : Encoding.UTF8.GetBytes(overrides.PostData),
                    }
                );
                // Playwright has put the overrides on the request by now.
                _noteContinue(_route.Request);
                await continued.ConfigureAwait(false);
            });
        }

        public async Task<BrowserResponse> FetchAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            // The fetch skips every route registered before this one, the site-header
            // route included, so it merges those headers itself.
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (name, value) in Request.Headers)
            {
                headers[name.ToLowerInvariant()] = value;
            }

            foreach (
                var (name, value) in _configuredHeaders(Request.Url) ?? Enumerable.Empty<KeyValuePair<string, string>>()
            )
            {
                headers[name] = value;
            }

            var deadline = Stopwatch.StartNew();
            IAPIResponse response;
            var fetching = _fetch(
                _route,
                new RouteFetchOptions
                {
                    Headers = headers,
                    Timeout = (float)timeout.TotalMilliseconds,
                    MaxRedirects = 0,
                }
            );
            try
            {
                response = await fetching.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The caller gave up: release the response when the fetch still lands.
                _ = fetching.ContinueWith(
                    static done =>
                        done.IsCompletedSuccessfully ? done.Result.DisposeAsync().AsTask() : Task.CompletedTask,
                    TaskScheduler.Default
                );
                throw;
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                throw WebErrors.Translate(ex, "route.fetch");
            }

            try
            {
                // Read before the response is disposed; a failed read stays in the task, so every read of
                // the body faults and the metadata stays readable.
                var body = WebSession.ReadResponseBodyAsync("route.fetch", response.BodyAsync, () => null);
                try
                {
                    // Bounded like the fetch: a body that never finishes must not hold the handler back from the metadata.
                    await Task.WhenAny(body)
                        .WaitAsync(
                            timeout > deadline.Elapsed ? timeout - deadline.Elapsed : TimeSpan.Zero,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    var budget = ((long)timeout.TotalMilliseconds).ToString(
                        System.Globalization.CultureInfo.InvariantCulture
                    );
                    body = Task.FromException<byte[]>(
                        new TestException(
                            "ACTION_FAILED",
                            "route.fetch: response body did not finish within " + budget + "ms"
                        )
                    );
                }

                return new BrowserResponse
                {
                    Url = response.Url,
                    Status = response.Status,
                    StatusText = response.StatusText,
                    Headers = response.Headers.ToDictionary(
                        pair => pair.Key.ToLowerInvariant(),
                        pair => pair.Value,
                        StringComparer.Ordinal
                    ),
                    Body = WebSession.AsText(body),
                    BodyBytes = body,
                };
            }
            finally
            {
                await response.DisposeAsync().ConfigureAwait(false);
            }
        }

        public Task FallbackAsync() => DecideAsync("route.fallback", () => _route.FallbackAsync());

        public Task AbortAsync() => DecideAsync("route.abort", AbortAsyncCore);

        // A Playwright call that fails after the decision aborts the request rather
        // than leaving the page's request pending.
        private async Task DecideAsync(string label, Func<Task> decide)
        {
            Decided = true;
            try
            {
                await decide().ConfigureAwait(false);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                await AbortQuietlyAsync().ConfigureAwait(false);
                throw WebErrors.Translate(ex, label);
            }
        }
    }

    /// <summary>What tests replace: the clock budgets read, the CDP attach, the selector registration in its context, and the read of a route's upstream response.</summary>
    private sealed record SessionSeams(
        TimeProvider Clock,
        Func<IPlaywright, CdpTarget, TimeSpan, CancellationToken, Task<IBrowser>> ConnectCdp,
        Func<IBrowserContext, TimeSpan, CancellationToken, Task> RegisterCdpSelectors,
        Func<IRoute, RouteFetchOptions, Task<IAPIResponse>> FetchRoute,
        Func<IPage, PageScreenshotOptions, Task<byte[]>> CapturePage,
        Func<IFrame, Task<IJSHandle>> CompileReader,
        Func<IFrame, IJSHandle, object, Task<IJSHandle>> ReadFrame,
        Func<IFrame, string> FrameUrl
    );

    /// <summary>The <c>connect</c> resolvers of a persistent context, and the default contexts earlier attempts rode.</summary>
    private sealed record PersistentConnect(
        Func<CancellationToken, Task<CdpTarget>> Provision,
        Func<CancellationToken, Task<CdpTarget>> Reconnect,
        HashSet<string> UsedContexts,
        IBrowserProvider? Provider = null
    )
    {
        /// <summary>Claims a provisioned browser's default context for this attempt; false when an earlier attempt rode it.</summary>
        public bool Claim(string contextId)
        {
            lock (UsedContexts)
            {
                return UsedContexts.Add(contextId);
            }
        }
    }

    internal sealed record TargetIdentity(string TargetId, string? BrowserContextId, string? OpenerId = null);

    private sealed record SessionBinding(
        IBrowser Browser,
        IBrowserContext Context,
        IPage? Page,
        string ContextId,
        TargetIdentity? Target
    );

    private sealed class FrameWalk
    {
        /// <summary>False for a read that must leave the page's element map as the last observation set it: the trace's.</summary>
        public bool Publish { get; init; } = true;

        /// <summary>The app's site. A child frame whose document is not on it is left out, and does not count toward truncation.</summary>
        public string? Site { get; init; }

        public int Remaining { get; set; } = ObservationLimits.Nodes;

        /// <summary>Where the main document was when it was read (upstream's <c>CapturedDocument.location</c>); null until it was.</summary>
        public string? Location { get; set; }

        public bool Truncated { get; set; }

        public TraceViewport? Viewport { get; set; }

        /// <summary>The observed nodes of every document the walk read, by ref: the generation a publishing read hands the registry.</summary>
        public Dictionary<string, ListedTarget> Generation { get; } = new(StringComparer.Ordinal);

        /// <summary>The element lists the walk made, one per document read.</summary>
        public List<ElementList> Lists { get; } = [];

        /// <summary>Releases every list the walk made; safe to call again.</summary>
        public void Release()
        {
            foreach (var list in Lists)
            {
                list.Dispose();
            }

            Generation.Clear();
        }
    }

    private sealed class WebViewportDto
    {
        public int Width { get; set; }

        public int Height { get; set; }
    }

    private sealed class WebObservation
    {
        /// <summary>The <c>location.href</c> of the document this read walked, taken in the same call.</summary>
        public string? Href { get; set; }

        public int Next { get; set; }

        /// <summary>The ref of each element in the in-page array, in order (upstream's <c>ids</c>).</summary>
        public List<string>? Ids { get; set; }

        public int Count { get; set; }

        public bool Truncated { get; set; }

        public WebViewportDto? Viewport { get; set; }

        public List<WebNode>? Roots { get; set; }
    }

    private sealed class WebNode
    {
        public string Ref { get; set; } = "";

        public string? Role { get; set; }

        public string? Name { get; set; }

        public string? Text { get; set; }

        public string? OwnText { get; set; }

        public string? DomText { get; set; }

        public List<string>? Labels { get; set; }

        public string? Value { get; set; }

        public string? Selection { get; set; }

        public string? TestId { get; set; }

        public string? Placeholder { get; set; }

        public string? InputPurpose { get; set; }

        public int? Level { get; set; }

        public bool Disabled { get; set; }

        public bool? Checked { get; set; }

        public bool Expanded { get; set; }

        public bool ExpandedAbsent { get; set; }

        public bool Mixed { get; set; }

        public bool Empty { get; set; }

        public bool Selected { get; set; }

        public bool Pressed { get; set; }

        public bool Focused { get; set; }

        public bool Hidden { get; set; }

        public bool Secure { get; set; }

        public bool? Readonly { get; set; }

        public bool Frame { get; set; }

        public Dictionary<string, string>? Attributes { get; set; }

        public string? WholeHref { get; set; }

        public WebRect? Rect { get; set; }

        public WebPoint? Origin { get; set; }

        public List<WebNode>? Inline { get; set; }

        public List<WebNode>? Children { get; set; }

        /// <summary>The iframe selectors enclosing this node's document, outermost first; null for the main document.</summary>
        public List<string>? FramePath { get; set; }
    }

    private sealed class WebPoint
    {
        public double X { get; set; }

        public double Y { get; set; }
    }

    private sealed class WebRect
    {
        public double X { get; set; }

        public double Y { get; set; }

        public double Width { get; set; }

        public double Height { get; set; }
    }
}

/// <summary>
/// The live page and context behind a web session. Each accessor reads the current binding, so it follows a reconnect.
/// <c>ArtifactPath</c> reserves a path under the attempt's artifact directory (upstream's <c>surface.artifactPath</c>).
/// </summary>
internal sealed record LiveSurface(
    Func<IPage> Page,
    Func<IBrowserContext> Context,
    Func<string, string?, string, (string Relative, string Absolute)> ArtifactPath
);

/// <summary>One entry of an attempt's document setup: an init script, or a clock call (upstream's <c>DocumentSetup</c>).</summary>
internal sealed record DocumentSetup(string? Script, ClockCall? Clock);

/// <summary>Whether the attempt called <c>browser.clock</c>, even a call that failed after Playwright installed it (upstream's <c>clockState</c>).</summary>
internal sealed class ClockState
{
    public volatile bool Used;
}

/// <summary>
/// One web operation's budget, as upstream <c>withOperationDeadline</c>: one deadline
/// every page call in the operation shares. A call still pending at the deadline is
/// abandoned as <c>OPERATION_TIMEOUT</c> instead of holding the test until its own
/// timeout.
/// </summary>
internal sealed class OperationBudget
{
    /// <summary>
    /// How much sooner than the deadline Playwright's own timeout fires: its error names
    /// what blocked an action, or that the input was already dispatched, and this lead
    /// lets that answer arrive before the deadline does. The deadline is for the calls
    /// Playwright never answers: an evaluate, which takes no timeout, and input on a page
    /// whose renderer is stuck in a script. A budget shorter than twice the lead splits
    /// in half.
    /// </summary>
    private const double PlaywrightTimeoutLeadMs = 250;

    private readonly long _startedAt;
    private readonly TimeSpan _timeout;
    private readonly string _label;
    private readonly CancellationToken _cancellationToken;
    private readonly TimeProvider _clock;
    private volatile Func<EngineException>? _atDeadline;
    private volatile bool _unsent;
    private volatile Func<EngineException?>? _waiting;

    // startedAt is when the operation began, on the clock, when engine work such as a reconnect already spent part of its budget.
    public OperationBudget(
        TimeSpan timeout,
        string label,
        CancellationToken cancellationToken,
        TimeProvider? clock = null,
        long? startedAt = null
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        _clock = clock ?? TimeProvider.System;
        _startedAt = startedAt ?? _clock.GetTimestamp();
        _timeout = timeout;
        _label = label;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Marks that no input has gone out yet (upstream's <c>CallBudget.sent</c> is false): until <see cref="Send"/>, the deadline does not
    /// answer as an input that may have been dispatched, but with why the running wait was not done (upstream's <c>sampledPoll</c>), or else
    /// as a plain timeout.
    /// </summary>
    public void HoldInput() => _unsent = true;

    /// <summary>
    /// Marks that input is about to go out, and throws once the operation has ended, so nothing more reaches the page (upstream's
    /// <c>CallBudget.send</c>).
    /// </summary>
    public void Send()
    {
        ThrowIfExpired();
        _unsent = false;
    }

    /// <summary>Whether input has gone out (upstream's <c>CallBudget.sent</c>).</summary>
    public bool Sent => !_unsent;

    /// <summary>Why the running wait is not done yet, or null while it cannot say; null once the wait ends.</summary>
    public Func<EngineException?>? Waiting
    {
        set => _waiting = value;
    }

    /// <summary>The time left before Playwright's own timeout: the one to pass Playwright.</summary>
    public float PlaywrightTimeout
    {
        get
        {
            var left = Remaining().TotalMilliseconds;
            return (float)Math.Ceiling(left - Math.Min(PlaywrightTimeoutLeadMs, left / 2));
        }
    }

    /// <summary>
    /// The time left before the deadline: the Playwright timeout of a call whose upstream's bound is 'full' (navigations and history
    /// steps), which gives the call its whole timeout.
    /// </summary>
    /// Throws the deadline answer once the budget has expired or was cancelled, so a spent budget is not handed a Playwright call.
    public float FullPlaywrightTimeout => (float)Remaining().TotalMilliseconds;

    /// <summary>
    /// Awaits a call whose own timeout is the lead ahead of the deadline. If the deadline passes first, because both fired in one stall
    /// of a loaded machine, the deadline that wraps this call (<see cref="WithinAsync(Task)"/>) ends it as <paramref name="atDeadline"/>
    /// answers, not as <c>OPERATION_TIMEOUT</c>. The answer stays when the call fails on its timeout, and goes on success or another
    /// failure, so a later deadline is a plain timeout again.
    /// </summary>
    public async Task<T> AwaitingAsync<T>(Task<T> call, Func<EngineException> atDeadline)
    {
        _atDeadline = atDeadline;
        try
        {
            var result = await call.ConfigureAwait(false);
            _atDeadline = null;
            return result;
        }
        catch (Exception ex) when (ex is not System.TimeoutException)
        {
            // Another failure ends the operation on its own answer; a deadline after it is a plain timeout.
            _atDeadline = null;
            throw;
        }
    }

    /// <summary>Waits for <paramref name="call"/> until the deadline, then abandons it as <c>OPERATION_TIMEOUT</c>.</summary>
    public async Task WithinAsync(Task call)
    {
        // A call abandoned at the deadline or a cancel may still fault later, with nobody awaiting it: observe that fault.
        _ = call.ContinueWith(
            static abandoned => _ = abandoned.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        try
        {
            await call.WaitAsync(Remaining(), _clock, _cancellationToken).ConfigureAwait(false);
        }
        catch (System.TimeoutException ex) when (ex != call.Exception?.InnerException)
        {
            // The deadline ran out, not Playwright's own timeout, which keeps its translation.
            throw Timeout();
        }
    }

    /// <inheritdoc cref="WithinAsync(Task)"/>
    public async Task<T> WithinAsync<T>(Task<T> call)
    {
        await WithinAsync((Task)call).ConfigureAwait(false);
        return await call.ConfigureAwait(false);
    }

    /// <summary>The budget in milliseconds, as the messages that name it.</summary>
    public long TimeoutMs => (long)_timeout.TotalMilliseconds;

    /// <summary>The operation's cancellation token (the caller's, ending with the phase's); .NET-only accessor for the touch gesture timers.</summary>
    internal CancellationToken CancellationToken => _cancellationToken;

    /// <summary>The time left before the deadline, zero once it has passed. Unlike the other members it does not throw at the deadline.</summary>
    public TimeSpan Left
    {
        get
        {
            var left = _timeout - _clock.GetElapsedTime(_startedAt);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// A budget of its own deadline, <paramref name="timeout"/> from now, that ends on the same cancellation (.NET-only: upstream spreads the
    /// operation with a new <c>timeoutMs</c>, as <c>{ ...operation, timeoutMs }</c> in <c>captureObservation</c>).
    /// </summary>
    public OperationBudget WithTimeout(TimeSpan timeout) => new(timeout, _label, _cancellationToken, _clock);

    /// <summary>Whether the deadline has passed.</summary>
    public bool Expired => _clock.GetElapsedTime(_startedAt) >= _timeout;

    /// <summary>Throws once the operation is cancelled (upstream's <c>operation.signal.throwIfAborted()</c>); a deadline that has passed is not an error here.</summary>
    public void ThrowIfCancellationRequested() => _cancellationToken.ThrowIfCancellationRequested();

    /// <summary>Throws <c>OPERATION_TIMEOUT</c> once the deadline has passed, before a call that takes no timeout of its own.</summary>
    public void ThrowIfExpired() => Remaining();

    /// <summary>
    /// The time left to poll in, zero once it has run out. It ends the lead before the
    /// deadline, as <see cref="PlaywrightTimeout"/> does, so a poll fails with its own
    /// answer instead of racing the deadline that abandons it. Unlike the other members, it
    /// does not throw at the deadline.
    /// </summary>
    public TimeSpan PollWindowLeft
    {
        get
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var lead = TimeSpan.FromMilliseconds(Math.Min(PlaywrightTimeoutLeadMs, _timeout.TotalMilliseconds / 4));
            var left = _timeout - lead - _clock.GetElapsedTime(_startedAt);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Sleeps on the budget's clock, ending early when the operation is cancelled.</summary>
    public Task DelayAsync(TimeSpan delay) => Task.Delay(delay, _clock, _cancellationToken);

    public TimeSpan Remaining()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var left = _timeout - _clock.GetElapsedTime(_startedAt);
        return left > TimeSpan.Zero ? left : throw Timeout();
    }

    private EngineException Timeout()
    {
        if (_atDeadline?.Invoke() is { } answer)
        {
            return answer;
        }

        var timeout = new EngineException(EngineErrorCodes.OperationTimeout, _label + " timed out", retryable: false);
        if (!_unsent)
        {
            return timeout;
        }

        // The timeout as its own cause tells `ClassifyAction` that no input went out.
        return _waiting?.Invoke() ?? new(EngineErrorCodes.OperationTimeout, timeout.Message, retryable: false, timeout);
    }
}

/// <summary>
/// Maps Playwright failures to stable engine codes, following upstream <c>@e2e-dev/web</c>
/// (<c>classifyActionError</c>, <c>translatePwError</c>, <c>navigationStaleOr</c>, and <c>staleOr</c>).
/// </summary>
internal static partial class WebErrors
{
    /// <summary>Whether Playwright raised <paramref name="cause"/>. Playwright for .NET reports timeouts as <see cref="System.TimeoutException"/>.</summary>
    public static bool IsPlaywright(Exception cause)
    {
        return cause is PlaywrightException or System.TimeoutException;
    }

    /// <summary>A failure's message without terminal color sequences.</summary>
    public static string Message(Exception cause)
    {
        return AnsiPattern().Replace(cause.Message, "");
    }

    /// <summary>A call on a page whose renderer crashed (upstream's <c>pageCrashed</c>).</summary>
    public static EngineException PageCrashed() =>
        new(EngineErrorCodes.EngineFailure, "the page crashed", retryable: false);

    /// <summary>A renderer that crashed under a navigation (upstream's <c>settle</c>).</summary>
    public static EngineException CrashedDuring(string what, Exception cause) =>
        new(EngineErrorCodes.EngineFailure, what + ": the page crashed", retryable: false, cause);

    /// <summary>A crash under an input already on its way (upstream's <c>pageCrashed(true)</c>, as <c>translateCdpError</c> reads it).</summary>
    public static EngineException PageCrashedWhileSent(string label, Exception? cause = null) =>
        new(
            EngineErrorCodes.ActionMayHaveCommitted,
            label + ": the page crashed while the input was sent",
            retryable: false,
            cause
        );

    /// <summary>
    /// An unexpected failure: a selector Playwright cannot parse is a test-code <c>INVALID_LOCATOR</c>, a timeout becomes
    /// <c>OPERATION_TIMEOUT</c>, anything else <c>ENGINE_FAILURE</c> (upstream's <c>translatePwError</c>).
    /// </summary>
    public static E2EException Translate(Exception cause, string label)
    {
        if (cause is E2EException classified)
        {
            return classified;
        }

        var text = label + ": " + Message(cause);
        if (cause is System.TimeoutException)
        {
            return new EngineException(EngineErrorCodes.OperationTimeout, text, cause);
        }

        if (IsSelectorParseError(cause))
        {
            return new TestException("INVALID_LOCATOR", label + " failed: " + Message(cause), cause);
        }

        return new EngineException(EngineErrorCodes.EngineFailure, text, cause);
    }

    /// <summary>
    /// The failure of an operation whose in-page code the page's own scripts broke, as <c>EVALUATE_FAILED</c>, or null when something else
    /// failed (upstream's <c>pageScriptFailure</c>). A page that deletes or replaces a JavaScript built-in (<c>Map</c>, <c>Object</c>) breaks
    /// every script Playwright runs in its main world. Told apart by asking the frame in both worlds: Playwright's utility world still reads
    /// the document before and after a main-world query that runs no e2e code fails, so the frame lives throughout and e2e's own code is not
    /// the cause. The port probes the top frame (.NET-only: upstream follows the frame selectors of the locator). Playwright for .NET 1.66
    /// answers a main-world evaluate on such a page with no value instead of raising, so a missing value is the failed probe. On
    /// Firefox and WebKit the engine reads by text there (<see cref="PageWorld.ReadsByText"/>), which a replaced <c>Map</c> does not
    /// break, so a missing value alone proves nothing: the probe asks for text, and a missing value counts only when
    /// <paramref name="cause"/> is itself a script's type error.
    /// </summary>
    public static Task<TestException?> PageScriptFailureAsync(
        IPage page,
        Exception cause,
        string operation,
        float timeoutMs
    )
    {
        var root = page.Locator(":root");
        var readsByText = PageWorld.ReadsByText(page.Context) && !ScriptTypeError().IsMatch(cause.Message);
        return PageScriptFailureAsync(
            () => root.CountAsync(),
            async () =>
            {
                var options = new LocatorEvaluateHandleOptions { Timeout = Math.Max(timeoutMs, 1) };
                object? value;
                if (readsByText)
                {
                    var handle = await root.EvaluateHandleAsync("() => '0'", null, options).ConfigureAwait(false);
                    try
                    {
                        value = await handle
                            .JsonValueAsync<string?>()
                            .WaitAsync(TimeSpan.FromMilliseconds(options.Timeout!.Value))
                            .ConfigureAwait(false);
                    }
                    finally
                    {
                        WebSupport.DisposeQuietly(handle);
                    }
                }
                else
                {
                    value = await root.EvaluateAsync(
                            "() => 0",
                            null,
                            new LocatorEvaluateOptions { Timeout = options.Timeout }
                        )
                        .ConfigureAwait(false);
                }

                if (value is null)
                {
                    throw new PlaywrightException("the main world evaluate returned no value");
                }
            },
            cause,
            operation
        );
    }

    /// <summary>The probes of <see cref="PageScriptFailureAsync(IPage, Exception, string, float)"/> as delegates: the utility-world count and the main-world evaluate (.NET-only seam: the tests have no page to mock).</summary>
    public static async Task<TestException?> PageScriptFailureAsync(
        Func<Task> count,
        Func<Task> evaluate,
        Exception cause,
        string operation
    )
    {
        if (cause is E2EException || cause is System.TimeoutException || IsNavigationRace(cause))
        {
            return null;
        }

        async Task<bool> Alive()
        {
            try
            {
                await count().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }
        }

        if (!await Alive().ConfigureAwait(false))
        {
            return null;
        }

        try
        {
            await evaluate().ConfigureAwait(false);
            return null;
        }
        catch (Exception probe) when (probe is System.TimeoutException || IsNavigationRace(probe))
        {
            return null;
        }
        catch (Exception probe) when (probe is not OperationCanceledException)
        {
            // The main world failed, as the page's own replaced built-in would make it: the case this method classifies.
        }

        // A crash or a closed target between the two probes fails this read too.
        if (!await Alive().ConfigureAwait(false))
        {
            return null;
        }

        return new TestException(
            "EVALUATE_FAILED",
            $"{operation} failed: the page deleted or replaced a JavaScript built-in that in-page automation code needs: {Message(cause)}",
            cause
        );
    }

    /// <summary>Whether Playwright's words for <paramref name="cause"/> say its page, context, or browser closed (upstream's <c>TARGET_CLOSED_PATTERN</c>).</summary>
    public static bool IsTargetClosed(Exception cause) => TargetClosedPattern().IsMatch(Message(cause));

    /// <summary>Whether Playwright's words for <paramref name="cause"/> say the element left the DOM.</summary>
    public static bool IsDetached(Exception cause)
    {
        return DetachedPattern().IsMatch(Message(cause));
    }

    /// <summary>Whether a Playwright failure describes a read that lost its document to a navigation.</summary>
    public static bool IsNavigationRace(Exception cause)
    {
        return NavigationRacePattern().IsMatch(Message(cause));
    }

    /// <summary>Whether Playwright refused to parse the selector it was given (upstream's <c>isSelectorParseError</c>).</summary>
    public static bool IsSelectorParseError(Exception cause)
    {
        var text = Message(cause);
        return SelectorParsePattern().IsMatch(text) || LocatorExpressionParsePattern().IsMatch(text);
    }

    /// <summary>Whether Playwright raised a JavaScript syntax error, with or without the API-call prefix Playwright for .NET 1.66 adds.</summary>
    public static bool IsSyntaxError(Exception cause) => SyntaxErrorPattern().IsMatch(Message(cause));

    /// <summary>The syntax error's message without Playwright for .NET 1.66's `<c>Class.MethodAsync: </c>` prefix.</summary>
    public static string SyntaxErrorMessage(Exception cause) => SyntaxErrorPattern().Replace(Message(cause), "$1", 1);

    /// <summary>
    /// Whether a Playwright failure comes from Playwright's own in-page utility script, which needs the page's built-ins. The port's
    /// evaluation boundary does not, so Chromium runs it over CDP instead when this is so.
    /// </summary>
    public static bool IsPageUtilityFailure(Exception cause) => PageUtilityFailurePattern().IsMatch(Message(cause));

    /// <summary>A read that lost its document to a navigation is a retryable <c>NODE_STALE</c>, so the caller observes the new document.</summary>
    public static E2EException NavigationStaleOr(Exception cause, string label)
    {
        if (cause is not E2EException && cause is not System.TimeoutException && IsNavigationRace(cause))
        {
            return new EngineException(
                EngineErrorCodes.NodeStale,
                label + ": " + Message(cause),
                retryable: true,
                cause
            );
        }

        return Translate(cause, label);
    }

    /// <summary>
    /// Like <see cref="Translate"/>, but detachment and miss failures become retryable <c>NODE_STALE</c>. A timeout stays a
    /// timeout: <c>locate</c> resolves once and never waits, so a timeout there is a budget that ran out, not a miss.
    /// </summary>
    public static Exception StaleOr(Exception cause, string label)
    {
        if (cause is E2EException)
        {
            return cause;
        }

        if (cause is System.TimeoutException)
        {
            return Translate(cause, label);
        }

        // Before the stale words are read: an unparsable selector is a test-code mistake whatever else its message says.
        if (IsSelectorParseError(cause))
        {
            return Translate(cause, label);
        }

        var text = Message(cause);
        if (StalePattern().IsMatch(text) || IsNavigationRace(cause))
        {
            return new EngineException(EngineErrorCodes.NodeStale, label + ": " + text, retryable: true, cause);
        }

        return Translate(cause, label);
    }

    /// <summary>
    /// Whether a failed navigation got no document: Chromium aborts one that answers <c>204 No Content</c> or starts a download, Firefox
    /// and WebKit say so in words (the match of upstream's <c>navigating</c>). Playwright for .NET writes the message bare, with no call prefix.
    /// </summary>
    public static bool IsNavigationWithoutDocument(Exception cause) =>
        NavigationWithoutDocumentPattern().IsMatch(Message(cause));

    /// <summary>Whether the browser aborted a navigation, as it does when a history traversal supersedes one still pending.</summary>
    public static bool IsAborted(Exception cause) => AbortedPattern().IsMatch(Message(cause));

    /// <summary>
    /// Whether Firefox or WebKit failed a history move for the navigation it superseded, which they cancel in their own words
    /// while the move goes on.
    /// </summary>
    public static bool IsSuperseded(Exception cause) => SupersededPattern().IsMatch(Message(cause));

    /// <summary>Classifies the failure of an input call with no element behind it: a keystroke or a pointer event.</summary>
    public static E2EException ClassifyInput(Exception cause, string label) =>
        InputCutOff(cause, label) ?? Translate(cause, label);

    /// <summary>
    /// Whether a failed Playwright action had dispatched its input, read from its call log: in the message for a timeout, and for an
    /// error such as a page closing under the action (upstream's <c>dispatchedInput</c>).
    /// </summary>
    public static bool DispatchedInput(Exception cause) => PostDispatchPattern().IsMatch(Message(cause));

    // An attempt Playwright's hit-target check answered with an intercept had every input event kept from the element's document. In a
    // page with child frames the input can still have gone into one of them, so it counts there.
    private static bool DispatchedInput(string log, bool framed) =>
        PostDispatchPattern().IsMatch(framed ? log : InterceptedAttemptPattern().Replace(log, ""));

    /// <summary>Classifies a failed locator action. A timeout after the input was dispatched may have committed.</summary>
    public static E2EException ClassifyAction(
        Exception rawCause,
        LocatorAction action,
        bool framed = false,
        bool sent = false
    )
    {
        // `scrollTo` reports its own budget with the reason it ran out, which core quotes; a scroll toward an edge is safe to repeat, so it is
        // not input to guard.
        if (action is LocatorAction.ScrollTo && rawCause is EngineException own)
        {
            return own;
        }

        var kind = EngineActionKinds.Of(action);

        // A timeout the engine itself threw with its own timeout cause, before any input went out (as the touch swipe whose drags do not fit
        // the timeout does), is not an input that may have been dispatched: keep it as the engine reported it.
        if (
            rawCause is EngineException
            {
                Code: EngineErrorCodes.OperationTimeout,
                InnerException: EngineException { Code: EngineErrorCodes.OperationTimeout }
            }
        )
        {
            return (EngineException)rawCause;
        }

        // Only once the input has gone out can a deadline before its answer mean the input may have been dispatched.
        if (sent && InputCutOff(rawCause, kind) is { } cut)
        {
            return cut;
        }

        if (rawCause is E2EException classified)
        {
            return classified;
        }

        var sensitive = action is LocatorAction.Fill { Sensitive: true };
        var text = Message(rawCause);
        if (action is LocatorAction.Fill fill && sensitive && fill.Value.Length > 0)
        {
            // The message can quote the value in any spelling or cut short.
            text = Redactor.ForValue(fill.Value).Redact(text);
        }

        var cause = sensitive ? null : rawCause;
        // A selector the engine cannot parse says nothing about the element, so it is decided before every message-shaped branch:
        // a selector that happens to contain "not found" or "not editable" is not read as stale or unactionable.
        if (IsSelectorParseError(rawCause))
        {
            return cause is null
                ? new TestException("INVALID_LOCATOR", kind + " failed: " + text)
                : new TestException("INVALID_LOCATOR", kind + " failed: " + text, cause);
        }

        // A strict mode violation is a located match that turned ambiguous: stale before any input, so the runner
        // locates again; possibly committed once the call log shows the input went out.
        if (StrictModePattern().IsMatch(text))
        {
            return DispatchedInput(text, framed)
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    kind + " matched more than one element after its input was dispatched: " + text,
                    retryable: false,
                    cause
                )
                : new EngineException(EngineErrorCodes.NodeStale, text, retryable: true, cause);
        }

        if (DetachedPattern().IsMatch(text) || NavigationRacePattern().IsMatch(text))
        {
            return new EngineException(EngineErrorCodes.NodeStale, text, retryable: true, cause);
        }

        if (TimeoutPattern().IsMatch(text) || rawCause is System.TimeoutException)
        {
            if (DispatchedInput(text, framed))
            {
                return new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    kind + " timed out after its input was dispatched: " + text,
                    retryable: false,
                    cause
                );
            }

            // Rounded after redaction, and only on Playwright's own timeout: page text that merely reads like one keeps its digits.
            var shown = rawCause is System.TimeoutException ? RoundTimeoutHeadline(text) : text;
            return new EngineException(
                EngineErrorCodes.NotActionable,
                ActionabilitySummary(shown, action),
                retryable: false,
                cause
            );
        }

        // Playwright for .NET fails a call whose target closes under it at once, with its own wording, where upstream's Playwright times
        // out and names the blocker the call log recorded. Classify that failure as the blocker's NOT_ACTIONABLE (a disabled box in a popup
        // that closes itself), as the ported Firefox and WebKit rows expect.
        if ((IsTargetClosed(rawCause) || PlaywrightClosedPattern().IsMatch(text)) && CallLogNamesBlocker(text))
        {
            return new EngineException(
                EngineErrorCodes.NotActionable,
                ActionabilitySummary(text, action),
                retryable: false,
                cause
            );
        }

        if (
            action is LocatorAction.SetInputFiles or LocatorAction.SetInputFilePayloads
            && text.Contains("Non-multiple file input can only accept single file", StringComparison.Ordinal)
        )
        {
            return cause is null
                ? new TestException("INVALID_ARGUMENT", text)
                : new TestException("INVALID_ARGUMENT", text, cause);
        }

        // Firefox and WebKit word an incompatible fill as Playwright's own error: read from the raw message, as a sensitive value
        // redacted from `text` cannot cut it short.
        if (
            NotEditablePattern().IsMatch(text)
            || (
                action is LocatorAction.Fill or LocatorAction.Clear
                && IncompatibleFillPattern().IsMatch(Message(rawCause))
            )
        )
        {
            return new EngineException(EngineErrorCodes.NotActionable, text, retryable: false, cause);
        }

        return new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, cause);
    }

    // An input call the operation deadline cut off: Playwright never answered, so the input may have reached the page and must not be repeated blindly.
    private static EngineException? InputCutOff(Exception cause, string label)
    {
        return cause is EngineException { Code: EngineErrorCodes.OperationTimeout }
            ? new EngineException(
                EngineErrorCodes.ActionMayHaveCommitted,
                label + " timed out before the page answered; its input may have been dispatched",
                retryable: false,
                cause
            )
            : null;
    }

    // A Playwright timeout's text with the fractional timeout in its headline rounded up to whole milliseconds (upstream's
    // `roundTimeoutHeadline`).
    private static string RoundTimeoutHeadline(string text)
    {
        return FractionalTimeoutPattern()
            .Replace(text, match =>
                match.Groups[1].Value
                + Math.Ceiling(double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))
                    .ToString(System.Globalization.CultureInfo.InvariantCulture)
                + match.Groups[3].Value
            );
    }

    // The last blocker in Playwright's call log explains the timeout. A select can become disabled after a missing option, or vice
    // versa. Keep the log for a missing option or an unknown blocker, and condense repeated actionability failures to the headline and
    // the blocker (upstream's `actionabilitySummary`).
    private static string ActionabilitySummary(string text, LocatorAction action)
    {
        var lines = text.Split('\n');
        var headline = lines[0];
        var prefix = EngineActionKinds.Of(action) + " did not become actionable in time: ";
        for (var index = lines.Length - 1; index >= 1; index--)
        {
            var entry = lines[index].Trim();
            if (action is LocatorAction.Select select && entry == "- did not find some options")
            {
                return "selectOption found no option " + WantedOption(select) + ": " + text;
            }

            var blocker = BlockerLine(lines[index]);
            if (BlockerPattern().IsMatch(blocker))
            {
                return prefix + headline + " " + blocker;
            }
        }

        return prefix + text;
    }

    // Whether Playwright's call log holds a line naming what kept the node from being acted on.
    private static bool CallLogNamesBlocker(string text)
    {
        var lines = text.Split('\n');
        for (var index = lines.Length - 1; index >= 1; index--)
        {
            if (BlockerPattern().IsMatch(BlockerLine(lines[index])))
            {
                return true;
            }
        }

        return false;
    }

    // A call-log entry without its leading "- " bullet.
    private static string BlockerLine(string line)
    {
        var entry = line.Trim();
        return entry.StartsWith("- ", StringComparison.Ordinal) ? entry[2..] : entry;
    }

    // What `selectOption` was asked for, in the words of the headline: `labeled "Poland"`, `with value "pl"`, `at index 9`
    // (upstream's `wantedOption`).
    private static string WantedOption(LocatorAction.Select select)
    {
        if (select.Option is not { } option)
        {
            return "labeled " + JsonQuote.Of(select.Text ?? string.Empty);
        }

        if (option.Index is { } index)
        {
            return "at index " + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return option.Value is { } value
            ? "with value " + JsonQuote.Of(value)
            : "labeled " + JsonQuote.Of(option.Label ?? string.Empty);
    }

    [GeneratedRegex(@"\u001b\[\d+(?:;\d+)*m")]
    private static partial Regex AnsiPattern();

    // What Firefox ("Map is not a constructor") and WebKit ("TypeError: 1 is not a constructor") say when a script lost a built-in.
    [GeneratedRegex(@"TypeError|is not (?:a constructor|a function|iterable)|can't (?:access property|convert)")]
    private static partial Regex ScriptTypeError();

    [GeneratedRegex("Target page, context or browser has been closed|(?:Target|Page) closed", RegexOptions.IgnoreCase)]
    private static partial Regex TargetClosedPattern();

    // Playwright for .NET's words for a target that closed under an action (Chromium and WebKit), where upstream's Playwright says its
    // TARGET_CLOSED_PATTERN. .NET-only: Playwright for .NET reports these instead of a timeout while the box stays disabled. 1.66 adds the
    // API-call prefix (`Page.BringToFrontAsync: `).
    [GeneratedRegex(
        @"^\s*(?:[\w.]+: )?(?:Unable to adopt element handle from a different document|Frame has been detached\.)\s*$",
        RegexOptions.Multiline
    )]
    private static partial Regex PlaywrightClosedPattern();

    [GeneratedRegex("strict mode violation", RegexOptions.IgnoreCase)]
    private static partial Regex StrictModePattern();

    [GeneratedRegex("element (is |was )?(detached|not attached)", RegexOptions.IgnoreCase)]
    private static partial Regex DetachedPattern();

    [GeneratedRegex("detached|not attached|resolved to hidden|no element|not found", RegexOptions.IgnoreCase)]
    private static partial Regex StalePattern();

    [GeneratedRegex("Timeout .*exceeded", RegexOptions.IgnoreCase)]
    private static partial Regex TimeoutPattern();

    // A fractional timeout in the headline Playwright writes for an API call, `<call>: Timeout <ms>ms exceeded`.
    // `scrollIntoViewIfNeeded` on a locator resolves the element first and hands the element call the time left on a float clock, which
    // its timeout error prints as is: `Timeout 1622.4099999999999ms`. Only the headline matches: the call log below it quotes page text
    // and locators (upstream's `FRACTIONAL_TIMEOUT_PATTERN`). The call prefix is optional (.NET-only): Playwright for .NET writes its
    // timeout headline bare, with no `<call>:` prefix.
    [GeneratedRegex(@"^((?:[\w.]+: )?Timeout )(\d+\.\d+)(ms exceeded)")]
    private static partial Regex FractionalTimeoutPattern();

    // Only whole "- " call log lines count, so a locator or element text quoting these words never does.
    [GeneratedRegex(
        @"^\s*- (performing \w+ action|[\w ]+ action done|waiting for scheduled navigations to finish)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Multiline
    )]
    private static partial Regex PostDispatchPattern();

    [GeneratedRegex(
        @"^\s*- performing \w+ action\s*\n\s*- [^\n]* intercepts pointer events\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Multiline
    )]
    private static partial Regex InterceptedAttemptPattern();

    // A call log line naming what kept a node from being acted on: an element over it, a state it never reached, or a disabled option to
    // select.
    [GeneratedRegex(
        "^element is (?:not (?:visible|enabled|stable|editable)|outside of the viewport|inert)$|^option being selected is not enabled$| intercepts pointer events$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex BlockerPattern();

    [GeneratedRegex(
        @"^(?:\w+\.\w+: )?(?:net::ERR_ABORTED\b|NS_BINDING_ABORTED\b|Aborted: 204 No Content|Download is starting)"
    )]
    private static partial Regex NavigationWithoutDocumentPattern();

    [GeneratedRegex(@"^(?:\w+\.\w+: )?(?:net::ERR_ABORTED\b|NS_BINDING_ABORTED\b)")]
    private static partial Regex AbortedPattern();

    [GeneratedRegex(@"^(?:\w+\.\w+: )?(?:NS_BINDING_CANCELLED_OLD_LOAD\b|Load request cancelled\b)")]
    private static partial Regex SupersededPattern();

    [GeneratedRegex(@"Input of type ""[^""]+"" cannot be filled|Cannot type text into input\[type=number\]")]
    private static partial Regex IncompatibleFillPattern();

    [GeneratedRegex("not an? <?(input|checkbox|radio|select)|not editable|not checkable", RegexOptions.IgnoreCase)]
    private static partial Regex NotEditablePattern();

    [GeneratedRegex(
        "execution context was destroyed|because of a navigation|navigating and changing the content|frame was detached|frame got detached|node is detached from document|"
            + "Cannot find context with specified id|Inspected target navigated or closed|Cannot find default execution context|"
            + "Frame with the given id was not found|No frame for given id found|uniqueContextId not found",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex NavigationRacePattern();

    /// <summary>Playwright's words for a selector it cannot parse (upstream's <c>SELECTOR_PARSE_PATTERN</c>).</summary>
    [GeneratedRegex("while parsing (?:css )?selector|Malformed selector:", RegexOptions.IgnoreCase)]
    private static partial Regex SelectorParsePattern();

    /// <summary>A locator call's invalid XPath or regular expression, which the browser reports generically (upstream's <c>LOCATOR_EXPRESSION_PARSE_PATTERN</c>).</summary>
    [GeneratedRegex(
        @"\blocator\.\w+:.*(?:is not a valid XPath expression|Invalid regular expression)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex LocatorExpressionParsePattern();

    /// <summary>A JavaScript syntax error's first words, with or without Playwright for .NET 1.66's `<c>Class.MethodAsync: </c>` prefix.</summary>
    [GeneratedRegex(@"^\s*(?:[A-Za-z_][\w.]*: )?(SyntaxError\b)")]
    private static partial Regex SyntaxErrorPattern();

    /// <summary>A stack frame or message of Playwright's own in-page utility script, which runs in the page's main world and needs its built-ins.</summary>
    [GeneratedRegex(
        @"\bat (?:parseEvaluationResultValue|serializeAsCallArgument|UtilityScript\.(?:evaluate|jsonValue))\b"
            + @"|(?:^|[\n\r|])\s*(?:parseEvaluationResultValue|serializeAsCallArgument|UtilityScript\.(?:evaluate|jsonValue))@"
            + @"|(?:Array\.isArray|Object\.is) is not a function"
            + @"|(?:Array|Object) is not defined"
            + @"|Can't find variable: (?:Array|Object)"
    )]
    private static partial Regex PageUtilityFailurePattern();
}

/// <summary>
/// The web engine for e2e. <see cref="Create"/> is upstream's <c>web()</c> (<c>web/engine.ts</c>): the contract-v2 engine.
/// <see cref="WebEngineAdapter"/> holds its implementation, and is what the <see cref="IEngine"/> overloads (of <c>Launch</c>, and a test
/// fixture's <c>CreateEngine</c>) still take until <see cref="IEngine"/> is removed.
/// </summary>
public static partial class WebEngine
{
    /// <summary>
    /// Creates one web engine on contract v2, as upstream's <c>web()</c> does: its <c>Prepare</c> and <c>Start</c> drive a browser through
    /// <see cref="WebEngineAdapter"/>, serving one attempt per handle.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static Engine<WebResource> Create(WebEngineOptions? options = null) =>
        WebDefinition.DefineWebEngine(options ?? new WebEngineOptions());

    /// <summary>
    /// The live Playwright surface bound to a Firefox or WebKit web context, or null. Upstream's <c>surfaceOf</c>
    /// (<c>web/engine.ts</c>): see <see cref="WebEngineAdapter.SurfaceOf(object)"/>.
    /// </summary>
    /// <param name="context">A test's context, or one <c>launch</c> opened.</param>
    public static PlaywrightLiveSurface? SurfaceOf(object? context) => WebEngineAdapter.SurfaceOf(context);
}
