// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The app one target drives, as <see cref="TargetApps.ResolveTargetApp"/> resolved the target's <c>app</c> declaration (upstream's
/// <c>ResolvedApp</c>). Navigation policy, cache and session identity, the report's target record, and the app process all read from here.
/// </summary>
/// <param name="Base">The normalized base URL, or null without a URL.</param>
/// <param name="Site">The site of the base URL, as <see cref="Urls.SiteOf"/> reads it. Null without a URL, which is no policy at all.</param>
/// <param name="Environment"><c>test</c>, <c>staging</c>, or <c>production</c>.</param>
/// <param name="AppIdentity">
/// Names the app under test, keying cache and session entries (upstream's <c>appIdentity</c> of a <c>ResolvedTarget</c>): the target's, else
/// the engine's (<see cref="TargetApps.ResolveTargetIdentity(string, IEngine, string, string, AppConfig)"/>). Null only on an app resolved for
/// what an engine is told (<see cref="TargetApps.EngineAppInfoOf"/>), which keys nothing.
/// </param>
/// <param name="BundleId"><c>app.bundleId</c>.</param>
/// <param name="AppPath"><c>app.appPath</c>.</param>
/// <param name="LinkBase">The link base <c>Screen.NavigateAsync(path)</c> joins on a device target; see <see cref="AppConfig.LinkBase"/>.</param>
/// <param name="LaunchArguments"><c>app.launchArguments</c> as a list of strings; the engine checks it.</param>
/// <param name="LaunchArgumentValues"><c>app.launchArguments</c> as an object of argument name to value, with a null value left out; the engine checks it.</param>
/// <param name="Permissions"><c>app.permissions</c> as a map of permission name to state.</param>
/// <param name="AllPermissions"><c>app.permissions: 'all'</c>.</param>
/// <param name="BasicAuth">The target's <c>app.basicAuth</c>, as declared: a plain password the config registers as a secret, or a <c>Secrets.Get</c> handle.</param>
/// <param name="UnreachableHint">The hint an <c>APP_UNREACHABLE</c> error words (<c>unreachableHint</c>); null when the target has neither a base nor a service.</param>
internal sealed record ResolvedApp(
    NormalizedBaseUrl? Base,
    string? Site,
    string Environment,
    string? AppIdentity,
    string? BundleId,
    string? AppPath,
    string? LinkBase,
    IReadOnlyList<string>? LaunchArguments,
    IReadOnlyDictionary<string, LaunchArgumentValue>? LaunchArgumentValues,
    IReadOnlyDictionary<string, AppPermissionState>? Permissions,
    bool AllPermissions,
    EngineBasicAuth? BasicAuth,
    string? UnreachableHint = null
);

/// <summary>Per-target app resolution (upstream's <c>config/app.ts</c>): the declared <c>app</c> checked, then resolved.</summary>
internal static class TargetApps
{
    /// <summary>
    /// Config load: checks the target's app against the engine that will drive it (upstream's <c>checkTargetApp</c>, run once per target):
    /// core checks the fields it reads itself (<c>url</c>, <c>basicAuth</c>, <c>appIdentity</c>, <c>environment</c>) where the error can name the target, and hands every other field to the engine's <see cref="IEngine.Validate"/>,
    /// told that the app is a file by the harness's one reading of the URL. Core accepts a <c>file:</c> app for any engine: refusing one
    /// is the engine's <c>validate</c>'s to say.
    /// </summary>
    public static void CheckTargetApp(TargetConfig target, IEngine engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        var where = $"target \"{target.Name}\" app";
        CheckAllPermissions(target.App.AllPermissions, engine, where);
        var file = target.App.Url is { } url && Urls.NamesFile(url);
        CheckBasicAuth(target.App.BasicAuth, target.App.Url, file, where, target.App.Service is not null);
        Validate(target.Name, engine, target.App);
    }

    /// <summary>
    /// Runs the engine's <see cref="IEngine.Validate"/> on the declaration (upstream's <c>validateApp</c> in <c>config/app.ts</c>): the
    /// declaration as <see cref="EngineAppDeclarationOf"/> reads it, told whether the app is a file by the harness's one reading of the URL. A throw is rethrown as a config error prefixed with the target's name, keeping a
    /// runner error's code.
    /// </summary>
    internal static void Validate(string targetName, IEngine engine, AppConfig app, object? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(app);
        var declared = EngineAppDeclarationOf(targetName, app);
        try
        {
            engine.Validate(
                declared,
                new EngineValidateOptions { FileApp = app.Url is { } url && Urls.NamesFile(url), Overrides = overrides }
            );
        }
        catch (Exception cause)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"target \"{targetName}\": {cause.Message}",
                cause
            );
        }
    }

    /// <summary><see cref="Validate(string, IEngine, AppConfig, object?)"/> for an engine handle, whose validate a handle may leave out.</summary>
    internal static void Validate(string targetName, EngineHandle engine, AppConfig app, object? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(app);
        var declared = EngineAppDeclarationOf(targetName, app);
        try
        {
            engine.Validate?.Invoke(
                declared,
                new EngineValidateOptions { FileApp = app.Url is { } url && Urls.NamesFile(url), Overrides = overrides }
            );
        }
        catch (Exception cause)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"target \"{targetName}\": {cause.Message}",
                cause
            );
        }
    }

    /// <summary>
    /// Names the app under test (upstream's <c>resolveTargetIdentity</c>): the target's <paramref name="declared"/> <c>appIdentity</c>, else
    /// the engine's <see cref="IEngine.AppIdentity"/>. A blank one from either is <c>INVALID_CONFIG</c>, and the engine is asked only when the
    /// target sets none. <paramref name="targetName"/> null is <c>launch()</c>.
    /// </summary>
    internal static string ResolveTargetIdentity(
        string? targetName,
        IEngine engine,
        string projectRoot,
        string? declared,
        AppConfig app
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        return ResolveTargetIdentity(targetName, engine.Name, engine.AppIdentity, projectRoot, declared, app);
    }

    /// <summary><see cref="ResolveTargetIdentity(string, IEngine, string, string, AppConfig)"/> for an engine handle.</summary>
    internal static string ResolveTargetIdentity(
        string? targetName,
        EngineHandle engine,
        string projectRoot,
        string? declared,
        AppConfig app
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        return ResolveTargetIdentity(targetName, engine.Name, engine.AppIdentity, projectRoot, declared, app);
    }

    /// <summary><see cref="ResolveTargetIdentity(string, IEngine, string, string, AppConfig)"/> for a v2 engine.</summary>
    internal static string ResolveTargetIdentity(
        string? targetName,
        IEngineDefinition engine,
        string projectRoot,
        string? declared,
        AppConfig app
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        return ResolveTargetIdentity(targetName, engine.Name, engine.AppIdentity, projectRoot, declared, app);
    }

    /// <summary>
    /// The name a config target's app goes by where no engine instance is at hand to give it: the target's own, else its engine's, else what
    /// the built-in engine of its platform would say. .NET-only: a JSON target holds no engine until the run creates one, and a report names
    /// every target, ran or not.
    /// </summary>
    internal static string DeclaredAppIdentity(TargetConfig target, string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.AppIdentity is { } declared)
        {
            return declared;
        }

        if (target.Engine is { } definition)
        {
            return ResolveTargetIdentity(target.Name, definition, projectRoot, null, target.App);
        }

        if (target.EngineHandle is { } handle)
        {
            return ResolveTargetIdentity(target.Name, handle, projectRoot, null, target.App);
        }

        var app = target.App;
        return app.BundleId
            ?? WebDefinition.AppIdentityOf(app.Url, app.Service ?? app.ServedBy, projectRoot)
            ?? (app.AppPath is null ? target.Platform : Paths.PortableAppPath(app.AppPath, projectRoot));
    }

    private static string ResolveTargetIdentity(
        string? targetName,
        string engineName,
        Func<EngineAppDeclaration, string, string> appIdentity,
        string projectRoot,
        string? declared,
        AppConfig app
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        var where = targetName is null ? "launch" : $"target \"{targetName}\"";
        if (declared is not null)
        {
            return string.IsNullOrWhiteSpace(declared)
                ? throw new ConfigurationException("INVALID_CONFIG", $"{where} appIdentity must be a non-empty string")
                : declared;
        }

        // A served app the run resolved has its URL in place of its service; the engine names it by the service all the same.
        var declaration = EngineAppDeclarationOf(targetName ?? engineName, app);
        if (app.ServedBy is { } servedBy)
        {
            declaration = declaration with { Service = servedBy };
        }

        string? identity;
        try
        {
            identity = appIdentity(declaration, projectRoot);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"{where}: {cause.Message}",
                cause
            );
        }

        return string.IsNullOrWhiteSpace(identity)
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} engine \"{engineName}\": AppIdentity() must return a non-empty string"
            )
            : identity;
    }

    /// <summary>
    /// <see cref="CheckTargetApp(TargetConfig, IEngine)"/> for an engine handle, the form upstream's <c>checkTargetApp</c> takes: the same
    /// checks against what the handle declares, then its <see cref="EngineHandle.Validate"/>, which a handle may leave out.
    /// </summary>
    public static void CheckTargetApp(TargetConfig target, EngineHandle engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        var where = $"target \"{target.Name}\" app";
        CheckAllPermissions(target.App.AllPermissions, engine, where);
        var file = target.App.Url is { } url && Urls.NamesFile(url);
        CheckBasicAuth(target.App.BasicAuth, target.App.Url, file, where, target.App.Service is not null);
        Validate(target.Name, engine, target.App);
    }

    /// <summary>
    /// <see cref="CheckTargetApp(TargetConfig, IEngine)"/> for a v2 engine definition, the form upstream's <c>checkTargetApp</c> takes for
    /// an engine target: the same checks, then the definition's <see cref="IEngineDefinition.Validate"/>, which a definition may leave
    /// out. A v2 engine declares no <c>grantsAllPermissions</c>: it reads <c>app.permissions</c> as declared, <c>'all'</c> included.
    /// </summary>
    public static void CheckTargetApp(TargetConfig target, IEngineDefinition engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        // Upstream's resolveTargets asks engineProblem first; this is the one check every engine target of the port goes through.
        if (EngineResults.EngineProblem(engine) is { } problem)
        {
            throw new ConfigurationException("INVALID_CONFIG", $"target \"{target.Name}\" {problem}");
        }

        var where = $"target \"{target.Name}\" app";
        var file = target.App.Url is { } url && Urls.NamesFile(url);
        CheckBasicAuth(target.App.BasicAuth, target.App.Url, file, where, target.App.Service is not null);
        Validate(target.Name, engine, target.App);
    }

    /// <summary><see cref="Validate(string, IEngineDefinition, AppConfig, object?)"/> for a v2 engine definition, whose validate a definition may leave out.</summary>
    internal static void Validate(string targetName, IEngineDefinition engine, AppConfig app, object? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(app);
        var declared = EngineAppDeclarationOf(targetName, app);
        try
        {
            engine.Validate?.Invoke(
                declared,
                new EngineValidateOptions { FileApp = app.Url is { } url && Urls.NamesFile(url), Overrides = overrides }
            );
        }
        catch (Exception cause)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"target \"{targetName}\": {cause.Message}",
                cause
            );
        }
    }

    /// <summary>
    /// A <c>file:</c> app URL against the engine that will open it, for a session started with a base URL and no target config: the engine's
    /// own <see cref="IEngine.Validate"/> is told <see cref="EngineValidateOptions.FileApp"/>, and refusing the file is its to say. Any other
    /// URL passes without a validate.
    /// </summary>
    public static void CheckFileAppUrl(
        EngineAppDeclaration app,
        IEngine engine,
        string targetName,
        object? overrides = null
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(engine);
        if (app.Url is not { } url || !Urls.NamesFile(url))
        {
            return;
        }

        try
        {
            engine.Validate(app, new EngineValidateOptions { FileApp = true, Overrides = overrides });
        }
        catch (Exception cause)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"target \"{targetName}\": {cause.Message}",
                cause
            );
        }
    }

    /// <summary><see cref="CheckFileAppUrl(EngineAppDeclaration, IEngine, string, object?)"/> for an engine handle, whose validate it may leave out.</summary>
    public static void CheckFileAppUrl(
        EngineAppDeclaration app,
        EngineHandle engine,
        string targetName,
        object? overrides = null
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(engine);
        if (app.Url is not { } url || !Urls.NamesFile(url))
        {
            return;
        }

        try
        {
            engine.Validate?.Invoke(app, new EngineValidateOptions { FileApp = true, Overrides = overrides });
        }
        catch (Exception cause)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"target \"{targetName}\": {cause.Message}",
                cause
            );
        }
    }

    /// <summary><see cref="CheckFileAppUrl(EngineAppDeclaration, IEngine, string, object?)"/> for a v2 engine definition, whose validate may leave out.</summary>
    internal static void CheckFileAppUrl(
        EngineAppDeclaration app,
        IEngineDefinition engine,
        string targetName,
        object? overrides = null
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(engine);
        if (app.Url is not { } url || !Urls.NamesFile(url))
        {
            return;
        }

        try
        {
            engine.Validate?.Invoke(app, new EngineValidateOptions { FileApp = true, Overrides = overrides });
        }
        catch (Exception cause)
        {
            throw new ConfigurationException(
                cause is E2EException error ? error.Code : "INVALID_CONFIG",
                $"target \"{targetName}\": {cause.Message}",
                cause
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

    internal static void CheckAllPermissions(bool allPermissions, string engineName, bool grants, string where)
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
    /// Upstream's <c>checkBasicAuth</c> in <c>config/app.ts</c>.
    /// </summary>
    public static EngineBasicAuth? CheckBasicAuth(
        EngineBasicAuth? basicAuth,
        string? url,
        bool fileApp,
        string where,
        bool served = false
    )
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

        if ((url is null && !served) || fileApp)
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

    /// <summary>Refuses an <c>environment</c> that is not <c>test</c>, <c>staging</c>, or <c>production</c> (upstream's <c>resolveTargetIdentity</c> check; the config reads its own first).</summary>
    internal static void CheckEnvironment(string where, string? environment)
    {
        if (environment is not null && environment is not ("test" or "staging" or "production"))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} environment must be one of test, staging, production, got \"{environment}\""
            );
        }
    }

    /// <summary>
    /// Resolves one target's app from its declaration. <paramref name="appIdentity"/> is the app's name as
    /// <see cref="ResolveTargetIdentity(string, IEngine, string, string, AppConfig)"/> gave it, null for a resolution that keys nothing.
    /// </summary>
    public static ResolvedApp ResolveTargetApp(
        string targetName,
        AppConfig app,
        string? appIdentity = null,
        string environment = "test"
    )
    {
        var where = "target \"" + targetName + "\"";
        CheckService(app, where + " app");
        var service = app.Service ?? app.ServedBy;
        var baseUrl = app.Url is null ? null : Urls.NormalizeBaseUrl(app.Url);
        // A file has no host: no site to read frames on, and no origin.
        var file = baseUrl is not null && Urls.IsFileBase(baseUrl);
        var basicAuth = CheckBasicAuth(app.BasicAuth, app.Url, file, where + " app", app.Service is not null);
        var hostname = baseUrl is null || file ? null : new Uri(baseUrl.Href).Host;
        // A target with no base URL and no service has no app to open, so no hint.
        var unreachableHint =
            service is not null ? ServiceUnreachableHint(service)
            : baseUrl is not null ? UnreachableHint
            : null;
        return new ResolvedApp(
            baseUrl,
            hostname is null ? null : Urls.SiteOf(hostname),
            environment,
            appIdentity,
            app.BundleId,
            app.AppPath,
            app.LinkBase,
            app.LaunchArguments,
            LaunchArgumentsJson.WithoutNulls(app.LaunchArgumentValues),
            app.Permissions,
            app.AllPermissions,
            basicAuth,
            unreachableHint
        );
    }

    /// <summary>The <c>APP_UNREACHABLE</c> hint of an app a service serves (upstream's <c>unreachableHint</c> in <c>config/targets.ts</c>).</summary>
    internal static string ServiceUnreachableHint(string service) =>
        $"check that service \"{service}\" still serves the app. Set log on its server() to keep its output; with reuseExisting the runner may use a process it did not start";

    // An app names its URL or the service that serves it (upstream's `validateWebApp` in `web/src/definition.ts`).
    private static void CheckService(AppConfig app, string where)
    {
        if (app.Service is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(app.Service))
        {
            throw new ConfigurationException("INVALID_CONFIG", where + ".service must be a non-empty string");
        }

        if (app.Url is not null)
        {
            throw new ConfigurationException("INVALID_CONFIG", where + ": needs exactly one of app.url or app.service");
        }
    }

    /// <summary>
    /// The target with the URL of the service its <c>app.service</c> names, once that service runs; a target that names none is returned as
    /// it is. .NET-only name: upstream's engine reads the service as it starts (<see cref="ServiceApp"/>), where the port's engines take
    /// the target's URL.
    /// </summary>
    public static TargetConfig ServedTarget(TargetConfig target, ServiceValues services)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.App.Service is { } name
            ? target.WithApp(target.App.WithUrl(ServiceApp(name, services).Href))
            : target;
    }

    /// <summary>The URL the value of service <paramref name="name"/> holds, checked (upstream's <c>serviceApp</c> in <c>web/src/definition.ts</c>).</summary>
    internal static NormalizedBaseUrl ServiceApp(string name, ServiceValues services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var url = services.TryGetValue(name, out var value) ? UrlOf(value) : null;
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"web() needs service \"{name}\" to return an object with a non-empty string url"
            );
        }

        NormalizedBaseUrl app;
        try
        {
            app = Urls.NormalizeBaseUrl(url);
        }
        catch (ConfigurationException cause)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"service \"{name}\" returned an invalid url. {cause.Message}",
                cause
            );
        }

        return Urls.IsFileBase(app)
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                $"service \"{name}\" must return an HTTP(S) url. A file URL cannot identify a running service"
            )
            : app;
    }

    // A service's value is whatever its code yields: a `ServerValue`, a dictionary or JSON object with "url", or any object with a
    // string `Url` property.
    private static string? UrlOf(object value) =>
        value switch
        {
            ServerValue server => server.Url,
            JsonObject json => json["url"] is JsonValue text && text.TryGetValue<string>(out var url) ? url : null,
            JsonElement { ValueKind: JsonValueKind.Object } element => element.TryGetProperty("url", out var property)
            && property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null,
            IReadOnlyDictionary<string, string> map => map.GetValueOrDefault("url"),
            IReadOnlyDictionary<string, object?> map => map.GetValueOrDefault("url") as string,
            // An `ExpandoObject` is this kind of dictionary only.
            IDictionary<string, object?> map => map.TryGetValue("url", out var entry) ? entry as string : null,
            _ => value
                .GetType()
                .GetProperty("Url", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                ?.GetValue(value) as string,
        };

    /// <summary>The <c>APP_UNREACHABLE</c> hint of an app at a fixed URL (upstream's <c>unreachableHint</c>).</summary>
    internal const string UnreachableHint =
        "start the app there, point the target's app.url at where it runs, or serve it from a server() service so the runner starts it";

    /// <summary>
    /// The target's app as the engine reads it at config load (upstream's <c>EngineAppDeclaration</c>): the declaration, and the site its URL
    /// names. The site is a URL's registrable domain, as <see cref="Urls.SiteOf"/> reads it, and null for an app without a URL.
    /// The launch arguments go as declared: the engine's own check reads them (<c>E2E.Desktop</c>, <c>E2E.Mobile</c>).
    /// </summary>
    public static EngineAppDeclaration EngineAppDeclarationOf(string targetName, AppConfig app)
    {
        ArgumentNullException.ThrowIfNull(targetName);
        ArgumentNullException.ThrowIfNull(app);
        var site =
            app.Url is { } url && !Urls.NamesFile(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri)
                ? Urls.SiteOf(uri.Host)
                : null;
        return new EngineAppDeclaration
        {
            Url = app.Url,
            Service = app.Service,
            LinkBase = app.LinkBase,
            BasicAuth = WithheldPassword(app.BasicAuth),
            Site = site,
            BundleId = app.BundleId,
            AppPath = app.AppPath,
            LaunchArguments = app.LaunchArguments,
            LaunchArgumentValues = LaunchArgumentsJson.WithoutNulls(app.LaunchArgumentValues),
            Permissions = app.Permissions,
            AllPermissions = app.AllPermissions,
        };
    }

    /// <summary>
    /// The app as an engine receives it: its base URL, origin, and site policy, and what a device launches (upstream's <c>engineApp</c>, the
    /// port's <c>engineAppInfo</c> before it).
    /// </summary>
    public static EngineAppInfo EngineAppInfoOf(ResolvedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var resolvable = app.Base;
        return new EngineAppInfo
        {
            Base = resolvable,
            // A file has no origin to scope a credential to.
            Origin = resolvable is null || Urls.IsFileBase(resolvable) ? null : resolvable.Origin,
            Site = app.Site,
            BundleId = app.BundleId,
            AppPath = app.AppPath,
            LaunchArguments = app.LaunchArguments,
            LaunchArgumentValues = app.LaunchArgumentValues,
            Permissions = app.Permissions,
            AllPermissions = app.AllPermissions,
        };
    }

    /// <summary>
    /// A target's app declaration as it enters the config digest (upstream's <c>digestTargetApp</c>).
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
        Add("service", app.Service);
        Add("bundleId", app.BundleId);
        Add("appPath", app.AppPath);
        Add("linkBase", app.LinkBase);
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
}
