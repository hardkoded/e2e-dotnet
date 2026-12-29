// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>One <c>config.credentials</c> entry, resolved (upstream's <c>ResolvedCredential</c>, <c>config/resolve.ts</c>): an account whose password is the secret <c>{name}.password</c>.</summary>
/// <param name="Name">The entry's name in <c>credentials</c>.</param>
/// <param name="Username">The username from <c>E2E_USER_&lt;NAME&gt;_USERNAME</c> or the config.</param>
/// <param name="Password">The password from <c>E2E_USER_&lt;NAME&gt;_PASSWORD</c> or the config, named <c>&lt;name&gt;.password</c>.</param>
public sealed record ResolvedCredential(string Name, string Username, Secret Password);

/// <summary>
/// The engine of a resolved target as selection reads it: its name, the capabilities it declares, and the secrets its options hold (the slice of
/// upstream's <c>Engine</c> that <c>select</c> and <c>checkEngineSecrets</c> use). .NET-only name.
/// </summary>
internal sealed record ResolvedEngine(
    string Name,
    IReadOnlySet<string> Capabilities,
    IReadOnlyList<Secret>? Secrets = null,
    string? Isolation = null,
    IReadOnlyList<string>? Fixtures = null
);

/// <summary>
/// A target as selection reads it (upstream's <c>ResolvedTarget</c>, <c>config/resolve.ts</c>); null <see cref="Engine"/> grades no capability.
/// <see cref="EngineHandle"/> is the engine the harness drives when the target declared a handle: always a protocol client, as upstream's <c>engine</c>.
/// </summary>
internal sealed record ResolvedTarget(
    string Name,
    string Platform,
    AppConfig App,
    ResolvedEngine? Engine = null,
    EngineHandle? EngineHandle = null
)
{
    /// <summary>What the target is: <c>test</c>, <c>staging</c>, or <c>production</c> (upstream's <c>environment</c>).</summary>
    public string Environment { get; init; } = "test";

    /// <summary>
    /// Engine fixture scopes shared by all targets in the config (upstream's <c>fixtureScopes</c>). On a target without the fixture, the scope is
    /// <see cref="FixtureScope.Worker"/> if <c>isolation: 'worker'</c> is set on every engine with the fixture, and <see cref="FixtureScope.Test"/> otherwise.
    /// </summary>
    public IReadOnlyDictionary<string, string> FixtureScopes { get; init; } = new Dictionary<string, string>();

    /// <summary>The target's <c>trace</c> mode and where it was set (upstream's <c>trace</c>).</summary>
    public ResolvedRecording Trace { get; init; } = new(RecordingMode.RetainOnFailure, RecordingSource.Default);

    /// <summary>The target's <c>video</c> mode and where it was set (upstream's <c>video</c>).</summary>
    public ResolvedRecording Video { get; init; } = new(RecordingMode.Off, RecordingSource.Default);

    /// <summary>
    /// Names the app under test (upstream's <c>appIdentity</c>): the target's, else its engine's. Null only for a JSON target that declares
    /// none, whose engine its platform chooses once the run creates it.
    /// </summary>
    public string? AppIdentity { get; init; }

    /// <summary>
    /// The v2 engine definition the target runs, when it was set in code with <c>E2EConfig.WithTarget(string, Engine{TWorkerData})</c>.
    /// Null for a target that holds no v2 engine.
    /// </summary>
    public IEngineDefinition? EngineDefinition { get; init; }

    /// <summary>Whether a test on this target fails when the app threw an error nothing caught (upstream's <c>failOnAppError</c>).</summary>
    public bool FailOnAppError { get; init; }
}

/// <summary>
/// The resolved config as selection and the test filters read it (upstream's <c>ResolvedConfig</c>, <c>config/resolve.ts</c>). The port has
/// no resolver yet, so only these members exist.
/// </summary>
internal sealed record ResolvedConfig
{
    public required string ProjectRoot { get; init; }

    /// <summary>The loaded config file; null for a config object.</summary>
    public string? ConfigPath { get; init; }

    public bool Ci { get; init; }

    /// <summary>The absolute output directory (upstream's <c>output</c>): where the run writes what <c>OutputLayout</c> names. Empty when the resolver did not set one.</summary>
    public string Output { get; init; } = "";

    /// <summary>The replay cache (upstream's <c>cache</c>), of which <see cref="SinceLastRun"/> reads the directory.</summary>
    public CacheConfig Cache { get; init; } = new();

    /// <summary>Whether the run passes every screenshot assertion without comparing (upstream's <c>ignoreSnapshots</c>).</summary>
    public bool IgnoreSnapshots { get; init; }

    /// <summary>The <c>toPass</c> defaults (upstream's <c>toPass</c>, <c>config/resolve.ts</c>).</summary>
    public PassOptions ToPass { get; init; } =
        new() { Timeout = TimeSpan.Zero, Intervals = ExpectRetry.DefaultIntervals };

    /// <summary>The pauses an <c>expect.poll</c> call starts from: the config's <c>expect.poll.intervals</c> over the defaults (upstream's <c>pollIntervals</c>).</summary>
    public IReadOnlyList<TimeSpan> PollIntervals { get; init; } = ExpectRetry.DefaultIntervals;

    /// <summary>The tolerance a <c>ToHaveScreenshotAsync</c> call starts from: the config's <c>expect.toHaveScreenshot</c> over the defaults (upstream's <c>toHaveScreenshot</c>).</summary>
    internal ScreenshotDefaults ToHaveScreenshot { get; init; } = ScreenshotTolerance.Default;

    public required IReadOnlyList<ResolvedTarget> Targets { get; init; }

    /// <summary>The test filters, in order; empty when unset. A run with <c>--changed-since</c> applies them.</summary>
    public IReadOnlyList<ITestFilter> Filters { get; init; } = [];

    /// <summary>Every secret the run holds, by name: the <c>config.secrets</c> entries and every credential's password.</summary>
    public IReadOnlyList<(string Name, string Value)> AllSecrets { get; init; } = [];

    /// <summary>
    /// The digest of the resolved config (upstream's <c>configDigest</c>, <c>config/resolve.ts</c>), SHA-256 over the canonical JSON of the
    /// declared config with credential material replaced by <c>{ secretName }</c> and env values by <c>{ envName }</c>. Empty when
    /// the resolver did not compute one.
    /// </summary>
    public string ConfigDigest { get; init; } = "";

    /// <summary>The longest a filter's name may be (upstream's <c>MAX_FILTER_NAME</c>, <c>config/resolve.ts</c>).</summary>
    internal const int MaxFilterName = 256;

    // Upstream's computeConfigDigest takes these out of `raw` before the plain rest is cloned: they are reduced below, or never enter.
    // `failOnSkippedFailure`, `ignoreSnapshots`, `maxDuration`, `filters`, `artifacts`, and `output` stay out, as do `trace` and `video` at the top
    // (a target's own enter nowhere, since a target digests by name, platform, and app).
    private static readonly HashSet<string> DigestedApart = new(StringComparer.Ordinal)
    {
        // How two images compare never changes what a step records.
        "expect",
        "failOnSkippedFailure",
        "failOnAppError",
        "ignoreSnapshots",
        "maxDuration",
        "filters",
        "artifacts",
        "output",
        // Where a screenshot is stored never changes what a step records.
        "snapshotPathTemplate",
        "trace",
        "video",
        "targets",
        "credentials",
        "secrets",
        "agents",
        "cache",
        "reporters",
    };

    /// <summary>
    /// Upstream's <c>computeConfigDigest</c>. Only plain data enters: a live value is reduced to its identity first. <c>agents</c> digest
    /// their tools by name, an executor by its name, version, cache, and models, and a model anywhere by its identity; <c>cache.store</c> digests as
    /// whether it is writable; targets digest by declaration; services digest by name, <c>autoStart</c>, and <c>needs</c>; credentials and secrets keep their names and lose their values; a
    /// matcher default under <c>expect</c> digests as its top-level spelling. An <c>artifacts</c> store,
    /// <c>output</c>, <c>trace</c> and <c>video</c> (at the top or on a target), and the reporters that are no type name never enter, so
    /// adding one leaves the replays valid. Differences: the config is the one <see cref="E2EConfig.RawConfig"/> holds, and
    /// <paramref name="agents"/> are the agents' options in code (the fixture's), else the <c>agents</c> the file declares; the port has no
    /// <c>projectId</c> or engine on a target, so neither enters.
    /// </summary>
    internal static string ComputeConfigDigest(
        E2EConfig config,
        IReadOnlyDictionary<string, AgentOptions>? agents = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        var raw = config.RawConfig;
        var sanitized = new JsonObject();
        JsonElement credentials = default;
        JsonElement secrets = default;
        JsonElement declaredAgents = default;
        JsonElement cache = default;
        JsonElement reporters = default;
        JsonElement expect = default;
        if (raw.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in raw.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "credentials":
                        credentials = property.Value;
                        break;
                    case "secrets":
                        secrets = property.Value;
                        break;
                    case "agents":
                        declaredAgents = property.Value;
                        break;
                    case "cache":
                        cache = property.Value;
                        break;
                    case "reporters":
                        reporters = property.Value;
                        break;
                    case "expect":
                        expect = property.Value;
                        break;
                    default:
                        if (!DigestedApart.Contains(property.Name))
                        {
                            sanitized[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                        }

                        break;
                }
            }
        }

        // A reporter object changes nothing about what a run records, so only a type name enters: the built-in ids digest as they always have.
        if (reporters.ValueKind == JsonValueKind.Array)
        {
            sanitized["reporters"] = new JsonArray([
                .. reporters
                    .EnumerateArray()
                    .Where(reporter => reporter.ValueKind == JsonValueKind.String)
                    .Select(reporter => (JsonNode?)JsonValue.Create(reporter.GetString())),
            ]);
        }

        if (agents is not null)
        {
            sanitized["agents"] = DigestAgents(agents);
        }
        else if (declaredAgents.ValueKind != JsonValueKind.Undefined)
        {
            sanitized["agents"] = JsonNode.Parse(declaredAgents.GetRawText());
        }

        if (cache.ValueKind != JsonValueKind.Undefined || config.Cache.Store is not null)
        {
            sanitized["cache"] = DigestCache(cache, config.Cache);
        }

        // A default digests as its top-level spelling, so moving it under `expect` keeps the recordings; `expect.poll` digests
        // as `poll`. How two images compare never changes what a step records, so `expect.toHaveScreenshot` stays out (a config
        // that names it is refused at load today, #2920).
        if (expect.ValueKind == JsonValueKind.Object)
        {
            if (expect.TryGetProperty("timeout", out var timeout))
            {
                sanitized["assertionTimeout"] = JsonNode.Parse(timeout.GetRawText());
            }

            if (expect.TryGetProperty("toPass", out var toPass))
            {
                sanitized["toPass"] = JsonNode.Parse(toPass.GetRawText());
            }

            if (expect.TryGetProperty("poll", out var poll))
            {
                sanitized["poll"] = JsonNode.Parse(poll.GetRawText());
            }
        }

        if (credentials.ValueKind == JsonValueKind.Object)
        {
            // The indexer, not the constructor: JSON tolerates a repeated key, and the last one wins as it does when the config is read.
            var digested = new JsonObject();
            foreach (var credential in credentials.EnumerateObject())
            {
                digested[credential.Name] = DigestCredential(credential);
            }

            sanitized["credentials"] = digested;
        }

        if (secrets.ValueKind == JsonValueKind.Object)
        {
            var digested = new JsonObject();
            foreach (var secret in secrets.EnumerateObject())
            {
                digested[secret.Name] = SecretName(secret.Name);
            }

            sanitized["secrets"] = digested;
        }

        // Targets enter as resolved: see DigestTargets.
        sanitized["targets"] = DigestTargets(config.Targets, config.ProjectRoot);
        if (config.ServiceEntries.Count > 0)
        {
            sanitized["services"] = DigestServices(config.ServiceEntries);
        }

        return Ids.CanonicalDigest(sanitized);
    }

    // A service enters by its name, whether it starts on its own, and the names it needs (upstream's `digestServices`).
    private static JsonArray DigestServices(IReadOnlyList<(string Name, Service Service)> services) =>
        new([
            .. services.Select(entry =>
            {
                var digest = new JsonObject { ["autoStart"] = entry.Service.StartsOnItsOwn };
                if (entry.Service.Needs.Count > 0)
                {
                    digest["needs"] = new JsonArray([
                        .. entry
                            .Service.Needs.Keys.Order(StringComparer.Ordinal)
                            .Select(name => (JsonNode?)JsonValue.Create(name)),
                    ]);
                }

                return (JsonNode?)new JsonArray(JsonValue.Create(entry.Name), digest);
            }),
        ]);

    // A credential keeps its username as written and loses its password for the name of the secret.
    private static JsonObject DigestCredential(JsonProperty credential)
    {
        var digest = new JsonObject();
        if (
            credential.Value.ValueKind == JsonValueKind.Object
            && credential.Value.TryGetProperty("username", out var username)
        )
        {
            digest["username"] = JsonNode.Parse(username.GetRawText());
        }

        digest["password"] = SecretName(credential.Name);
        return digest;
    }

    private static JsonObject SecretName(string name) => new() { ["secretName"] = name };

    /// <summary>
    /// The targets as they enter the config digest (upstream's <c>digestTargets</c>, <c>config/targets.ts</c>): name, platform, the app
    /// as declared (env values reduced to their names and the run's port never), and the engine's declaration, never its live
    /// handle: name, version, contract version, platform, and the sorted capabilities, so two workers whose engines declare different
    /// platforms do not agree on the digest.
    /// Differences: a JSON target has no engine, so none enters for it, and an engine has no
    /// <c>workers</c>; a target's platform is always its own, since the port requires one.
    /// </summary>
    internal static JsonArray DigestTargets(IReadOnlyList<TargetConfig> targets, string projectRoot) =>
        new([
            .. targets.Select(target =>
            {
                var digest = new JsonObject
                {
                    ["name"] = target.Name,
                    ["platform"] = target.Platform,
                    ["app"] = TargetApps.DigestTargetApp(target.App),
                };
                // Upstream's digestTargets takes the target's appIdentity, its own or its engine's; a JSON target's engine comes later.
                var appIdentity =
                    target.Engine is { } definition
                        ? TargetApps.ResolveTargetIdentity(
                            target.Name,
                            definition,
                            projectRoot,
                            target.AppIdentity,
                            target.App
                        )
                    : target.EngineHandle is { } declared
                        ? TargetApps.ResolveTargetIdentity(
                            target.Name,
                            declared,
                            projectRoot,
                            target.AppIdentity,
                            target.App
                        )
                    : target.AppIdentity;
                if (appIdentity is not null)
                {
                    digest["identity"] = appIdentity;
                }

                if (target.Engine is { } engine)
                {
                    var declaration = new JsonObject { ["name"] = engine.Name };
                    if (!string.IsNullOrEmpty(engine.Version))
                    {
                        declaration["version"] = engine.Version;
                    }

                    declaration["platform"] = engine.Platform;
                    digest["engine"] = declaration;
                }
                else if (target.EngineHandle is { } handle)
                {
                    var declaration = new JsonObject { ["name"] = handle.Name };
                    if (!string.IsNullOrEmpty(handle.Version))
                    {
                        declaration["version"] = handle.Version;
                    }

                    declaration["platform"] = handle.Platform;

                    declaration["capabilities"] = new JsonArray([
                        .. handle
                            .Capabilities.Order(StringComparer.Ordinal)
                            .Select(name => (JsonNode?)JsonValue.Create(name)),
                    ]);
                    digest["engine"] = declaration;
                }

                return (JsonNode?)digest;
            }),
        ]);

    /// <summary>
    /// The agents as the digest records them (upstream's <c>digestAgents</c>): the plain options, the tools named, and the executor reduced
    /// to what identifies it. Differences: an option the entry leaves unset enters at its default, since a property cannot tell a default from a
    /// written value.
    /// </summary>
    internal static JsonObject DigestAgents(IReadOnlyDictionary<string, AgentOptions> agents)
    {
        ArgumentNullException.ThrowIfNull(agents);
        var digest = new JsonObject();
        foreach (var (name, entry) in agents)
        {
            var options = new JsonObject
            {
                ["judgmentTimeout"] = (long)entry.JudgmentTimeout.TotalMilliseconds,
                ["maxObservationBytes"] = entry.MaxObservationBytes,
                ["maxInputTokens"] = entry.MaxInputTokens,
                ["maxContextBytes"] = entry.MaxContextBytes,
            };
            if (entry.System is not null)
            {
                options["system"] = entry.System;
            }

            if (entry.Context is not null)
            {
                options["context"] = entry.Context;
            }

            if (entry.MaxSteps is { } maxSteps)
            {
                options["maxSteps"] = maxSteps;
            }

            if (entry.MaxModelCalls is { } maxModelCalls)
            {
                options["maxModelCalls"] = maxModelCalls;
            }

            if (entry.Model is not null)
            {
                options["model"] = ModelIdentity(entry.Model);
            }

            if (entry.Judge is not null)
            {
                options["judge"] = ModelIdentity(entry.Judge);
            }

            if (entry.ProviderOptions is not null)
            {
                var providerOptions = new JsonObject();
                foreach (var (provider, value) in entry.ProviderOptions)
                {
                    providerOptions[provider] =
                        value.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(value.GetRawText());
                }

                options["providerOptions"] = providerOptions;
            }

            if (entry.Tools is not null || entry.ToolFactories is not null)
            {
                // A factory's tool is named by its key, as a defined tool is, so the digest does not call a factory.
                options["tools"] = new JsonArray([
                    .. (entry.Tools?.Keys ?? Enumerable.Empty<string>())
                        .Concat(entry.ToolFactories?.Keys ?? Enumerable.Empty<string>())
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                        .Select(tool => (JsonNode?)JsonValue.Create(tool)),
                ]);
            }

            if (entry.Executor is { } executor)
            {
                var identity = new JsonObject { ["name"] = executor.Name };
                if (executor.Version is not null)
                {
                    identity["version"] = executor.Version;
                }

                identity["cache"] = executor.Cache == ExecutorCache.Off ? "off" : "inherit";
                if (executor.Model is not null)
                {
                    identity["model"] = ModelIdentity(executor.Model);
                }

                if (executor.Judge is not null)
                {
                    identity["judge"] = ModelIdentity(executor.Judge);
                }

                options["executor"] = identity;
            }

            digest[name] = options;
        }

        return digest;
    }

    /// <summary>
    /// <c>cache</c> as the digest records it (upstream's <c>digestCache</c>): the options as written, with the store reduced to whether it writes.
    /// </summary>
    internal static JsonObject DigestCache(JsonElement declared, CacheConfig cache)
    {
        var digest =
            declared.ValueKind == JsonValueKind.Object ? (JsonObject)JsonNode.Parse(declared.GetRawText())! : [];
        if (cache.Store is not null)
        {
            digest["store"] = new JsonObject { ["writable"] = cache.Store.Writable };
        }

        return digest;
    }

    /// <summary>
    /// The digest-stable identity of a live model (upstream's <c>modelIdentity</c>). Differences: a model here is its name alone
    /// (<see cref="IAgentModel.Name"/>), where upstream's carries a provider, a model id, and a specification version.
    /// </summary>
    internal static JsonObject ModelIdentity(IAgentModel model) => new() { ["name"] = model.Name };

    /// <summary>
    /// Resolves a config whose targets may hold an engine (upstream's <c>resolve</c>, <c>config/resolve.ts</c>, the part that builds
    /// <c>ResolvedTarget</c> from each target's <c>engine</c> and runs <see cref="CheckEngineSecrets"/> at load). .NET-only name and place beside
    /// <c>HostTestFilters.Resolve</c>: the port has no full resolver yet, and this builds only the targets and the checked secrets. Differences:
    /// a target's engine comes from <see cref="TargetConfig.EngineHandle"/>, set in code with <see cref="E2EConfig.WithTarget(string, EngineHandle)"/>; a JSON target
    /// has none. <c>Filters</c> stay empty. <c>HostTestFilters.Resolve</c>, the run path, builds its one target with <see cref="ResolveTarget"/> and
    /// runs <see cref="CheckEngineSecrets"/> too.
    /// </summary>
    internal static ResolvedConfig Resolve(E2EConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var targets = new List<ResolvedTarget>(config.Targets.Count);
        foreach (var target in config.Targets)
        {
            targets.Add(ResolveTarget(target, config.ProjectRoot));
        }

        // Upstream's resolveTargets: the scope of an engine fixture is shared by every target.
        var fixtureScopes = new Dictionary<string, string>();
        foreach (var engine in targets.Select(target => target.Engine))
        {
            foreach (var fixture in engine?.Fixtures ?? [])
            {
                if (!fixtureScopes.TryGetValue(fixture, out var scope) || scope != FixtureScope.Test)
                {
                    fixtureScopes[fixture] =
                        engine?.Isolation == EngineIsolation.Worker ? FixtureScope.Worker : FixtureScope.Test;
                }
            }
        }

        for (var index = 0; index < targets.Count; index++)
        {
            targets[index] = targets[index] with { FixtureScopes = fixtureScopes };
        }

        CheckEngineSecrets(targets, config.Secrets, config.Credentials);
        CheckBasicAuthSecrets(targets, config.Secrets, config.Credentials);
        CheckTargetNeeds(config);
        return new ResolvedConfig
        {
            ProjectRoot = config.ProjectRoot,
            ConfigPath = config.ConfigPath,
            Ci = config.Ci,
            Output = config.Output,
            Cache = config.Cache,
            IgnoreSnapshots = config.IgnoreSnapshots,
            ToPass = config.ToPass,
            PollIntervals = config.PollIntervals,
            ToHaveScreenshot = config.ToHaveScreenshot,
            Targets = targets,
            ConfigDigest = ComputeConfigDigest(config),
            AllSecrets = [.. config.AllSecrets.Select(secret => (secret.Name, secret.Value))],
        };
    }

    /// <summary>
    /// Every target's <c>needs</c> names a service the config defines, so a typo fails at load instead of when the service is started (upstream's
    /// needs check in <c>config/targets.ts</c>).
    /// </summary>
    internal static void CheckTargetNeeds(E2EConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        // The services' own `needs` and their startup order (upstream's `resolveServices` in `config/resolve-run.ts`).
        ResolvedServices.Resolve(config.ServiceEntries);
        var names = new HashSet<string>(config.ServiceEntries.Select(entry => entry.Name), StringComparer.Ordinal);
        foreach (var target in config.Targets)
        {
            // A config file cannot say this; a target set in code can.
            if (target.App.Service is not null && target.Platform != "web")
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"target \"{target.Name}\": app.service serves a web app, and the target's platform is {target.Platform}"
                );
            }

            // Ahead of the needs, which list the service too, so the error says where the name came from (upstream's `resolveRun`).
            if (target.App.Service is { } service && !names.Contains(service))
            {
                var available =
                    names.Count == 0 ? "the config has no services" : "services are " + string.Join(", ", names);
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"target \"{target.Name}\" app.service names service \"{service}\", which isn't configured; {available}"
                        + Suggestions.DidYouMean(service, [.. names])
                );
            }

            foreach (var needed in target.Needs)
            {
                if (!names.Contains(needed))
                {
                    throw new ConfigurationException(
                        "INVALID_CONFIG",
                        "target "
                            + LocatorExpect.Quote(target.Name)
                            + " needs "
                            + LocatorExpect.Quote(needed)
                            + ", which is not a service; the services are: "
                            + (names.Count == 0 ? "none" : string.Join(", ", names))
                    );
                }
            }
        }
    }

    /// <summary>The resolved form of one target: its engine, when it holds one, reduced to what selection and the secret check read.</summary>
    internal static ResolvedTarget ResolveTarget(TargetConfig target, string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Engine is { } engine)
        {
            // A v2 engine target: its definition's validate checks the app, and the slice it feeds selection and the secret check reads
            // carries what the definition declares (its name, version, platform, and secrets).
            TargetApps.CheckTargetApp(target, engine);
            var appIdentity = TargetApps.ResolveTargetIdentity(
                target.Name,
                engine,
                projectRoot,
                target.AppIdentity,
                target.App
            );
            return new ResolvedTarget(
                target.Name,
                target.Platform,
                target.App,
                new ResolvedEngine(engine.Name, NoCapabilities(), engine.Secrets, null, null)
            )
            {
                Environment = target.Environment,
                AppIdentity = appIdentity,
                EngineDefinition = engine,
                FailOnAppError = target.FailOnAppError,
            };
        }

        if (target.EngineHandle is { } declared)
        {
            TargetApps.CheckTargetApp(target, declared);
            var appIdentity = TargetApps.ResolveTargetIdentity(
                target.Name,
                declared,
                projectRoot,
                target.AppIdentity,
                target.App
            );
            return new ResolvedTarget(
                target.Name,
                target.Platform,
                target.App,
                new ResolvedEngine(
                    declared.Name,
                    declared.Capabilities,
                    declared.Secrets,
                    declared.Isolation,
                    declared.Fixtures?.Keys.ToList()
                ),
                declared
            )
            {
                Environment = target.Environment,
                AppIdentity = appIdentity,
                FailOnAppError = target.FailOnAppError,
            };
        }

        return new ResolvedTarget(target.Name, target.Platform, target.App, null)
        {
            AppIdentity = target.AppIdentity,
            Environment = target.Environment,
            FailOnAppError = target.FailOnAppError,
        };
    }

    /// <summary>The capability set of an engine definition: a v2 definition declares no capabilities; they are known from the handles its engine opens.</summary>
    private static IReadOnlySet<string> NoCapabilities() => new HashSet<string>();

    /// <summary>
    /// Every secret an engine's options hold (a <c>Secrets.Get</c> the config evaluated before any run existed) names a configured secret, so a
    /// typo fails at load with the nearest name, not mid-run (upstream's <c>checkEngineSecrets</c>, <c>config/resolve.ts</c>). A credential's
    /// password is not one: an engine option takes a <c>secrets</c> entry. <see cref="Resolve"/> calls it, as upstream's <c>resolve</c> does.
    /// </summary>
    internal static void CheckEngineSecrets(
        IReadOnlyList<ResolvedTarget> targets,
        Secrets secrets,
        IReadOnlyDictionary<string, ResolvedCredential> credentials
    )
    {
        foreach (var target in targets)
        {
            foreach (var secret in target.Engine?.Secrets ?? [])
            {
                if (secrets.Names.Contains(secret.Name, StringComparer.Ordinal))
                {
                    continue;
                }

                var credential = ConfigSecrets.CredentialNamed(secret.Name, credentials);
                var hint = credential is null
                    ? Suggestions.DidYouMean(secret.Name, [.. secrets.Names])
                    : "; credential "
                        + LocatorExpect.Quote(credential.Name)
                        + " is not a secrets entry, and an engine option takes one: declare the value under config.secrets";
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "target "
                        + LocatorExpect.Quote(target.Name)
                        + " engine "
                        + target.Engine!.Name
                        + " uses secrets.get("
                        + LocatorExpect.Quote(secret.Name)
                        + "), which is not configured; add it to config.secrets"
                        + hint
                );
            }
        }
    }

    /// <summary>
    /// Every <c>Secrets.Get</c> handle a target's <c>app.basicAuth.password</c> holds names a <c>config.secrets</c> entry, so a typo
    /// fails the config load instead of the first attempt that resolves it. A credential's password is not one: <c>basicAuth</c>
    /// takes a <c>secrets</c> entry. Upstream's <c>checkBasicAuthSecrets</c> in <c>config/basic-auth.ts</c>; <see cref="Resolve"/> calls
    /// it, as upstream's <c>resolve</c> does.
    /// </summary>
    internal static void CheckBasicAuthSecrets(
        IReadOnlyList<ResolvedTarget> targets,
        Secrets secrets,
        IReadOnlyDictionary<string, ResolvedCredential> credentials
    )
    {
        foreach (var target in targets)
        {
            if (
                target.App.BasicAuth?.Password is not Secret secret
                || secrets.Names.Contains(secret.Name, StringComparer.Ordinal)
            )
            {
                continue;
            }

            var credential = ConfigSecrets.CredentialNamed(secret.Name, credentials);
            var hint = credential is null
                ? Suggestions.DidYouMean(secret.Name, [.. secrets.Names])
                : "; credential "
                    + LocatorExpect.Quote(credential.Name)
                    + " is not a secrets entry, and basicAuth takes one: declare the value under config.secrets";
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "target "
                    + LocatorExpect.Quote(target.Name)
                    + " app.basicAuth.password uses secrets.get("
                    + LocatorExpect.Quote(secret.Name)
                    + "), which is not configured; add it to config.secrets"
                    + hint
            );
        }
    }

    /// <summary>
    /// Resolves the test filters (upstream's <c>resolveTestFilters</c>, <c>config/resolve.ts</c>): the list in declaration order, empty when
    /// null. A filter's name is how the report and errors tell it apart, so each name follows the target name rules, is at most
    /// <see cref="MaxFilterName"/> characters, and is unique. A null item (upstream's hole, or an item that is no <c>TestFilter</c>) is
    /// refused. Differences: upstream's refusals of a value that is not a list, of a function in the list, and of an item without a
    /// <c>filter</c> function have no port, since the list and its items are typed.
    /// </summary>
    internal static IReadOnlyList<ITestFilter> ResolveTestFilters(IReadOnlyList<ITestFilter?>? raw)
    {
        if (raw is null)
        {
            return [];
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var filters = new List<ITestFilter>(raw.Count);
        for (var index = 0; index < raw.Count; index++)
        {
            if (raw[index] is not { Name: { } name } value)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"filters[{index}] must be a TestFilter: {{ name, filter(tests, context) }}"
                );
            }

            if (!E2EConfig.ValidName(name))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"invalid filter name {LocatorExpect.Quote(name)}: names are ASCII letters, numbers, \"_\", \"-\", or \".\", and cannot be only dots"
                );
            }

            if (name.Length > MaxFilterName)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"filter name {LocatorExpect.Quote(ReportFormat.Ellipsize(name, 32))} is longer than {MaxFilterName} characters"
                );
            }

            if (!names.Add(name))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"filters has two filters named {LocatorExpect.Quote(name)}; the report tells filters apart by name"
                );
            }

            filters.Add(value);
        }

        return filters;
    }
}
