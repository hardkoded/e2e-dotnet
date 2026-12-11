// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// A declared URL with port 0 asks the run for a free port on its loopback host (upstream's <c>PortRequest</c>).
/// <see cref="Port"/> is the one the run assigned, null until it did: a config resolved outside a run keeps the <c>:0</c> URL.
/// </summary>
/// <param name="Host">The hostname to bind, as the URL spelled it.</param>
/// <param name="Port">The port the run assigned, or null.</param>
internal sealed record PortRequest(string Host, int? Port);

/// <summary>
/// The app one target drives, as <see cref="TargetApps.ResolveTargetApp"/> resolved the target's <c>app</c> declaration (upstream's
/// <c>ResolvedApp</c>). Navigation policy, cache and session identity, the report's target record, and the app process all read from here.
/// </summary>
/// <param name="Base">The normalized base URL on the run's port, or null without a URL.</param>
/// <param name="PortRequest">The free-port request the declared URL made, or null when it names a port or there is no URL.</param>
/// <param name="Site">The site of the base URL, as <see cref="Urls.SiteOf"/> reads it. Null without a URL, which is no policy at all.</param>
/// <param name="Environment"><c>test</c>, <c>staging</c>, or <c>production</c>.</param>
/// <param name="Identity">
/// Stable identity keying cache and session entries: the declared identity, else the base URL's origin and path as declared (a free
/// port still 0), else the identity the engine's validate returned. Null when there is none of them, so entries key on the target
/// and environment alone.
/// </param>
/// <param name="BundleId"><c>app.bundleId</c>.</param>
/// <param name="AppPath"><c>app.appPath</c>.</param>
/// <param name="LinkBase">The link base <c>App.OpenAsync(path)</c> joins on a device target; see <see cref="AppConfig.LinkBase"/>.</param>
/// <param name="LaunchArguments"><c>app.launchArguments</c>, checked: a list of strings or an object of argument name to value.</param>
/// <param name="Permissions"><c>app.permissions</c> as a map of permission name to state.</param>
/// <param name="AllPermissions"><c>app.permissions: 'all'</c>.</param>
/// <param name="Command"><c>app.command</c> with <c>{port}</c> expanded to the port the app is served on.</param>
/// <param name="ReadyUrl">Readiness probe for <paramref name="Command"/>; set whenever the command is.</param>
/// <param name="BasicAuth">The target's <c>app.basicAuth</c>, as declared: a plain password the config registers as a secret, or a <c>Secrets.Get</c> handle.</param>
/// <param name="AppIdentity">The identity the engine's validate returned: the app it pins, such as a bundle id or a build path; null when it returned none, or the app was resolved without an engine.</param>
internal sealed record ResolvedApp(
    NormalizedBaseUrl? Base,
    PortRequest? PortRequest,
    string? Site,
    string Environment,
    string? Identity,
    string? BundleId,
    string? AppPath,
    string? LinkBase,
    ResolvedLaunchArguments? LaunchArguments,
    IReadOnlyDictionary<string, AppPermissionState>? Permissions,
    bool AllPermissions,
    CommandConfig? Command,
    string? ReadyUrl,
    EngineBasicAuth? BasicAuth,
    string? AppIdentity = null
);

/// <summary>Per-target app resolution (upstream's <c>config/app.ts</c>): the declared <c>app</c> checked, then resolved on the port the run assigned when <c>app.url</c> asked for a free one.</summary>
internal static partial class TargetApps
{
    /// <summary>The token a command or a readiness URL writes where the app's port goes.</summary>
    private const string PortToken = "{port}";

    /// <summary>
    /// Config load: checks the target's app against the engine that will drive it (upstream's <c>checkTargetApp</c>, run once per target): the
    /// link base against the engine that must open its links, a <c>file:</c> URL against the engine's <c>FileApps</c>, then the engine's own
    /// <see cref="IEngine.ValidateApp"/>, told that the app is a file by the harness's one reading of the URL.
    /// Returns the <c>appIdentity</c> the validate gave (upstream's <c>validateApp</c>), or null when it gave none: the caller hands it to
    /// <see cref="ResolveTargetApp(string, AppConfig, string, int?, string?)"/>, whose identity falls back to it. An empty one is refused here.
    /// </summary>
    public static string? CheckTargetApp(TargetConfig target, IEngine engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        var where = $"target \"{target.Name}\" app";
        CheckLinkBase(target.App.LinkBase, engine, where);
        CheckLaunchArgumentsFor(target.App, engine, where);
        CheckAllPermissions(target.App.AllPermissions, engine, where);
        var file = target.App.Url is { } url && Urls.NamesFile(url);
        CheckBasicAuth(target.App.BasicAuth, target.App.Url, file, where);
        if (file && !engine.FileApps)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where}.url is a file, and engine \"{engine.Name}\" does not declare that it opens one from this machine's disk: use an engine version that does, or serve the app over http(s)"
            );
        }

        return ValidateApp(target.Name, engine, target.App);
    }

    /// <summary>
    /// The engine's own checks over one target's app, and the identity they give (upstream's <c>validateApp</c>): the declaration as
    /// <see cref="EngineAppDeclarationOf"/> reads it, told whether the app is a file by the harness's one reading of the URL. The checks
    /// beyond the engine's own (link base, launch arguments, permissions, basic auth, the file gate) are <see cref="CheckTargetApp(TargetConfig, IEngine)"/>'s.
    /// </summary>
    internal static string? ValidateApp(string targetName, IEngine engine, AppConfig app)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(app);
        return AppIdentityOf(
            targetName,
            engine.Name,
            engine.ValidateApp(
                EngineAppDeclarationOf(targetName, app),
                new EngineAppCheckInfo
                {
                    TargetName = targetName,
                    FileApp = app.Url is { } url && Urls.NamesFile(url) ? true : null,
                }
            )
        );
    }

    /// <summary><see cref="ValidateApp(string, IEngine, AppConfig)"/> for an engine handle, whose validate a handle may leave out.</summary>
    internal static string? ValidateApp(string targetName, EngineHandle engine, AppConfig app)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(app);
        return AppIdentityOf(
            targetName,
            engine.Name,
            engine.ValidateApp?.Invoke(
                EngineAppDeclarationOf(targetName, app),
                new EngineAppCheckInfo
                {
                    TargetName = targetName,
                    FileApp = app.Url is { } url && Urls.NamesFile(url) ? true : null,
                }
            )
        );
    }

    /// <summary>
    /// The <c>appIdentity</c> a validate result carries, refused when it is present but empty (upstream's <c>validateApp</c> in
    /// <c>config/app.ts</c>): a result that returns none, or no result at all, gives null.
    /// </summary>
    internal static string? AppIdentityOf(string targetName, string engineName, EngineValidateResult? result)
    {
        var appIdentity = result?.AppIdentity;
        if (appIdentity is not null && appIdentity.Length == 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{targetName}\": engine \"{engineName}\" validate returned an appIdentity that is not a non-empty string"
            );
        }

        return appIdentity;
    }

    /// <summary>
    /// A declared build path as an app identity: relative and with <c>/</c> separators on every OS, so the same build names the same app
    /// on every machine (upstream's <c>path.posix.normalize(appPath.split(path.sep).join('/'))</c> in each engine's validate, kept as the
    /// port's one such road: <c>\</c> is a separator here whatever the OS declares paths with). A trailing <c>/</c> stays, as
    /// <c>path.posix.normalize</c> keeps it; an engine that drops it does so itself. .NET-only name for upstream's inline call.
    /// </summary>
    internal static string NormalizeAppPath(string appPath)
    {
        ArgumentNullException.ThrowIfNull(appPath);
        var slash = appPath.Replace('\\', '/');
        var absolute = slash.StartsWith('/');
        var trailingSlash = slash.EndsWith('/');
        var segments = new List<string>();
        foreach (var segment in slash.Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count > 0 && segments[^1] != "..")
                {
                    segments.RemoveAt(segments.Count - 1);
                }
                else if (!absolute)
                {
                    segments.Add(segment);
                }

                continue;
            }

            segments.Add(segment);
        }

        var result = (absolute ? "/" : "") + string.Join("/", segments);
        if (result.Length == 0)
        {
            result = ".";
        }

        return trailingSlash && result != "/" ? result + "/" : result;
    }

    /// <summary>
    /// <see cref="CheckTargetApp(TargetConfig, IEngine)"/> for an engine handle, the form upstream's <c>checkTargetApp</c> takes: the same
    /// checks against what the handle declares, then its <see cref="EngineHandle.ValidateApp"/>, which a handle may leave out. Returns the
    /// <c>appIdentity</c> it gave, or null when it gave none.
    /// </summary>
    public static string? CheckTargetApp(TargetConfig target, EngineHandle engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        var where = $"target \"{target.Name}\" app";
        CheckLinkBase(target.App.LinkBase, engine, where);
        CheckLaunchArgumentsFor(target.App, engine, where);
        CheckAllPermissions(target.App.AllPermissions, engine, where);
        var file = target.App.Url is { } url && Urls.NamesFile(url);
        CheckBasicAuth(target.App.BasicAuth, target.App.Url, file, where);
        if (file && engine.FileApps != true)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where}.url is a file, and engine \"{engine.Name}\" does not declare that it opens one from this machine's disk: use an engine version that does, or serve the app over http(s)"
            );
        }

        return ValidateApp(target.Name, engine, target.App);
    }

    /// <summary><see cref="CheckFileAppUrl(EngineAppDeclaration, IEngine, string)"/> for an engine handle, which declares <see cref="EngineHandle.FileApps"/>. Returns the <c>appIdentity</c> the validate gave, or null when the URL is no file or it gave none.</summary>
    public static string? CheckFileAppUrl(EngineAppDeclaration app, EngineHandle engine, string targetName)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(engine);
        if (app.Url is not { } url || !Urls.NamesFile(url))
        {
            return null;
        }

        if (engine.FileApps != true)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{targetName}\" app.url is a file, and engine \"{engine.Name}\" does not declare that it opens one from this machine's disk: use an engine version that does, or serve the app over http(s)"
            );
        }

        return AppIdentityOf(
            targetName,
            engine.Name,
            engine.ValidateApp?.Invoke(app, new EngineAppCheckInfo { TargetName = targetName, FileApp = true })
        );
    }

    /// <summary>
    /// A <c>file:</c> app URL against the engine that will open it, for a session started with a base URL and no target config: the engine
    /// must declare <see cref="IEngine.FileApps"/>, and its own <see cref="IEngine.ValidateApp"/> is told <see cref="EngineAppCheckInfo.FileApp"/>.
    /// Any other URL passes. The same two checks as <see cref="CheckTargetApp(TargetConfig, IEngine)"/>. Returns the <c>appIdentity</c> the
    /// validate gave, or null when the URL is no file or it gave none.
    /// </summary>
    public static string? CheckFileAppUrl(EngineAppDeclaration app, IEngine engine, string targetName)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(engine);
        if (app.Url is not { } url || !Urls.NamesFile(url))
        {
            return null;
        }

        if (!engine.FileApps)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{targetName}\" app.url is a file, and engine \"{engine.Name}\" does not declare that it opens one from this machine's disk: use an engine version that does, or serve the app over http(s)"
            );
        }

        return AppIdentityOf(
            targetName,
            engine.Name,
            engine.ValidateApp(app, new EngineAppCheckInfo { TargetName = targetName, FileApp = true })
        );
    }

    /// <summary>
    /// Checks <c>app.linkBase</c>: an absolute URL, or a bare custom scheme (<c>shopapp://</c>), with no query or fragment for a path to land after, on
    /// an engine that opens links. The message never echoes the value: it may carry a token. Upstream's <c>checkLinkBase</c>.
    /// </summary>
    public static string? CheckLinkBase(string? linkBase, IEngine? engine, string where) =>
        CheckLinkBase(
            linkBase,
            engine?.Name,
            engine is not null && (engine.Capabilities & EngineCapabilities.OpenLink) != 0,
            where
        );

    /// <summary><see cref="CheckLinkBase(string?, IEngine?, string)"/> for an engine handle, which opens links when it declares <c>Session.OpenLink</c>.</summary>
    public static string? CheckLinkBase(string? linkBase, EngineHandle? engine, string where) =>
        CheckLinkBase(linkBase, engine?.Name, engine?.Session?.OpenLink is not null, where);

    private static string? CheckLinkBase(string? linkBase, string? engineName, bool opensLinks, string where)
    {
        if (linkBase is null)
        {
            return null;
        }

        if (linkBase.Length == 0)
        {
            throw new ConfigurationException("INVALID_CONFIG", where + ".linkBase must be a non-empty string");
        }

        if (!opensLinks)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where
                    + ".linkBase opens links in a device app, and engine "
                    + (engineName ?? "none")
                    + " opens none; a browser target opens paths against app.url"
            );
        }

        if (!Uri.TryCreate(linkBase.Trim(), UriKind.Absolute, out var url))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where
                    + ".linkBase must be an absolute URL such as https://shop.example.com or a scheme such as shopapp://"
            );
        }

        if (Urls.IsRefusedLinkScheme(url.Scheme + ":"))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where + ".linkBase names a refused scheme, " + url.Scheme + ":"
            );
        }

        // Checked on the raw string, which a path joins as written: the URL parser trims whitespace and drops an empty `?` or `#`.
        if (linkBase.AsSpan().IndexOfAny('?', '#') >= 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where + ".linkBase must have no query or fragment: a path joins its end"
            );
        }

        if (!string.Equals(linkBase.Trim(), linkBase, StringComparison.Ordinal))
        {
            throw new ConfigurationException("INVALID_CONFIG", where + ".linkBase must have no surrounding whitespace");
        }

        return linkBase;
    }

    /// <summary>
    /// Checks that the engine takes the form <c>app.launchArguments</c> was declared in: an object only on an engine that declares
    /// <see cref="IEngine.LaunchArgumentValues"/>. Upstream's refusal in <c>checkTargetApp</c>, which the port runs where it runs <see cref="CheckLinkBase(string?, IEngine?, string)"/>.
    /// </summary>
    public static void CheckLaunchArgumentsFor(AppConfig? app, IEngine engine, string where)
    {
        ArgumentNullException.ThrowIfNull(engine);
        CheckLaunchArgumentsFor(app, engine.Name, engine.LaunchArgumentValues, where);
    }

    /// <summary><see cref="CheckLaunchArgumentsFor(AppConfig?, IEngine, string)"/> for an engine handle, which takes the object form when it declares <see cref="EngineHandle.LaunchArgumentValues"/>.</summary>
    public static void CheckLaunchArgumentsFor(AppConfig? app, EngineHandle engine, string where)
    {
        ArgumentNullException.ThrowIfNull(engine);
        CheckLaunchArgumentsFor(app, engine.Name, engine.LaunchArgumentValues == true, where);
    }

    private static void CheckLaunchArgumentsFor(AppConfig? app, string engineName, bool takesObject, string where)
    {
        ArgumentNullException.ThrowIfNull(where);
        if (app is null)
        {
            return;
        }

        var launchArguments = LaunchArgumentRules.CheckLaunchArguments(
            where + ".launchArguments",
            app.LaunchArguments,
            app.LaunchArgumentValues
        );
        if (launchArguments?.Values is not null && !takesObject)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where
                    + ".launchArguments is an object, and engine \""
                    + engineName
                    + "\" takes only a list of strings: write the arguments as a list, or use an engine version that supports the object syntax"
            );
        }
    }

    /// <summary>
    /// Refuses <c>app.permissions: 'all'</c> on an engine that does not grant it: an engine that predates <c>'all'</c> would read the string as a map
    /// of names. Upstream's check in <c>checkTargetApp</c>.
    /// </summary>
    public static void CheckAllPermissions(bool allPermissions, IEngine engine, string where)
    {
        ArgumentNullException.ThrowIfNull(engine);
        CheckAllPermissions(allPermissions, engine.Name, engine.GrantsAllPermissions, where);
    }

    /// <summary><see cref="CheckAllPermissions(bool, IEngine, string)"/> for an engine handle, which grants <c>'all'</c> when it declares <see cref="EngineHandle.GrantsAllPermissions"/>.</summary>
    public static void CheckAllPermissions(bool allPermissions, EngineHandle engine, string where)
    {
        ArgumentNullException.ThrowIfNull(engine);
        CheckAllPermissions(allPermissions, engine.Name, engine.GrantsAllPermissions == true, where);
    }

    private static void CheckAllPermissions(bool allPermissions, string engineName, bool grants, string where)
    {
        if (allPermissions && !grants)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where
                    + ".permissions is 'all', which engine \""
                    + engineName
                    + "\" does not take (it declares no grantsAllPermissions)"
            );
        }
    }

    /// <summary>
    /// Checks <c>app.basicAuth</c>: a username without <c>:</c> (RFC 7617) and a password that is a non-empty string or a
    /// <c>Secrets.Get</c> handle, for an app whose <c>url</c> has an origin to send them to. Messages never echo either value.
    /// Upstream's <c>checkBasicAuth</c> in <c>config/app.ts</c>, which the port runs where it runs <see cref="CheckLinkBase(string?, IEngine?, string)"/>.
    /// </summary>
    public static EngineBasicAuth? CheckBasicAuth(EngineBasicAuth? basicAuth, string? url, bool fileApp, string where)
    {
        ArgumentNullException.ThrowIfNull(where);
        if (basicAuth is null)
        {
            return null;
        }

        var label = where + ".basicAuth";
        if (basicAuth.Username.Length == 0)
        {
            throw new ConfigurationException("INVALID_CONFIG", label + ".username must be a non-empty string");
        }

        if (basicAuth.Username.Contains(':', StringComparison.Ordinal))
        {
            throw new ConfigurationException("INVALID_CONFIG", label + ".username must not contain \":\"");
        }

        if (basicAuth.Password is not string { Length: > 0 } && basicAuth.Password is not Secret)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label + ".password must be a non-empty string or secrets.get(name)"
            );
        }

        // Redacted wherever it shows, so a short one would rewrite ordinary text across the process.
        if (basicAuth.Password is string plain && !ConfigSecrets.IsSecretValue(plain))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label + ".password " + ConfigSecrets.SecretValueProblem(plain) + "; or use secrets.get(name)"
            );
        }

        if (url is null || fileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + " goes to the origin of app.url, and "
                    + (url is null ? "the target declares no url" : "a file url has none")
            );
        }

        return basicAuth;
    }

    /// <summary>What <c>validate</c> reads in place of <c>basicAuth.password</c> (upstream's <c>WITHHELD_PASSWORD</c>).</summary>
    private const string Withheld = "<withheld>";

    /// <summary>
    /// The declaration as <c>validate</c> sees it: <c>basicAuth.password</c> is a placeholder, so an engine's config error can never
    /// echo the credential. An engine checks there whether the app sends Basic credentials at all; the password itself reaches the
    /// engine's start. Upstream's <c>withheldPassword</c>.
    /// </summary>
    internal static EngineBasicAuth? WithheldPassword(EngineBasicAuth? basicAuth) =>
        basicAuth is null ? null : new EngineBasicAuth(basicAuth.Username, Withheld);

    /// <summary>The secret a plain-string <c>app.basicAuth.password</c> registers as: <c>web.basicAuth.password</c> on target <c>web</c> (upstream's <c>basicAuthSecretName</c>).</summary>
    internal static string BasicAuthSecretName(string target) => target + ".basicAuth.password";

    /// <summary>
    /// Resolves one target's app from its declaration. <paramref name="port"/> is the free port the run assigned to a URL declared with
    /// port 0: it replaces the 0 in the base URL and the default readiness probe. <c>{port}</c> in the command and its readiness URL
    /// expands to the port the app is served on, assigned or fixed; while a requested port is unassigned that is 0, so the config resolves
    /// the same way before and after assignment. A free port nothing starts on, and <c>reuseExisting</c> on a free port, are refused: what
    /// already answers cannot serve a port the run assigns. <paramref name="appIdentity"/> is the identity the engine's validate returned
    /// (<see cref="CheckTargetApp(TargetConfig, IEngine)"/>); the resolved identity falls back to it after the declared identity and the URL,
    /// and never to the raw <c>bundleId</c> or <c>appPath</c>: naming the pinned app is the engine's to say.
    /// </summary>
    public static ResolvedApp ResolveTargetApp(
        string targetName,
        AppConfig app,
        string projectRoot,
        int? port = null,
        string? appIdentity = null
    )
    {
        var where = "target \"" + targetName + "\"";
        var declaredBase = app.Url is null ? null : Urls.NormalizeBaseUrl(app.Url);
        var portRequest =
            declaredBase is null || !Urls.RequestsFreePort(declaredBase)
                ? null
                : new PortRequest(new Uri(declaredBase.Href).Host, port);
        var baseUrl =
            declaredBase is not null && portRequest?.Port is { } assigned
                ? Urls.WithPort(declaredBase, assigned)
                : declaredBase;
        int? appPort = baseUrl is null ? null : Urls.PortOf(baseUrl);
        // A file has no host: no site to read frames on, no origin, and nothing to poll.
        var file = baseUrl is not null && Urls.IsFileBase(baseUrl);
        var basicAuth = CheckBasicAuth(app.BasicAuth, app.Url, file, where + " app");

        if (app.Command is null && portRequest is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where
                    + " app.url asks for a free port (port 0), but nothing starts on it: add app.command to start the app there on "
                    + PortToken
            );
        }

        var command = app.Command is null ? null : ExpandCommandPort(app.Command, where + " app.command", appPort);
        if (command is not null)
        {
            Command.CheckLog(command, where + " app.command", projectRoot);
        }

        if (command?.ReuseExisting == true && portRequest is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                where
                    + " app.command.reuseExisting cannot find an app already running on a free port: port 0 is a new port every run; give the app a fixed port, or drop reuseExisting"
            );
        }

        var readyUrl = app.ReadyUrl is null
            ? (file ? null : baseUrl?.Href)
            : HttpUrl(ExpandPort(app.ReadyUrl, appPort, where + " app.readyUrl"), where + " app.readyUrl");
        if (command is not null && readyUrl is null)
        {
            throw new ConfigurationException(
                "APP_URL_REQUIRED",
                file
                    ? where
                        + " declares app.command beside a file app.url, and a file answers no readiness poll: declare app.readyUrl, the http(s) URL the command serves once it is ready"
                    : where + " declares app.command without a URL to poll: declare app.url or app.readyUrl beside it"
            );
        }

        var hostname = baseUrl is null || file ? null : new Uri(baseUrl.Href).Host;
        return new ResolvedApp(
            baseUrl,
            portRequest,
            hostname is null ? null : Urls.SiteOf(hostname),
            app.Environment ?? (hostname is not null && !Urls.IsImplicitTestHost(hostname) ? "production" : "test"),
            app.Identity
                ?? (
                    declaredBase is null ? null
                    : file ? declaredBase.Href
                    : declaredBase.Origin + declaredBase.BasePath
                )
                ?? appIdentity,
            app.BundleId,
            app.AppPath,
            app.LinkBase,
            LaunchArgumentRules.CheckLaunchArguments(
                where + " app.launchArguments",
                app.LaunchArguments,
                app.LaunchArgumentValues
            ),
            app.Permissions,
            app.AllPermissions,
            command,
            command is null ? null : readyUrl,
            basicAuth,
            appIdentity
        );
    }

    /// <summary>
    /// The target's app as the engine reads it at config load (upstream's <c>EngineAppDeclaration</c>): the declaration, and the site its URL
    /// names. The site is a URL's registrable domain, as <see cref="Urls.SiteOf"/> reads it, and null for an app without a URL.
    /// The launch arguments are checked here, so a target built in code is held to what <c>e2e.config.json</c> is.
    /// </summary>
    public static EngineAppDeclaration EngineAppDeclarationOf(string targetName, AppConfig app)
    {
        ArgumentNullException.ThrowIfNull(targetName);
        ArgumentNullException.ThrowIfNull(app);
        var site =
            app.Url is { } url && !Urls.NamesFile(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri)
                ? Urls.SiteOf(uri.Host)
                : null;
        var (launchArguments, launchArgumentValues) = LaunchArgumentRules.EngineLaunchArguments(
            LaunchArgumentRules.CheckLaunchArguments(
                "target \"" + targetName + "\" app.launchArguments",
                app.LaunchArguments,
                app.LaunchArgumentValues
            )
        );
        return new EngineAppDeclaration
        {
            Url = app.Url,
            BasicAuth = WithheldPassword(app.BasicAuth),
            Site = site,
            BundleId = app.BundleId,
            AppPath = app.AppPath,
            LaunchArguments = launchArguments,
            LaunchArgumentValues = launchArgumentValues,
            Permissions = app.Permissions,
            AllPermissions = app.AllPermissions,
        };
    }

    /// <summary>
    /// What an engine's doctor receives about the target's app: its origin and site policy, and what a device launches (upstream's
    /// <c>engineAppInfo</c>). A free port the run has not assigned yet (<c>e2e doctor</c> assigns none) leaves the origin out rather than
    /// report it on port <c>0</c>.
    /// </summary>
    public static EngineAppInfo EngineAppInfoOf(ResolvedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var unassigned = app.PortRequest is { Port: null };
        var (launchArguments, launchArgumentValues) = LaunchArgumentRules.EngineLaunchArguments(app.LaunchArguments);
        return new EngineAppInfo
        {
            // A file has no origin to scope a credential to.
            Origin = unassigned || app.Base is null || Urls.IsFileBase(app.Base) ? null : app.Base.Origin,
            Site = app.Site,
            BundleId = app.BundleId,
            AppPath = app.AppPath,
            LaunchArguments = launchArguments,
            LaunchArgumentValues = launchArgumentValues,
            Permissions = app.Permissions,
            AllPermissions = app.AllPermissions,
        };
    }

    /// <summary>
    /// A target's app as it enters the config digest (upstream's <c>digestTargetApp</c>): the declaration, with the command's env values
    /// reduced to their names. The run's port never enters it, so a worker handed the port reads the same digest.
    /// </summary>
    public static JsonObject DigestTargetApp(AppConfig app)
    {
        // A key the app leaves out stays out, as upstream's obj() drops an undefined one.
        var digest = new JsonObject();
        void Add(string key, JsonNode? value)
        {
            if (value is not null)
            {
                digest[key] = value;
            }
        }

        Add("url", app.Url);
        Add("bundleId", app.BundleId);
        Add("appPath", app.AppPath);
        Add("linkBase", app.LinkBase);
        Add("identity", app.Identity);
        Add("environment", app.Environment);
        Add(
            "launchArguments",
            app.LaunchArguments is not null
                    ? new JsonArray([.. app.LaunchArguments.Select(argument => (JsonNode?)JsonValue.Create(argument))])
                : app.LaunchArgumentValues is null ? null
                : new JsonObject(
                    app.LaunchArgumentValues.Where(pair => pair.Value is not null)
                        .Select(pair =>
                            KeyValuePair.Create(
                                pair.Key,
                                (JsonNode?)(
                                    pair.Value!.Value.Kind switch
                                    {
                                        LaunchArgumentValueKind.String => JsonValue.Create(pair.Value.Value.Text),
                                        LaunchArgumentValueKind.Number => JsonValue.Create(pair.Value.Value.Number),
                                        LaunchArgumentValueKind.Boolean => JsonValue.Create(pair.Value.Value.Flag),
                                        _ => new JsonArray([
                                            .. pair.Value.Value.Items!.Select(item =>
                                                (JsonNode?)JsonValue.Create(item)
                                            ),
                                        ]),
                                    }
                                )
                            )
                        )
                )
        );
        Add(
            "permissions",
            app.AllPermissions ? JsonValue.Create("all")
                : app.Permissions is null ? null
                : new JsonObject(
                    app.Permissions.Select(pair =>
                        KeyValuePair.Create(
                            pair.Key,
                            (JsonNode?)JsonValue.Create(pair.Value.ToString().ToLowerInvariant())
                        )
                    )
                )
        );
        Add("command", app.Command is null ? null : Command.DigestCommand(app.Command));
        Add("readyUrl", app.ReadyUrl);
        // A basic-auth password as its secret's name: a plain one digests as 'plain', a handle by the name it holds.
        Add(
            "basicAuth",
            app.BasicAuth is null
                ? null
                : new JsonObject
                {
                    ["username"] = app.BasicAuth.Username,
                    ["password"] = new JsonObject
                    {
                        ["secretName"] = app.BasicAuth.Password is Secret secret ? secret.Name : "plain",
                    },
                }
        );
        return digest;
    }

    /// <summary>A present value that must be an http(s) URL (upstream's <c>httpUrl</c>).</summary>
    public static string HttpUrl(string value, string label) =>
        Uri.TryCreate(value, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https"
            ? value
            : throw new ConfigurationException("INVALID_CONFIG", label + " must be an http(s) URL");

    /// <summary>Substitutes <c>{port}</c> in one configured string. A target without a URL has no port to offer, so the token there is a config error naming the field.</summary>
    private static string ExpandPort(string value, int? port, string label)
    {
        if (!value.Contains(PortToken, StringComparison.Ordinal))
        {
            return value;
        }

        return port is { } number
            ? value.Replace(PortToken, number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            : throw new ConfigurationException(
                "INVALID_CONFIG",
                label + " uses " + PortToken + ", but the target declares no url to take the port from"
            );
    }

    /// <summary>
    /// Checks what an <c>app.command.env</c> function returned like an <c>env</c> object at config load, drops the null entries, and expands
    /// <c>{port}</c> to the target URL's port (upstream's <c>returnedEnv</c>). <paramref name="label"/> names the command in errors
    /// (<c>target "web" app.command</c>).
    /// </summary>
    internal static IReadOnlyDictionary<string, string> ReturnedEnv(
        IReadOnlyDictionary<string, string?>? returned,
        string label,
        int? port
    ) =>
        returned is null
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                label + ".env must return an object of variable names to strings, like { PORT = \"3000\" }, got null"
            )
            : new ReadOnlyDictionary<string, string>(
                returned
                    .Where(entry => entry.Value is not null)
                    .ToDictionary(
                        entry => entry.Key,
                        entry => ExpandPort(entry.Value!, port, label + ".env." + entry.Key),
                        StringComparer.Ordinal
                    )
            );

    /// <summary>The command with <c>{port}</c> expanded in every <c>args</c> entry and <c>env</c> value.</summary>
    private static CommandConfig ExpandCommandPort(CommandConfig command, string label, int? port) =>
        new()
        {
            Executable = command.Executable,
            Args = command.Args?.Select(arg => ExpandPort(arg, port, label + ".args")).ToList().AsReadOnly(),
            Cwd = command.Cwd,
            Env = command.Env is null
                ? null
                : new ReadOnlyDictionary<string, string>(
                    command.Env.ToDictionary(
                        pair => pair.Key,
                        pair => ExpandPort(pair.Value, port, label + ".env." + pair.Key),
                        StringComparer.Ordinal
                    )
                ),
            InheritEnv = command.InheritEnv,
            StartupTimeout = command.StartupTimeout,
            ShutdownTimeout = command.ShutdownTimeout,
            Log = command.Log,
            ReuseExisting = command.ReuseExisting,
        };
}
