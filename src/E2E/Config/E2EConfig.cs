// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// The resolved <c>e2e.config.json</c>. The JSON shape follows upstream <c>e2e.config.ts</c>:
/// <c>targets[].app.url</c>, named <c>agents</c>, top-level timeouts in milliseconds,
/// <c>retries</c>, <c>cache</c>, <c>secrets</c>, and <c>reporters</c> (type names, .NET-only). Unknown keys fail with
/// <c>INVALID_CONFIG</c>. <c>E2ETest</c> finds and applies this file; a fixture can
/// still override each value. There is no default model.
/// </summary>
public sealed class E2EConfig
{
    /// <summary>The file name <see cref="Find"/> looks for.</summary>
    public const string FileName = "e2e.config.json";

    private static readonly Dictionary<string, string> MovedKeys = new(StringComparer.Ordinal)
    {
        ["app"] = "the app under test is declared on its target: targets: [{ \"app\": { \"url\": ... } }]",
        ["engine"] = "the engine is chosen by the fixture; declare the target as targets: [{ \"platform\": \"web\" }]",
        ["agent"] = "agents are named: agents: { \"default\": { \"model\": ... } }",
        ["timeouts"] =
            "timeouts are top-level milliseconds: timeout, launchTimeout, actionTimeout, assertionTimeout, cleanupTimeout",
        ["testIgnore"] =
            "there are no test globs: the test project decides which tests run, so filter with dotnet test --filter",
        ["outputDir"] = "use output (default \".e2e\") to set the results directory",
        ["model"] = "models belong on an agent: agents: { \"default\": { \"model\": ... } }",
        ["browser"] = "browser is a web engine option, set in code: WebEngineOptions.BrowserName",
        ["headless"] =
            "runs are headless by default; pass --headed on the CLI, or set E2E_HEADLESS=0 for tests, to show the browser",
        ["viewport"] = "viewport is a web engine option, set in code: WebEngineOptions.Viewport",
        ["env"] =
            "declare secrets / credentials, or start an app that needs environment variables in code with E2EConfig.WithService and Define.Server",
        ["globalSetup"] =
            "declare shared setup as a service in code with E2EConfig.WithService and Define.Service; use an [E2ESetup] test only to prepare named sessions",
        ["globalTeardown"] = "run shared teardown when a service stops: E2EConfig.WithService and Define.Service",
    };

    // Upstream's CONFIG_LOOKALIKES, in the port's terms: it loads only e2e.config.json, so upstream's script names are lookalikes here too.
    private static readonly string[] ConfigLookalikes =
    [
        "e2e.config.ts",
        "e2e.config.mts",
        "e2e.config.js",
        "e2e.config.mjs",
        "e2e.config.cjs",
        "e2e.config.cts",
        "e2e.config.yaml",
        "e2e.config.yml",
        "e2e.config.tsx",
        "e2e.config.jsx",
        "e2e.config.json.json",
        "e2e.json",
        "e2e-config.json",
        "e2e.conf.json",
    ];

    private static readonly string[] SkippedChildDirectories =
    [
        "node_modules",
        "dist",
        "build",
        "out",
        "coverage",
        "bin",
        "obj",
    ];

    private static readonly string[] MonorepoParents = ["apps", "packages"];

    // Upstream's REMOVED_TOP_LEVEL_KEYS: keys the runner used to accept, each mapped to what replaces it.
    private static readonly Dictionary<string, string> RemovedTopLevelKeys = new(StringComparer.Ordinal)
    {
        ["specVersion"] = "delete it; the runner version is the format version",
        ["limits"] =
            "set maxInputTokens (it was limits.maxModelTokensPerCall) and maxContextBytes (it was limits.maxAgentContextBytes) on each agent; the runner fixes maxLedgerBytes and maxEventsPerStep",
    };

    // Upstream's REMOVED_AGENT_KEYS: agent keys the runner used to accept, each mapped to what replaces it.
    private static readonly Dictionary<string, string> RemovedAgentKeys = new(StringComparer.Ordinal)
    {
        ["timeout"] = "use judgmentTimeout, the deadline of one assert, waitFor, or extract call",
        ["maxTurns"] = "use maxModelCalls, the model requests one agent call may make",
        ["maxModelTokensPerCall"] = "use maxInputTokens",
        ["limits"] = "set maxInputTokens and maxContextBytes on the agent; the runner fixes the other limits",
        ["maxAgentContextBytes"] = "use maxContextBytes",
    };

    private static readonly string[] TopLevelKeys =
    [
        "targets",
        "timeout",
        "launchTimeout",
        "actionTimeout",
        "assertionTimeout",
        "toPass",
        "expect",
        "cleanupTimeout",
        "retries",
        "failOnSkippedFailure",
        "failOnAppError",
        "maxDuration",
        "agents",
        "cache",
        "ignoreSnapshots",
        "secrets",
        "credentials",
        "artifacts",
        "output",
        "snapshotPathTemplate",
        "trace",
        "video",
        "testAssembly",
        "reporters",
    ];

    // Upstream keys the .NET port does not implement. They fail loudly rather than being ignored.
    private static readonly string[] UnsupportedTopLevelKeys = ["projectId", "tests", "workers"];

    private static readonly string[] ReporterKeys = ["type", "options"];

    // The keys the `expect` group takes, in upstream's order: its unknown-key messages name them all, although the port reads
    // `timeout`, `toPass`, `poll`, and `toHaveScreenshot`.
    private static readonly string[] ExpectKeys = ["timeout", "toPass", "poll", "toHaveScreenshot"];

    private static readonly string[] TargetKeys =
    [
        "name",
        "platform",
        "appIdentity",
        "environment",
        "app",
        "trace",
        "video",
        "failOnAppError",
        "needs",
    ];

    private static readonly string[] UnsupportedTargetKeys = ["engine"];

    private static readonly string[] CredentialKeys = ["username", "password"];

    // Every key a target's app takes (upstream's TARGET_APP_KEYS): a web target that names a device key is refused by the web engine, as upstream does.
    private static readonly string[] AppKeys =
    [
        "url",
        "service",
        "basicAuth",
        "bundleId",
        "appPath",
        "linkBase",
        "launchArguments",
        "permissions",
    ];

    private static readonly string[] MobileAppKeys =
    [
        "basicAuth",
        "bundleId",
        "appPath",
        "linkBase",
        "launchArguments",
        "permissions",
    ];

    private static readonly string[] WindowsAppKeys =
    [
        "basicAuth",
        "bundleId",
        "appPath",
        "linkBase",
        "launchArguments",
    ];

    // A Windows or macOS desktop app has no permissions to grant.
    private static readonly string[] UnsupportedAppKeys = ["permissions"];

    private static readonly string[] Environments = ["test", "staging", "production"];

    private static readonly string[] Platforms = ["web", "ios", "android", "windows", "macos", "electron"];

    private static readonly string[] AgentKeys =
    [
        "model",
        "judge",
        "provider",
        "system",
        "context",
        "baseUrl",
        "apiKeyEnv",
        "maxSteps",
        "maxModelCalls",
        "judgmentTimeout",
        "maxObservationBytes",
        "maxInputTokens",
        "maxContextBytes",
        "providerOptions",
        "tools",
        "executor",
    ];

    private static readonly string[] UnsupportedAgentKeys = [];

    private static readonly string[] CacheKeys = ["mode", "dir", "strict"];

    // A store is code: a JSON file cannot name one. Upstream's `cache.store` and `artifacts.store` are `E2EConfig.WithCacheStore` and `E2EConfig.WithArtifactStore`.
    private static readonly string[] UnsupportedCacheKeys = ["store"];

    private static readonly string[] ArtifactsKeys = [];

    private static readonly string[] UnsupportedArtifactsKeys = ["store"];

    // Upstream's VIDEO_MOVED: where a video fact lives now, for a config that still says it the old way.
    private const string VideoMoved =
        "video is its own option: video: 'on' in the config or on a target, video: 'retain-on-failure' to keep only failed attempts' recordings, or E2E_VIDEO=<mode> for one run";

    // What `WithCacheStore` re-reads the cache from: the `cache` value as written and the environment it was read against.
    private JsonElement? _rawCache;
    private CliOverrides _cli = new();

    private Func<string, string?> _environment = Environment.GetEnvironmentVariable;

    private E2EConfig() { }

    /// <summary>The file this config was read from, or null for the defaults.</summary>
    public string? ConfigPath { get; private init; }

    /// <summary>The config file's directory. Relative paths such as <c>cache.dir</c> resolve against it.</summary>
    public string ProjectRoot { get; private init; } = "";

    /// <summary>True when the <c>CI</c> environment variable is set to a true value.</summary>
    public bool Ci { get; private init; }

    public IReadOnlyList<TargetConfig> Targets { get; private set; } = [];

    /// <summary>
    /// The target the run is on: the one <c>E2E_TARGET</c> names (the port's counterpart of <c>e2e run --target</c>, one name), else the only
    /// one the config declares. .NET-only: a fixture, a host, or a command with no target of its own reads it. With several
    /// targets and no <c>E2E_TARGET</c> it throws <c>TARGET_REQUIRED</c> (upstream's <c>selectTarget</c>): set <c>E2E_TARGET</c> or name one from <see cref="Targets"/>.
    /// </summary>
    public TargetConfig Target =>
        SelectTarget.Select(Targets, SelectedTarget, "set E2E_TARGET or name one of them from E2EConfig.Targets");

    /// <summary>The name <c>E2E_TARGET</c> gave when the config loaded; null when it was unset or blank.</summary>
    private string? SelectedTarget { get; init; }

    /// <summary>Whole-test timeout. Upstream <c>timeout</c>, 120 s by default.</summary>
    public TimeSpan Timeout { get; private init; } = E2EDefaults.TestTimeout;

    /// <summary>Engine start timeout. Upstream <c>launchTimeout</c>, 60 s by default.</summary>
    public TimeSpan LaunchTimeout { get; private init; } = E2EDefaults.LaunchTimeout;

    public TimeSpan ActionTimeout { get; private init; } = E2EDefaults.ActionTimeout;

    /// <summary>
    /// The default <c>expect</c> deadline, 5 s by default: upstream's <c>expect.timeout</c>, or its older spelling
    /// <c>assertionTimeout</c>. Setting both is <c>INVALID_CONFIG</c>.
    /// </summary>
    public TimeSpan AssertionTimeout { get; private init; } = E2EDefaults.AssertionTimeout;

    /// <summary>
    /// Upstream's <c>toPass</c> defaults (its older spelling, or <c>expect.toPass</c>; setting both is <c>INVALID_CONFIG</c>): the
    /// default timeout (zero, so only the test's deadline applies) and pauses of <see cref="ValueExpectation{T}.ToPassAsync(PassOptions?, CancellationToken)"/>.
    /// </summary>
    public PassOptions ToPass { get; private init; } =
        new() { Timeout = TimeSpan.Zero, Intervals = ExpectRetry.DefaultIntervals };

    /// <summary>
    /// Upstream's <c>expect.poll.intervals</c> (<c>ResolvedConfig.pollIntervals</c>): the pauses an <c>expect.poll</c> call starts from,
    /// 100, 250, 500, and 1000 ms by default. Each is a positive whole number of milliseconds, and the last pause repeats.
    /// </summary>
    public IReadOnlyList<TimeSpan> PollIntervals { get; private init; } = ExpectRetry.DefaultIntervals;

    /// <summary>
    /// Upstream's <c>expect.toHaveScreenshot</c> resolved (<c>ResolvedConfig.toHaveScreenshot</c>): the tolerance a <c>ToHaveScreenshotAsync</c> call
    /// starts from, 0.2 for <c>threshold</c> and no pixel budget by default. It stays out of <see cref="ResolvedConfig.ComputeConfigDigest"/>.
    /// </summary>
    internal ScreenshotDefaults ToHaveScreenshot { get; private init; } = ScreenshotTolerance.Default;

    /// <summary>Engine shutdown timeout. Upstream <c>cleanupTimeout</c>, 30 s by default.</summary>
    public TimeSpan CleanupTimeout { get; private init; } = E2EDefaults.CleanupTimeout;

    /// <summary>
    /// Upstream <c>failOnSkippedFailure</c>, false by default. Recorded and validated only: the port has no runner, so nothing reads it
    /// (upstream's runner decides the exit code from it). It stays out of <see cref="ResolvedConfig.ComputeConfigDigest"/>.
    /// </summary>
    public bool FailOnSkippedFailure { get; private init; }

    /// <summary>
    /// Upstream <c>failOnAppError</c>: fails a test with <c>APP_ERROR</c> when the app threw an error nothing caught during it and the test passed
    /// otherwise; false by default. A target's <c>failOnAppError</c> wins over it, and a test's or a group's own over both. It stays out of
    /// <see cref="ResolvedConfig.ComputeConfigDigest"/>; the <c>--since-last-run</c> record mixes in which targets have it on, so turning it on or
    /// off runs the tests again.
    /// </summary>
    public bool FailOnAppError { get; private init; }

    /// <summary>
    /// Upstream <c>ignoreSnapshots</c> (<c>ResolvedConfig.ignoreSnapshots</c>): every <c>ToHaveScreenshotAsync</c> passes without reading the screen or a
    /// stored screenshot, and writes nothing, <c>E2E_UPDATE_SNAPSHOTS=1</c> too. False by default; <c>E2E_IGNORE_SNAPSHOTS=1</c> (upstream's
    /// <c>--ignore-snapshots</c>) or <see cref="CliOverrides.IgnoreSnapshots"/> turns it on for one run over the config. It stays out of
    /// <see cref="ResolvedConfig.ComputeConfigDigest"/>, since skipping a comparison never changes what a step records.
    /// </summary>
    public bool IgnoreSnapshots { get; private init; }

    /// <summary>
    /// Upstream <c>maxDuration</c>: the run's duration limit, unset by default. Recorded and validated only: the port has no runner to stop
    /// (the test framework owns the run). It stays out of <see cref="ResolvedConfig.ComputeConfigDigest"/>.
    /// </summary>
    public TimeSpan? MaxDuration { get; private init; }

    /// <summary>0 to 10. Defaults to 1 in CI and 0 elsewhere. NUnit retries still come from <c>[Retry]</c>.</summary>
    public int Retries { get; private init; }

    public IReadOnlyDictionary<string, AgentConfig> Agents { get; private set; } =
        ReadOnlyDictionary<string, AgentConfig>.Empty;

    /// <summary>
    /// The agents unpinned tests run as (upstream's <c>agentNames</c>): <c>default</c>, or the names <c>--agent</c> gave, in order and
    /// deduplicated. Never empty.
    /// </summary>
    public IReadOnlyList<string> AgentNames { get; private init; } = ["default"];

    /// <summary>The first of <see cref="AgentNames"/>, <c>default</c> unless <c>--agent</c> picked another: the run's agent where exactly one is wanted. It always exists; its model may be null.</summary>
    public AgentConfig Agent => Agents[AgentNames[0]];

    /// <summary>
    /// The absolute path of the test assembly <c>e2e mcp</c> runs a test from (<c>open_session {test}</c>), or null. .NET-only: upstream
    /// collects tests from its <c>tests</c> globs. The config's <c>testAssembly</c> is relative to the config's directory.
    /// </summary>
    public string? TestAssembly { get; private init; }

    public CacheConfig Cache { get; private set; } = new();

    /// <summary>
    /// The reporters the config lists, in config order (upstream's <c>reporters</c>, <c>ResolvedConfig.customReporters</c>). .NET-only shape: an
    /// entry names a <see cref="Reporter"/> type, and the reporter is built when the run ends (see <see cref="Reporters"/>).
    /// </summary>
    internal IReadOnlyList<ReporterEntry> Reporters { get; private init; } = [];

    /// <summary>
    /// The reporter objects built in code (upstream's <c>ResolvedConfig.customReporters</c>), set with <see cref="WithReporter"/>. They never
    /// enter <see cref="ResolvedConfig.ComputeConfigDigest"/>, whatever they hold.
    /// </summary>
    internal IReadOnlyList<Reporter> CustomReporters { get; private set; } = [];

    /// <summary>
    /// Where artifacts go, over the files under the results directory (upstream's <c>artifacts.store</c>, <c>ResolvedConfig.artifactStore</c>).
    /// None by default. A store is code, so the config file cannot name one: <see cref="WithArtifactStore"/> sets it.
    /// </summary>
    public IArtifactStore? ArtifactStore { get; private set; }

    /// <summary>
    /// The absolute directory the runs write their results to: <c>output</c>, else <c>&lt;ProjectRoot&gt;/.e2e</c>. Results go to
    /// <c>results/</c> under it, the session stores to <c>sessions/</c>, and an <c>e2e mcp</c> recording to <c>videos/</c>. Upstream's
    /// <c>ResolvedConfig.output</c>. It is checked when read, not when the config loads, so <c>--output</c> can replace a configured value
    /// that is refused (upstream checks only the one that is used). Throws <c>INVALID_CONFIG</c> for a directory the run cannot own.
    /// </summary>
    public string Output => ResolveOutput(null);

    private JsonElement? _rawOutput;

    /// <summary>
    /// Where <c>ToHaveScreenshotAsync</c> keeps a stored screenshot, from the project root: <c>snapshotPathTemplate</c>, else beside the test file.
    /// Upstream's <c>ResolvedConfig.snapshotPathTemplate</c>. Tokens: <c>{testFilePath}</c>, <c>{testFileDir}</c>, <c>{testFileName}</c>,
    /// <c>{arg}</c>, <c>{target}</c>, <c>{platform}</c>, and <c>{ext}</c>. Throws <c>INVALID_CONFIG</c> for a template it refuses, when the config loads.
    /// </summary>
    public string SnapshotPathTemplate { get; private init; } = SnapshotPath.DefaultSnapshotPathTemplate;

    /// <summary>
    /// The config as written, the JSON object <see cref="Parse(string, string, Func{string, string?}?)"/> read. .NET-only: upstream's
    /// <c>computeConfigDigest</c> reads the declared <c>raw</c> config, and the port's resolved members hold defaults the file did not write.
    /// </summary>
    internal JsonElement RawConfig { get; private init; }

    public Secrets Secrets { get; private set; } = Secrets.Empty;

    /// <summary>The <c>credentials</c> entries by name, each with its password as the secret <c>&lt;name&gt;.password</c> (upstream's <c>ResolvedConfig.credentials</c>).</summary>
    public IReadOnlyDictionary<string, ResolvedCredential> Credentials { get; private set; } =
        ReadOnlyDictionary<string, ResolvedCredential>.Empty;

    private JsonElement? _rawCredentials;
    private JsonElement? _rawSecrets;
    private bool _projectSecrets;
    private static readonly IReadOnlyDictionary<string, string> _noSecretValues = new Dictionary<string, string>();
    private IReadOnlyDictionary<string, CredentialProvider> _credentialProviders = ReadOnlyDictionary<
        string,
        CredentialProvider
    >.Empty;
    private IReadOnlyDictionary<string, SecretProvider> _secretProviders = ReadOnlyDictionary<
        string,
        SecretProvider
    >.Empty;

    /// <summary>A <c>credentials</c> entry the code declares: the username (null reads <c>E2E_USER_&lt;NAME&gt;_USERNAME</c> alone) and the provider of its password.</summary>
    private sealed record CredentialProvider(string? Username, SecretProvider Password);

    /// <summary>
    /// Every secret the run holds: each credential's password, then the <c>secrets</c> entries, then each target's plain-string
    /// <c>app.basicAuth</c> password as the secret <c>&lt;target&gt;.basicAuth.password</c> (upstream's <c>allSecrets</c>). Redaction reads it.
    /// A plain password too short to redact, or a name another secret holds, is <c>INVALID_CONFIG</c>; the message names the target,
    /// never the value (upstream's <c>registerBasicAuthPasswords</c>).
    /// </summary>
    internal IReadOnlyList<Secret> AllSecrets
    {
        get
        {
            List<Secret> all =
            [
                .. Credentials.Values.Select(credential => credential.Password),
                .. Secrets.Names.Select(Secrets.Get),
            ];
            RegisterBasicAuthPasswords(all);
            return all;
        }
    }

    /// <summary>The plain-string basic-auth passwords of the config's targets, with the target naming each one's secret (upstream's <c>basicAuthPasswords</c>).</summary>
    private List<(string Target, string Password)> BasicAuthPasswords() =>
        [
            .. Targets
                .Where(target => target.App.BasicAuth?.Password is string)
                .Select(target => (target.Name, (string)target.App.BasicAuth!.Password)),
        ];

    /// <summary>
    /// Adds each plain-string password to <paramref name="all"/> as a static <c>password</c> secret named
    /// <c>&lt;target&gt;.basicAuth.password</c>. One too short to redact, or a name another secret holds, is
    /// <c>INVALID_CONFIG</c>; the message names the target, never the value (upstream's <c>registerBasicAuthPasswords</c>).
    /// </summary>
    private void RegisterBasicAuthPasswords(List<Secret> all)
    {
        var taken = new HashSet<string>(all.Select(secret => secret.Name), StringComparer.Ordinal);
        foreach (var (target, password) in BasicAuthPasswords())
        {
            var name = TargetApps.BasicAuthSecretName(target);
            if (!ConfigSecrets.IsSecretValue(password))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "target \""
                        + target
                        + "\" app.basicAuth.password "
                        + ConfigSecrets.SecretValueProblem(password)
                        + "; or use secrets.get(name)"
                );
            }

            if (!taken.Add(name))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "target \""
                        + target
                        + "\" app.basicAuth.password is redacted as \""
                        + name
                        + "\", which another secret is named; rename that secret"
                );
            }

            all.Add(Secret.Create(name, password, "password"));
        }
    }

    /// <summary>
    /// A copy of the config whose replay cache is <paramref name="store"/> (upstream's <c>cache.store</c>), over the file store at
    /// <c>Cache.Directory</c>. .NET-only: the config file cannot name a store, so code sets it. Like upstream, a store ends the
    /// <c>E2E_CACHE_DIR</c> override (a store has no directory), and CI does not turn an unset mode into <see cref="CacheMode.ReadOnly"/>:
    /// the store states its own trust.
    /// </summary>
    public E2EConfig WithCacheStore(IStepCache store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var copy = (E2EConfig)MemberwiseClone();
        copy.Cache = ResolveCacheConfig(_rawCache, ProjectRoot, Ci, _environment, store, _cli);
        return copy;
    }

    /// <summary>
    /// A copy of the config whose <see cref="Agent"/> runs on <paramref name="model"/>, and judges with <paramref name="judge"/> (the model
    /// when null), in place of the entry's <c>model</c> and <c>judge</c> ids. Upstream's <c>agents.default.model</c> takes an AI SDK instance;
    /// here the config file holds only ids, so code sets the instance, as it sets <see cref="WithCacheStore"/> (.NET-only).
    /// </summary>
    public E2EConfig WithModel(IAgentModel model, IAgentModel? judge = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        var copy = (E2EConfig)MemberwiseClone();
        var agents = new Dictionary<string, AgentConfig>(Agents, StringComparer.Ordinal)
        {
            [AgentNames[0]] = Agent.WithModelInstances(model, judge),
        };
        copy.Agents = new ReadOnlyDictionary<string, AgentConfig>(agents);
        return copy;
    }

    /// <summary>
    /// A copy of the config whose agent <paramref name="agent"/> (the run's agent when null) has <paramref name="tools"/> beside the project
    /// tools its entry declares, a tool of the same name replacing the declared one (upstream's <c>agents.default.tools</c> holds
    /// <c>defineTool(...)</c> calls, one of which can look at the screen through <c>getToolContext</c>). .NET-only: the config file holds
    /// command tools, which cannot read the screen, so code adds the tools that can, as it sets <see cref="WithExecutor"/>.
    /// </summary>
    public E2EConfig WithTools(IReadOnlyDictionary<string, AgentTool> tools, string? agent = null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        var name = agent ?? AgentNames[0];
        if (!Agents.TryGetValue(name, out var entry))
        {
            throw Invalid("agent \"" + name + "\" is not in the config; agents: " + string.Join(", ", Agents.Keys));
        }

        var merged = new Dictionary<string, AgentTool>(
            entry.Tools ?? ReadOnlyDictionary<string, AgentTool>.Empty,
            StringComparer.Ordinal
        );
        foreach (var tool in tools)
        {
            merged[tool.Key] = tool.Value;
        }

        var withTools = entry.WithTools(merged);
        ResolvedAgent.From(name, withTools.CreateOptions());
        var copy = (E2EConfig)MemberwiseClone();
        copy.Agents = new ReadOnlyDictionary<string, AgentConfig>(
            new Dictionary<string, AgentConfig>(Agents, StringComparer.Ordinal) { [name] = withTools }
        );
        return copy;
    }

    /// <summary>
    /// A copy of the config whose agent <paramref name="agent"/> (the run's agent when null) also offers the tools <paramref name="factories"/>
    /// build from the config's services (upstream's <c>agents.default.tools</c> entries of the form <c>({ services }) =&gt; defineTool(...)</c>), a
    /// factory replacing a declared tool of its name. .NET-only as a method: the config file cannot hold a function. Each factory is called with
    /// the services once they start, before any session opens; see <see cref="AgentToolFactory"/>.
    /// </summary>
    public E2EConfig WithToolFactories(IReadOnlyDictionary<string, AgentToolFactory> factories, string? agent = null)
    {
        ArgumentNullException.ThrowIfNull(factories);
        var name = agent ?? AgentNames[0];
        if (!Agents.TryGetValue(name, out var entry))
        {
            throw Invalid("agent \"" + name + "\" is not in the config; agents: " + string.Join(", ", Agents.Keys));
        }

        var merged = new Dictionary<string, AgentToolFactory>(
            entry.ToolFactories ?? ReadOnlyDictionary<string, AgentToolFactory>.Empty,
            StringComparer.Ordinal
        );
        foreach (var factory in factories)
        {
            merged[factory.Key] = factory.Value;
        }

        // A factory replaces a declared tool of its name, as a later `tools` entry would.
        var declared = entry.Tools is null
            ? null
            : entry
                .Tools.Where(tool => !merged.ContainsKey(tool.Key))
                .ToDictionary(tool => tool.Key, tool => tool.Value, StringComparer.Ordinal);
        var withFactories = entry.WithToolFactories(merged);
        if (declared is not null)
        {
            withFactories = withFactories.WithTools(declared);
        }

        ResolvedAgent.From(name, withFactories.CreateOptions());
        var copy = (E2EConfig)MemberwiseClone();
        copy.Agents = new ReadOnlyDictionary<string, AgentConfig>(
            new Dictionary<string, AgentConfig>(Agents, StringComparer.Ordinal) { [name] = withFactories }
        );
        return copy;
    }

    /// <summary>
    /// A copy of the config whose agent <paramref name="agent"/> (the run's agent when null) runs <paramref name="executor"/>, in place of the
    /// built-in agent (upstream's <c>agents.default.executor</c>, such as <c>decisionExecutor(...)</c>). .NET-only: the config file cannot hold an
    /// executor (it is code, so <c>agents.*.executor</c> is refused there), so code sets it, as it sets <see cref="WithModel"/>. Throws
    /// <c>INVALID_CONFIG</c> for an executor with no name, or for an entry that sets <c>system</c> or <c>tools</c> beside it, as
    /// <see cref="AgentOptions.Executor"/> does.
    /// </summary>
    public E2EConfig WithExecutor(IStepExecutor executor, string? agent = null)
    {
        ArgumentNullException.ThrowIfNull(executor);
        var name = agent ?? AgentNames[0];
        if (!Agents.TryGetValue(name, out var entry))
        {
            throw Invalid("agent \"" + name + "\" is not in the config; agents: " + string.Join(", ", Agents.Keys));
        }

        var withExecutor = entry.WithExecutor(executor);
        ResolvedAgent.From(name, withExecutor.CreateOptions());
        var copy = (E2EConfig)MemberwiseClone();
        copy.Agents = new ReadOnlyDictionary<string, AgentConfig>(
            new Dictionary<string, AgentConfig>(Agents, StringComparer.Ordinal) { [name] = withExecutor }
        );
        return copy;
    }

    /// <summary>
    /// A copy of the config with the <c>secrets</c> entry <paramref name="name"/> computed by <paramref name="provider"/> on every fill, in place
    /// of a value baked at load (upstream's <c>secrets: { name: () =&gt; string | Promise&lt;string&gt; }</c>, <c>SecretConfig</c>). .NET-only: the
    /// config file cannot hold a function, so code sets it, as it sets <see cref="WithCacheStore"/>. It replaces a file entry of the same name.
    /// <c>E2E_SECRET_&lt;NAME&gt;</c> still wins, as it does over a file value, and then the secret is that static value. The provider's value
    /// must be a string of at least six code points when it is asked for: a shorter one fails the fill.
    /// </summary>
    public E2EConfig WithSecretProvider(string name, SecretProvider provider)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(provider);
        return WithProviders(
            _credentialProviders,
            new Dictionary<string, SecretProvider>(_secretProviders, StringComparer.Ordinal) { [name] = provider }
        );
    }

    /// <summary>
    /// A copy of the config with the <c>credentials</c> entry <paramref name="name"/> whose password <paramref name="password"/> computes on
    /// every fill (upstream's <c>credentials: { name: { username, password: () =&gt; string | Promise&lt;string&gt; } }</c>,
    /// <c>CredentialConfig</c>; only the password may be a provider). .NET-only: the config file cannot hold a function. It replaces a file entry
    /// of the same name. <c>E2E_USER_&lt;NAME&gt;_USERNAME</c> and <c>E2E_USER_&lt;NAME&gt;_PASSWORD</c> still win. A null
    /// <paramref name="username"/> leaves it to <c>E2E_USER_&lt;NAME&gt;_USERNAME</c>.
    /// </summary>
    public E2EConfig WithCredential(string name, string? username, SecretProvider password)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(password);
        return WithProviders(
            new Dictionary<string, CredentialProvider>(_credentialProviders, StringComparer.Ordinal)
            {
                [name] = new CredentialProvider(username, password),
            },
            _secretProviders
        );
    }

    /// <summary>
    /// The services the run starts (upstream's <c>E2EConfig.services</c>, <c>run-types.ts</c>), each defined with
    /// <see cref="Define.DefineService{TValue}"/>. Independent services start in parallel before the tests, each waiting only for the
    /// services in its <c>needs</c>, and stop after them in reverse, before the services they need. One instance is shared by every test.
    /// </summary>
    public IReadOnlyDictionary<string, Service> Services =>
        new ReadOnlyDictionary<string, Service>(
            _services.ToDictionary(entry => entry.Name, entry => entry.Service, StringComparer.Ordinal)
        );

    internal IReadOnlyList<(string Name, Service Service)> ServiceEntries => _services;

    private IReadOnlyList<(string Name, Service Service)> _services = [];

    /// <summary>
    /// A copy of the config that also starts <paramref name="service"/> as <paramref name="name"/> (upstream's <c>services: { name: service }</c>).
    /// .NET-only: the config file cannot hold a service, which is code, so code sets it, as it sets <see cref="WithCacheStore"/>. A name
    /// that is already set keeps its place in the key order and takes the new service. A null service starts nothing, like an
    /// <c>undefined</c> entry upstream.
    /// </summary>
    public E2EConfig WithService(string name, Service? service)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var copy = (E2EConfig)MemberwiseClone();
        var entries = _services.Where(entry => !string.Equals(entry.Name, name, StringComparison.Ordinal)).ToList();
        var index = _services.ToList().FindIndex(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
        if (service is not null)
        {
            entries.Insert(index < 0 ? entries.Count : index, (name, service));
        }

        copy._services = entries;
        return copy;
    }

    /// <summary>
    /// A copy of the config whose target <c>name</c> runs the engine handle, in place of the target of the same name (which keeps its app, trace, and
    /// video) or after the others when none has it (upstream's <c>engine</c> of a target, <c>defineEngine(...)</c>).
    /// .NET-only: the config file cannot hold an engine, so code puts one in a target. The runner, <c>E2EFixture</c>,
    /// explore, mcp, and doctor run a handle target as it is. The target's platform is the
    /// handle's, which every engine declares.
    /// </summary>
    public E2EConfig WithTarget(string name, EngineHandle engine)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(engine);
        var existing = Targets.FirstOrDefault(target => string.Equals(target.Name, name, StringComparison.Ordinal));
        return WithTarget(
            new TargetConfig
            {
                Name = name,
                Platform = engine.Platform,
                App = existing?.App ?? new AppConfig(),
                AppIdentity = existing?.AppIdentity,
                Environment = existing?.Environment ?? "test",
                Trace = existing?.Trace ?? new(RecordingMode.RetainOnFailure, RecordingSource.Default),
                Video = existing?.Video ?? new(RecordingMode.Off, RecordingSource.Default),
                FailOnAppError = existing?.FailOnAppError ?? FailOnAppError,
                Needs = existing?.Needs ?? [],
                EngineHandle = engine,
            }
        );
    }

    /// <summary>
    /// A copy of the config whose target <c>name</c> runs the v2 engine <paramref name="engine"/>, in place of the target of the same
    /// name (which keeps its app, trace, and video) or after the others when none has it (upstream's <c>engine</c> of a target, the
    /// <c>defineEngine(...)</c> result). .NET-only: the config file cannot hold an engine, so code puts one in a target.
    /// </summary>
    public E2EConfig WithTarget<TWorkerData>(string name, Engine<TWorkerData> engine)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(engine);
        var existing = Targets.FirstOrDefault(target => string.Equals(target.Name, name, StringComparison.Ordinal));
        return WithTarget(
            new TargetConfig
            {
                Name = name,
                Platform = engine.Platform,
                App = existing?.App ?? new AppConfig(),
                AppIdentity = existing?.AppIdentity,
                Environment = existing?.Environment ?? "test",
                Trace = existing?.Trace ?? new(RecordingMode.RetainOnFailure, RecordingSource.Default),
                Video = existing?.Video ?? new(RecordingMode.Off, RecordingSource.Default),
                FailOnAppError = existing?.FailOnAppError ?? FailOnAppError,
                Needs = existing?.Needs ?? [],
                Engine = engine,
            }
        );
    }

    /// <summary>A copy of the config with <paramref name="target"/> in place of the target of the same name, or after the others when none has it.</summary>
    internal E2EConfig WithTarget(TargetConfig target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var copy = (E2EConfig)MemberwiseClone();
        var targets = Targets.ToList();
        var at = targets.FindIndex(existing => string.Equals(existing.Name, target.Name, StringComparison.Ordinal));
        if (at >= 0)
        {
            targets[at] = target;
        }
        else
        {
            targets.Add(target);
        }

        copy.Targets = targets;
        return copy;
    }

    private E2EConfig WithProviders(
        IReadOnlyDictionary<string, CredentialProvider> credentialProviders,
        IReadOnlyDictionary<string, SecretProvider> secretProviders
    )
    {
        var copy = (E2EConfig)MemberwiseClone();
        copy._credentialProviders = credentialProviders;
        copy._secretProviders = secretProviders;
        copy.Credentials = ReadCredentials(_rawCredentials, _environment, credentialProviders);
        copy.Secrets = ReadSecrets(
            _rawSecrets,
            _projectSecrets ? WithProjectSecrets(_rawSecrets, _environment, secretProviders) : _noSecretValues,
            copy.Credentials,
            secretProviders
        );
        return copy;
    }

    /// <summary>
    /// A copy of the config whose artifacts go to <paramref name="store"/> as well (upstream's <c>artifacts.store</c>). .NET-only: the config
    /// file cannot name a store, so code sets it.
    /// </summary>
    public E2EConfig WithArtifactStore(IArtifactStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var copy = (E2EConfig)MemberwiseClone();
        copy.ArtifactStore = store;
        return copy;
    }

    /// <summary>
    /// A copy of the config that also runs a reporter built in code (upstream's reporter object in <c>reporters</c>, <c>customReporters</c>). A live
    /// reporter is code, which the config file cannot hold: the ones the file names by type come first, then these, in call order. Throws
    /// <c>INVALID_CONFIG</c> for a reporter with no name.
    /// </summary>
    public E2EConfig WithReporter(Reporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        if (string.IsNullOrEmpty(reporter.Name))
        {
            throw Invalid("a reporter passed to WithReporter must have a non-empty Name");
        }

        var copy = (E2EConfig)MemberwiseClone();
        copy.CustomReporters = [.. CustomReporters, reporter];
        return copy;
    }

    /// <summary>Reads and validates a config file. Throws <see cref="ConfigurationException"/> with <c>INVALID_CONFIG</c>.</summary>
    public static E2EConfig Load(string path, Func<string, string?>? environment = null) =>
        Load(path, environment, null);

    /// <summary>Upstream's <c>resolveConfig(raw, { cli })</c> for a file: the flags that replace config keys applied (<c>e2e cache --cache-dir</c>).</summary>
    internal static E2EConfig Load(string path, Func<string, string?>? environment, CliOverrides? cli)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        string json;
        try
        {
            json = File.ReadAllText(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException("INVALID_CONFIG", "Cannot read " + full + ": " + ex.Message, ex);
        }

        return ResolveProjectConfig(json, Path.GetDirectoryName(full)!, full, environment, cli);
    }

    /// <summary>Validates config JSON. <paramref name="projectRoot"/> anchors relative paths.</summary>
    public static E2EConfig Parse(string json, string projectRoot, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        return ResolveProjectConfig(json, Path.GetFullPath(projectRoot), null, environment, null);
    }

    /// <summary>
    /// Upstream's <c>resolveConfig(raw, { cli })</c>: the config with the flags that replace config keys applied. The port has no
    /// command line to read them from, so only code (the tests) passes them.
    /// </summary>
    internal static E2EConfig Parse(
        string json,
        string projectRoot,
        Func<string, string?>? environment,
        CliOverrides cli
    )
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        return ResolveProjectConfig(json, Path.GetFullPath(projectRoot), null, environment, cli);
    }

    /// <summary>The config with no file: upstream defaults, a <c>web</c> target with no URL, and no model.</summary>
    public static E2EConfig Default(string projectRoot, Func<string, string?>? environment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        return ResolveProjectConfig("{}", Path.GetFullPath(projectRoot), null, environment, null);
    }

    /// <summary>
    /// The nearest <see cref="FileName"/> in each start directory or one of its parents,
    /// tried in order, or null. A directory with a <c>.git</c> entry is the repository root: the search
    /// looks for the file there and goes no higher.
    /// </summary>
    public static string? Find(params string[] startDirectories)
    {
        ArgumentNullException.ThrowIfNull(startDirectories);
        foreach (var start in startDirectories)
        {
            if (string.IsNullOrWhiteSpace(start))
            {
                continue;
            }

            for (
                var directory = new DirectoryInfo(Path.GetFullPath(start));
                directory is not null;
                directory = directory.Parent
            )
            {
                var candidate = Path.Combine(directory.FullName, FileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                if (Path.Exists(Path.Combine(directory.FullName, ".git")))
                {
                    break;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The failure when no config is found from <paramref name="cwd"/> upward (upstream's <c>missingConfigError</c> in
    /// <c>config/load.ts</c>). It names a lookalike file, or a config one or two directories down, when there is one.
    /// <paramref name="nestedHint"/> words what to do with a nested one for a caller that takes no <c>--config</c>.
    /// </summary>
    internal static ConfigurationException MissingConfigError(
        string cwd,
        string alternative = "pass --config <path>",
        Func<string, string>? nestedHint = null
    )
    {
        var root = Path.GetFullPath(cwd);
        var searched = "no " + FileName + " found in " + root + " or its parent directories";
        if (ConfigLookalikes.FirstOrDefault(name => File.Exists(Path.Combine(root, name))) is { } lookalike)
        {
            return new ConfigurationException(
                "CONFIG_NOT_FOUND",
                searched
                    + "; found "
                    + lookalike
                    + ", but only "
                    + FileName
                    + " is loaded: "
                    + (
                        lookalike.EndsWith(".json", StringComparison.Ordinal)
                            ? "rename it to " + FileName
                            : "replace it with " + FileName + " holding { \"targets\": [...] }"
                    )
            );
        }

        if (FindChildConfig(root) is { } nested)
        {
            var windows = OperatingSystem.IsWindows();
            var how = nestedHint?.Invoke(nested)
                ?? "run from "
                    + Shell.ShellArgument(nested[..nested.LastIndexOf('/')], windows)
                    + ", or pass --config "
                    + Shell.ShellArgument(nested, windows);
            return new ConfigurationException("CONFIG_NOT_FOUND", searched + "; found " + nested + ": " + how);
        }

        return new ConfigurationException(
            "CONFIG_NOT_FOUND",
            searched + "; run e2e init to create one, or " + alternative
        );
    }

    /// <summary>
    /// The first config in a child of <paramref name="root"/>, else in a child of <c>apps</c> or <c>packages</c>, as a
    /// <c>/</c>-separated relative path. Upstream's <c>findChildConfig</c>.
    /// </summary>
    private static string? FindChildConfig(string root)
    {
        static string[] ChildDirectories(string directory)
        {
            try
            {
                return
                [
                    .. Directory
                        .EnumerateDirectories(directory)
                        .Select(path => Path.GetFileName(path))
                        .Where(name =>
                            !name.StartsWith('.') && !SkippedChildDirectories.Contains(name, StringComparer.Ordinal)
                        )
                        .Order(StringComparer.Ordinal),
                ];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }

        var children = ChildDirectories(root);
        foreach (var child in children)
        {
            if (File.Exists(Path.Combine(root, child, FileName)))
            {
                return child + "/" + FileName;
            }
        }

        foreach (var parent in children.Where(name => MonorepoParents.Contains(name, StringComparer.Ordinal)))
        {
            foreach (var child in ChildDirectories(Path.Combine(root, parent)))
            {
                if (File.Exists(Path.Combine(root, parent, child, FileName)))
                {
                    return parent + "/" + child + "/" + FileName;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The failure for an explicit config path with no file behind it (upstream's <c>explicitConfigNotFound</c> in <c>config/load.ts</c>).
    /// A relative path names the <paramref name="cwd"/> it resolved against, which may not be the one the caller meant.
    /// </summary>
    internal static ConfigurationException ExplicitConfigNotFound(string cwd, string explicitPath, string absolute)
    {
        if (Path.IsPathRooted(explicitPath))
        {
            return new ConfigurationException("CONFIG_NOT_FOUND", "config file not found: " + absolute);
        }

        var baseDirectory = Path.GetFullPath(cwd);
        return new ConfigurationException(
            "CONFIG_NOT_FOUND",
            "config file not found: "
                + absolute
                + " ("
                + explicitPath
                + " resolved against the working directory "
                + baseDirectory
                + "); pass an absolute path, or a path relative to that directory"
        );
    }

    /// <summary>
    /// Loads the nearest <see cref="FileName"/> above the test assembly directory, then
    /// above the working directory. Without one, returns <see cref="Default"/> for the working directory.
    /// </summary>
    public static E2EConfig Discover(Func<string, string?>? environment = null)
    {
        var path = Find(AppContext.BaseDirectory, Directory.GetCurrentDirectory());
        return path is null ? Default(Directory.GetCurrentDirectory(), environment) : Load(path, environment);
    }

    /// <summary>True when <c>CI</c> is set to anything but empty, <c>0</c>, or <c>false</c>.</summary>
    public static bool IsCi(Func<string, string?>? environment = null)
    {
        var value = (environment ?? Environment.GetEnvironmentVariable)("CI")?.Trim();
        return !string.IsNullOrEmpty(value)
            && value != "0"
            && !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a flag variable's value is <c>1</c> or <c>true</c>.</summary>
    private static bool IsFlagOn(string? value) =>
        value?.Trim() is { } trimmed && (trimmed == "1" || trimmed.Equals("true", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Upstream's <c>resolveProjectConfig</c>: applies the project's secret overrides (<see cref="WithProjectSecrets"/>), then calls
    /// <see cref="ResolveConfig"/>.
    /// </summary>
    private static E2EConfig ResolveProjectConfig(
        string json,
        string projectRoot,
        string? configPath,
        Func<string, string?>? environment,
        CliOverrides? cli
    )
    {
        environment ??= Environment.GetEnvironmentVariable;
        using var document = ParseDocument(json, configPath);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(ConfigNotAnObject);
        }

        var secrets = WithProjectSecrets(
            Property(root, "secrets"),
            environment,
            ReadOnlyDictionary<string, SecretProvider>.Empty
        );
        return ResolveConfig(root, projectRoot, configPath, environment, cli, secrets, projectSecrets: true);
    }

    private const string ConfigNotAnObject =
        "the config must be a JSON object, e.g. { \"targets\": [{ \"platform\": \"web\", \"app\": { \"url\": \"http://localhost:3000\" } }] }";

    private static JsonDocument ParseDocument(string json, string? configPath)
    {
        try
        {
            return JsonDocument.Parse(
                json,
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }
            );
        }
        catch (JsonException ex)
        {
            throw Invalid((configPath ?? "config") + " is not valid JSON: " + ex.Message);
        }
    }

    /// <summary>
    /// Upstream's <c>withProjectSecrets</c>: the values <c>E2E_SECRET_&lt;NAME&gt;</c> selects over the file entries, including over a provider
    /// (the port keeps the raw JSON, so the selection is a map of values by name, not a rewritten config).
    /// </summary>
    private static Dictionary<string, string> WithProjectSecrets(
        JsonElement? raw,
        Func<string, string?> environment,
        IReadOnlyDictionary<string, SecretProvider> providers
    )
    {
        var (_, fileNames) = ObjectEntries(raw);
        var selected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in fileNames.Concat(providers.Keys))
        {
            if (environment(Secrets.EnvironmentVariable(name)) is { } value)
            {
                selected[name] = value;
            }
        }

        return selected;
    }

    /// <summary>
    /// Upstream's <c>resolveAvailableSecrets</c>: every secret the config holds, with the project's overrides applied, without validating the
    /// rest of the config (publisher jobs redact each available value).
    /// </summary>
    internal static IReadOnlyList<Secret> ResolveAvailableSecrets(
        string json,
        Func<string, string?>? environment = null
    )
    {
        environment ??= Environment.GetEnvironmentVariable;
        using var document = ParseDocument(json, null);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(ConfigNotAnObject);
        }

        var credentials = ReadCredentials(
            Property(root, "credentials"),
            environment,
            ReadOnlyDictionary<string, CredentialProvider>.Empty
        );
        var secrets = ReadSecrets(
            Property(root, "secrets"),
            WithProjectSecrets(
                Property(root, "secrets"),
                environment,
                ReadOnlyDictionary<string, SecretProvider>.Empty
            ),
            credentials,
            ReadOnlyDictionary<string, SecretProvider>.Empty
        );
        var targets = ReadTargets(
            Property(root, "targets"),
            Environment.CurrentDirectory,
            ReadRun(root, RecordingKind.Trace, environment, null),
            ReadRun(root, RecordingKind.Video, environment, null),
            ReadFailOnAppError(Property(root, "failOnAppError"))
        );
        return new E2EConfig
        {
            Credentials = credentials,
            Secrets = secrets,
            Targets = targets,
        }.AllSecrets;
    }

    /// <summary>
    /// Upstream's <c>resolveConfig</c>: validates the common configuration with the secret values <paramref name="secretValues"/> its caller
    /// selected. A project's caller selects them with <see cref="WithProjectSecrets"/>; launch's passes none, so no
    /// <c>E2E_SECRET_&lt;NAME&gt;</c> variable reaches the config.
    /// </summary>
    internal static E2EConfig ResolveConfig(
        JsonElement root,
        string projectRoot,
        string? configPath,
        Func<string, string?>? environment,
        CliOverrides? cli,
        IReadOnlyDictionary<string, string> secretValues,
        bool projectSecrets = false
    )
    {
        cli ??= new CliOverrides();
        environment ??= Environment.GetEnvironmentVariable;
        {
            CheckKeys(root, "config", TopLevelKeys, UnsupportedTopLevelKeys, MovedKeys, RemovedTopLevelKeys);
            var ci = IsCi(environment);
            var trace = ReadRun(root, RecordingKind.Trace, environment, cli.Trace);
            var video = ReadRun(root, RecordingKind.Video, environment, cli.Video);
            var failOnAppError = ReadFailOnAppError(Property(root, "failOnAppError"));
            var credentials = ReadCredentials(
                Property(root, "credentials"),
                environment,
                ReadOnlyDictionary<string, CredentialProvider>.Empty
            );
            // Read before the flag is consulted, so a broken value fails with or without it.
            var configIgnoreSnapshots = ReadIgnoreSnapshots(Property(root, "ignoreSnapshots"));
            var cache = ResolveCacheConfig(Property(root, "cache"), projectRoot, ci, environment, null, cli);
            ReadArtifacts(Property(root, "artifacts"));
            // The port's `--agent` is one name in E2E_AGENT; flags passed by code win over it.
            var selected = cli.Agents ?? (environment("E2E_AGENT")?.Trim() is { Length: > 0 } run ? [run] : null);
            var agents = ResolveAgents(Property(root, "agents"), selected, projectRoot);
            var expect = ResolveExpectConfig(root);
            // CLI overrides obey the same bounds as the config keys they replace, and the config value is still checked (upstream's `timerMs(cli.x, '--x') ?? configX`).
            var configActionTimeout = Milliseconds(root, "actionTimeout", E2EDefaults.ActionTimeout);
            var actionTimeout = Command.PositiveMsFlag(cli.ActionTimeout, "--action-timeout") ?? configActionTimeout;
            var assertionTimeout = Command.PositiveMsFlag(cli.AssertionTimeout, "--assertion-timeout")
                ?? expect.Timeout;
            return new E2EConfig
            {
                ConfigPath = configPath,
                ProjectRoot = projectRoot,
                Ci = ci,
                SelectedTarget = environment("E2E_TARGET")?.Trim() is { Length: > 0 } target ? target : null,
                Targets = ReadTargets(Property(root, "targets"), projectRoot, trace, video, failOnAppError),
                Timeout = Milliseconds(root, "timeout", E2EDefaults.TestTimeout),
                LaunchTimeout = Milliseconds(root, "launchTimeout", E2EDefaults.LaunchTimeout),
                ActionTimeout = actionTimeout,
                AssertionTimeout = assertionTimeout,
                ToPass = expect.ToPass,
                PollIntervals = expect.PollIntervals,
                ToHaveScreenshot = expect.ToHaveScreenshot,
                CleanupTimeout = Milliseconds(root, "cleanupTimeout", E2EDefaults.CleanupTimeout),
                FailOnSkippedFailure = ReadFailOnSkippedFailure(Property(root, "failOnSkippedFailure")),
                FailOnAppError = failOnAppError,
                IgnoreSnapshots =
                    cli.IgnoreSnapshots || environment("E2E_IGNORE_SNAPSHOTS")?.Trim() == "1" || configIgnoreSnapshots,
                MaxDuration = Command.PositiveMs(Property(root, "maxDuration"), "maxDuration"),
                Retries =
                    Property(root, "retries") is { } retries ? Integer(retries, "retries", 0, 10)
                    : ci ? 1
                    : 0,
                Agents = agents.Agents,
                AgentNames = agents.AgentNames,
                TestAssembly = OptionalString(root, "testAssembly", "testAssembly") is { } testAssembly
                    ? Path.GetFullPath(testAssembly, projectRoot)
                    : null,
                Cache = cache,
                Reporters = ReadReporters(Property(root, "reporters")),
                _rawOutput = Property(root, "output")?.Clone(),
                SnapshotPathTemplate = SnapshotPath.ResolveSnapshotPathTemplate(Property(root, "snapshotPathTemplate")),
                RawConfig = root.Clone(),
                Secrets = ReadSecrets(
                    Property(root, "secrets"),
                    secretValues,
                    credentials,
                    ReadOnlyDictionary<string, SecretProvider>.Empty
                ),
                Credentials = credentials,
                _rawCredentials = Property(root, "credentials")?.Clone(),
                _rawSecrets = Property(root, "secrets")?.Clone(),
                _rawCache = Property(root, "cache")?.Clone(),
                _environment = environment,
                _cli = cli,
                _projectSecrets = projectSecrets,
            };
        }
    }

    // Upstream's resolveReporters: `reporters` is an array. An entry is a type name, or { type, options }. The shape is checked at load; the type is resolved when the run ends (see ReporterEntry).
    private static List<ReporterEntry> ReadReporters(JsonElement? raw)
    {
        var entries = new List<ReporterEntry>();
        if (raw is null)
        {
            return entries;
        }

        if (raw.Value.ValueKind != JsonValueKind.Array)
        {
            throw Invalid(
                "reporters must be an array of reporter type names and { \"type\": ..., \"options\": ... } objects"
            );
        }

        var index = 0;
        foreach (var entry in raw.Value.EnumerateArray())
        {
            var at = "reporters[" + index++.ToString(CultureInfo.InvariantCulture) + "]";
            string? name;
            JsonElement? options = null;
            if (entry.ValueKind == JsonValueKind.String)
            {
                name = entry.GetString();
            }
            else if (entry.ValueKind == JsonValueKind.Object)
            {
                CheckKeys(entry, at, ReporterKeys, [], null);
                name = Property(entry, "type") is { ValueKind: JsonValueKind.String } type ? type.GetString() : null;
                if (Property(entry, "options") is { } rawOptions)
                {
                    options =
                        rawOptions.ValueKind == JsonValueKind.Object
                            ? rawOptions.Clone()
                            : throw Invalid(at + ".options must be an object");
                }
            }
            else
            {
                throw Invalid(at + " must be a reporter type name or an object with a string \"type\"");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw Invalid(at + " must be a reporter type name or an object with a string \"type\"");
            }

            entries.Add(new ReporterEntry(name.Trim(), options));
        }

        return entries;
    }

    private static List<TargetConfig> ReadTargets(
        JsonElement? raw,
        string projectRoot,
        RunRecording trace,
        RunRecording video,
        bool failOnAppError
    )
    {
        if (raw is null)
        {
            return
            [
                new TargetConfig
                {
                    Name = "web",
                    Platform = "web",
                    App = new AppConfig(),
                    Environment = "test",
                    Trace = trace.For(null),
                    Video = video.For(null),
                    FailOnAppError = failOnAppError,
                },
            ];
        }

        if (raw.Value.ValueKind != JsonValueKind.Array || raw.Value.GetArrayLength() == 0)
        {
            const string example =
                "\"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \"http://localhost:3000\" } }]";
            throw Invalid(
                raw.Value.ValueKind == JsonValueKind.Object
                    ? "targets must be a non-empty array, not an object; put each target in a list with name, e.g. "
                        + example
                    : "targets must be a non-empty array, e.g. " + example
            );
        }

        var targets = new List<TargetConfig>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var defaulted = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var target in raw.Value.EnumerateArray())
        {
            targets.Add(ReadTarget(target, index++, projectRoot, trace, video, failOnAppError, seen, defaulted));
        }

        return targets;
    }

    // Upstream's REMOVED_TARGET_KEYS (`command`, `readyUrl`) and their SERVICES_INSTEAD hint.
    private static void CheckRemovedTargetKeys(JsonElement target)
    {
        foreach (
            var (key, hint) in new[]
            {
                ("command", ""),
                ("readyUrl", "; Define.Server polls its own URL at its ReadyPath"),
            }
        )
        {
            if (Property(target, key) is null)
            {
                continue;
            }

            var platform = Text(Property(target, "platform")) ?? "web";
            var name = Text(Property(target, "name")) ?? platform;
            // Only a web target's app takes `service`.
            var use =
                platform == "web"
                    ? "name it in app.service, or add it to the target's needs"
                    : "add it to the target's needs";
            throw Invalid(
                "target \""
                    + name
                    + "\" sets "
                    + key
                    + ", which targets no longer accept. Serve it from a Define.Server service with AutoStart = false and the host and port your app uses, set in code with E2EConfig.WithService. Then "
                    + use
                    + hint
            );
        }

        static string? Text(JsonElement? value) =>
            value is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
    }

    private static TargetConfig ReadTarget(
        JsonElement target,
        int index,
        string projectRoot,
        RunRecording trace,
        RunRecording video,
        bool failOnAppError,
        HashSet<string> seen,
        HashSet<string> defaulted
    )
    {
        var at = "targets[" + index.ToString(CultureInfo.InvariantCulture) + "]";
        if (target.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(at + " must be an object");
        }

        CheckRemovedTargetKeys(target);
        CheckKeys(target, at, TargetKeys, UnsupportedTargetKeys, null);
        var platform = OptionalString(target, "platform", at + ".platform") ?? "web";
        if (!Platforms.Contains(platform, StringComparer.Ordinal))
        {
            throw Invalid(
                at
                    + ".platform \""
                    + platform
                    + "\" is not supported; the .NET port drives \"web\", \"ios\", \"android\", \"windows\", \"macos\", and \"electron\""
            );
        }

        var declaredName = OptionalString(target, "name", at + ".name");
        var name = declaredName ?? platform;
        if (!ValidName(name))
        {
            throw Invalid(
                at + ".name must use ASCII letters, numbers, \"_\", \"-\", and \".\", and cannot be only dots"
            );
        }

        if (!seen.Add(name))
        {
            var hint =
                declaredName is null || defaulted.Contains(name)
                    ? "; a target without a name is named after its platform, so name one of them"
                    : "";
            throw Invalid("duplicate target name \"" + name + "\"" + hint);
        }

        if (declaredName is null)
        {
            defaulted.Add(name);
        }

        // `appIdentity` and `environment` belong on the target, not the app's declaration (upstream's resolveTargetIdentity).
        string? appIdentity = null;
        if (Property(target, "appIdentity") is { } rawIdentity)
        {
            var text = rawIdentity.ValueKind == JsonValueKind.String ? rawIdentity.GetString() : null;
            if (text is null || text.Trim().Length == 0)
            {
                throw Invalid("target \"" + name + "\" appIdentity must be a non-empty string");
            }

            appIdentity = text;
        }

        var environment = ReadEnvironment(Property(target, "environment"), "target \"" + name + "\" environment");

        var ownTrace = ReadMode(Property(target, "trace"), at + ".trace", RecordingKind.Trace);
        var ownVideo = ReadMode(Property(target, "video"), at + ".video", RecordingKind.Video);
        var ownFailOnAppError = ReadOptionalBoolean(Property(target, "failOnAppError"), at + ".failOnAppError");
        var app = new AppConfig();
        if (Property(target, "app") is { } rawApp)
        {
            if (rawApp.ValueKind != JsonValueKind.Object)
            {
                throw Invalid(at + ".app must be an object");
            }

            foreach (
                var (movedKey, targetKey) in new[]
                {
                    ("identity", "appIdentity"),
                    ("appIdentity", "appIdentity"),
                    ("environment", "environment"),
                }
            )
            {
                if (Property(rawApp, movedKey) is { })
                {
                    throw Invalid(
                        "target \""
                            + name
                            + "\" app."
                            + movedKey
                            + " belongs on the target: targets: [{ \""
                            + targetKey
                            + "\": ... }]"
                    );
                }
            }

            foreach (var removedKey in new[] { "command", "readyUrl" })
            {
                if (Property(rawApp, removedKey) is { })
                {
                    // Upstream's removed app keys suggest autoStart: false, so the server starts only for the targets that use it.
                    const string service =
                        "a Define.Server service with AutoStart = false, set in code with E2EConfig.WithService";
                    // Without a Port the server takes a free one, which the app under test would not open.
                    var instead =
                        platform != "web"
                            ? "start the app's server yourself, or serve it from "
                                + service
                                + ", with the host and port from app.readyUrl, and add it to the target's needs"
                        : removedKey == "readyUrl"
                            ? "use its path as the ReadyPath of "
                                + service
                                + ", with the host and port from app.readyUrl. If the tests do not start the app's server, remove app.readyUrl"
                        : "start the app yourself and point app.url at it, or serve it from "
                            + service
                            + ", with the host and port from app.url, and name it in app.service in place of app.url. If app.url has a path, keep app.url, use its path as ReadyPath, and add the service to the target's needs";
                    throw Invalid("target \"" + name + "\" app." + removedKey + " was removed: " + instead);
                }
            }

            // A pinned-app target (a device or a desktop app) names its app by bundle id and build path, a web target by URL.
            var pinned = platform != "web";
            CheckKeys(
                rawApp,
                at + ".app",
                !pinned ? AppKeys
                    : platform is "windows" or "macos" or "electron" ? WindowsAppKeys
                    : MobileAppKeys,
                UnsupportedAppKeys,
                null,
                namedAs: "target \"" + name + "\" app"
            );
            var where = "target \"" + name + "\" app";
            var (launchList, launchValues) = LaunchArgumentsJson.Read(
                where + ".launchArguments",
                Property(rawApp, "launchArguments")
            );
            app = new AppConfig
            {
                Url = OptionalString(rawApp, "url", at + ".app.url") is { } url
                    ? Urls.NormalizeBaseUrl(url).Href
                    : null,
                Service = OptionalString(rawApp, "service", at + ".app.service"),
                BasicAuth = ReadBasicAuth(rawApp, at, name),
                BundleId = OptionalString(rawApp, "bundleId", at + ".app.bundleId"),
                AppPath = OptionalString(rawApp, "appPath", at + ".app.appPath"),
                LinkBase = OptionalString(rawApp, "linkBase", at + ".app.linkBase"),
                LaunchArguments = launchList,
                LaunchArgumentValues = launchValues,
                Permissions = ReadPermissions(Property(rawApp, "permissions"), where + ".permissions"),
                AllPermissions =
                    Property(rawApp, "permissions") is { ValueKind: JsonValueKind.String } all
                    && all.GetString() == "all",
            };

            // Resolved once here so a bad URL or basicAuth fails at load, as upstream's resolveConfig does.
            TargetApps.ResolveTargetApp(name, app, environment: environment ?? "test");
        }

        return new TargetConfig
        {
            Name = name,
            Platform = platform,
            App = app,
            AppIdentity = appIdentity,
            Environment = environment ?? "test",
            Trace = trace.For(ownTrace),
            Video = video.For(ownVideo),
            FailOnAppError = ownFailOnAppError ?? failOnAppError,
            Needs = ReadNeeds(Property(target, "needs"), at + ".needs"),
        };
    }

    // Reads a target's `needs`: an object of the service names the target uses (upstream's resolveNeeds). The names are checked against the services once both are known.
    private static IReadOnlyList<string> ReadNeeds(JsonElement? raw, string at)
    {
        if (raw is null)
        {
            return [];
        }

        if (raw.Value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(at + " must be an object of services, like needs: { email }, got " + raw.Value.GetRawText());
        }

        // Upstream's resolveNeeds takes the object's keys only; the values are ignored.
        var needs = new List<string>();
        foreach (var key in raw.Value.EnumerateObject())
        {
            if (!needs.Contains(key.Name))
            {
                needs.Add(key.Name);
            }
        }

        return needs;
    }

    // The run's trace or video mode before any target speaks: the environment variable, the config root, and the default under both.
    // A failed attempt keeps its trace by default. The video is off.
    private static RunRecording ReadRun(
        JsonElement root,
        RecordingKind kind,
        Func<string, string?> environment,
        RecordingMode? cli
    )
    {
        var key = kind == RecordingKind.Trace ? "trace" : "video";
        var variable = "E2E_" + key.ToUpperInvariant();
        RecordingMode? flag = null;
        if (environment(variable) is { } text && !string.IsNullOrWhiteSpace(text))
        {
            flag = ReadMode(JsonSerializer.SerializeToElement(text.Trim()), variable, kind);
        }

        flag = cli ?? flag;
        return new RunRecording(
            flag,
            ReadMode(Property(root, key), key, kind),
            kind == RecordingKind.Trace ? RecordingMode.RetainOnFailure : RecordingMode.Off
        );
    }

    // Checks one trace or video value: a mode, or null when the key is unset.
    private static RecordingMode? ReadMode(JsonElement? raw, string where, RecordingKind kind)
    {
        if (raw is not { } value)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (RecordingModes.TryParse(text, out var mode))
        {
            return mode;
        }

        if (kind == RecordingKind.Trace)
        {
            var block = value.ValueKind == JsonValueKind.Object;
            var record = block
                ? (
                    value.TryGetProperty("record", out var inner) && inner.ValueKind == JsonValueKind.String
                        ? inner.GetString()
                        : null
                )
                : text;
            if (RecordingModes.TryLegacyTraceSpelling(record, block, out var was, out var meant))
            {
                var spelled = where.StartsWith("E2E_", StringComparison.Ordinal)
                    ? where + "=" + RecordingModes.Name(meant)
                    : "trace: '" + RecordingModes.Name(meant) + "'";
                throw Invalid(
                    where + " " + was + " is the old spelling of " + spelled + "; the modes are " + RecordingModes.List
                );
            }
        }

        throw Invalid(where + " must be one of " + RecordingModes.List + ", got " + value.GetRawText());
    }

    /// <summary>
    /// Upstream's <c>resolveAgents</c>: every named entry, and <c>default</c> even when the config names none. The run's agents are
    /// <c>default</c> alone unless <c>--agent</c> named others; an unknown name is a config error before anything starts.
    /// </summary>
    private static (ReadOnlyDictionary<string, AgentConfig> Agents, IReadOnlyList<string> AgentNames) ResolveAgents(
        JsonElement? raw,
        IReadOnlyList<string>? selected,
        string projectRoot
    )
    {
        var agents = new Dictionary<string, AgentConfig>(StringComparer.Ordinal);
        if (raw is not null)
        {
            if (raw.Value.ValueKind != JsonValueKind.Object)
            {
                var extra = raw.Value.ValueKind == JsonValueKind.Array ? ", not an array" : "";
                throw Invalid(
                    "agents must be an object of agents by name"
                        + extra
                        + ": agents: { \"default\": { \"model\": ... } }"
                );
            }

            foreach (var property in raw.Value.EnumerateObject())
            {
                if (!ValidName(property.Name))
                {
                    throw Invalid(
                        "agent name \""
                            + property.Name
                            + "\" must use ASCII letters, numbers, \"_\", \"-\", and \".\", and cannot be only dots"
                    );
                }

                var label = "agents." + property.Name;
                var value = property.Value;
                if (value.ValueKind != JsonValueKind.Object)
                {
                    throw Invalid(label + " must be an object");
                }

                CheckKeys(value, label, AgentKeys, UnsupportedAgentKeys, null, RemovedAgentKeys);
                var context = AnyString(value, "context", label + ".context");
                var maxContextBytes = Property(value, "maxContextBytes") is { } contextBytes
                    ? Integer(
                        contextBytes,
                        label + ".maxContextBytes",
                        ResolvedAgent.MinContextBytes,
                        ResolvedAgent.MaxContextBytesLimit
                    )
                    : E2EDefaults.MaxContextBytes;
                var maxInputTokens = Property(value, "maxInputTokens") is { } tokens
                    ? Integer(tokens, label + ".maxInputTokens", 1, ResolvedAgent.MaxInputTokensLimit)
                    : E2EDefaults.MaxInputTokens;
                ResolvedAgent.CheckContext(context, label, maxContextBytes, maxInputTokens);
                var provider = OptionalString(value, "provider", label + ".provider") ?? AgentConfig.DefaultProvider;
                if (!AgentConfig.Providers.Contains(provider, StringComparer.Ordinal))
                {
                    throw Invalid(
                        label
                            + ".provider must be one of "
                            + string.Join(", ", AgentConfig.Providers.Select(name => "\"" + name + "\""))
                    );
                }

                var baseUrl = OptionalString(value, "baseUrl", label + ".baseUrl");
                var apiKeyEnv = OptionalString(value, "apiKeyEnv", label + ".apiKeyEnv");
                if (AgentConfig.IsSubscription(provider) && (baseUrl is not null || apiKeyEnv is not null))
                {
                    throw Invalid(
                        label
                            + ": the "
                            + provider
                            + " subscription reads its stored login, so baseUrl and apiKeyEnv do not apply"
                    );
                }

                if (provider == "openai-compatible" && baseUrl is null)
                {
                    throw Invalid(label + ".baseUrl is required for provider \"openai-compatible\"");
                }

                var executorName = OptionalString(value, "executor", label + ".executor");
                if (executorName is not null && !ExecutorPresets.Names.Contains(executorName, StringComparer.Ordinal))
                {
                    throw Invalid(
                        label
                            + ".executor must be one of "
                            + string.Join(", ", ExecutorPresets.Names.Select(name => "\"" + name + "\""))
                            + ": the config file names a coding agent, and any other executor is code, so set AgentOptions.Executor, or call E2EConfig.WithExecutor"
                    );
                }

                if (executorName is not null)
                {
                    // The coding agent brings its own prompt and tools, so the built-in agent's are refused beside it, as ResolvedAgent does.
                    foreach (var (key, brings) in new[] { ("system", "prompt"), ("tools", "tools") })
                    {
                        if (Property(value, key) is { ValueKind: not JsonValueKind.Null })
                        {
                            throw Invalid(
                                label
                                    + "."
                                    + key
                                    + " is an option of the built-in agent, and "
                                    + label
                                    + ".executor replaces it: a custom executor brings its own "
                                    + brings
                                    + "; drop "
                                    + key
                                    + " or drop executor"
                            );
                        }
                    }
                }

                agents[property.Name] = new AgentConfig
                {
                    ExecutorPreset = executorName,
                    Model = OptionalString(value, "model", label + ".model"),
                    Judge = OptionalString(value, "judge", label + ".judge"),
                    Provider = provider,
                    System = AnyString(value, "system", label + ".system"),
                    Context = context,
                    BaseUrl = baseUrl,
                    ApiKeyEnv = apiKeyEnv,
                    MaxSteps = Property(value, "maxSteps") is { } steps
                        ? Integer(steps, label + ".maxSteps", 1, ResolvedAgent.MaxBudget)
                        : null,
                    MaxModelCalls = Property(value, "maxModelCalls") is { } calls
                        ? Integer(calls, label + ".maxModelCalls", 1, ResolvedAgent.MaxBudget)
                        : null,
                    JudgmentTimeout = Command.PositiveMs(Property(value, "judgmentTimeout"), label + ".judgmentTimeout")
                        ?? E2EDefaults.JudgmentTimeout,
                    MaxObservationBytes = Property(value, "maxObservationBytes") is { } bytes
                        ? Integer(
                            bytes,
                            label + ".maxObservationBytes",
                            ResolvedAgent.MinObservationBytes,
                            ResolvedAgent.MaxObservationBytesLimit
                        )
                        : E2EDefaults.MaxObservationBytes,
                    MaxInputTokens = maxInputTokens,
                    MaxContextBytes = maxContextBytes,
                    ProviderOptions = ReadProviderOptions(Property(value, "providerOptions"), label),
                    Tools = Property(value, "tools") is { ValueKind: not JsonValueKind.Null } tools
                        ? CommandTool.Read(tools, label + ".tools", projectRoot)
                        : null,
                };
            }
        }

        agents.TryAdd("default", new AgentConfig());
        // `--agent a --agent a` is one agent, not two results per test.
        IReadOnlyList<string> agentNames =
            selected is null || selected.Count == 0 ? ["default"] : [.. selected.Distinct(StringComparer.Ordinal)];
        foreach (var name in agentNames)
        {
            if (!agents.ContainsKey(name))
            {
                throw Invalid(
                    "unknown agent \""
                        + name
                        + "\"; configured: "
                        + string.Join(", ", agents.Keys)
                        + Suggestions.DidYouMean(name, [.. agents.Keys])
                );
            }
        }

        return (new ReadOnlyDictionary<string, AgentConfig>(agents), agentNames);
    }

    private static ReadOnlyDictionary<string, JsonElement>? ReadProviderOptions(JsonElement? raw, string label)
    {
        if (raw is null)
        {
            return null;
        }

        if (raw.Value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(label + ".providerOptions must be an object of provider options by provider");
        }

        var options = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var provider in raw.Value.EnumerateObject())
        {
            if (provider.Value.ValueKind != JsonValueKind.Object)
            {
                throw Invalid(label + ".providerOptions." + provider.Name + " must be an object of provider options");
            }

            options[provider.Name] = provider.Value.Clone();
        }

        return new ReadOnlyDictionary<string, JsonElement>(options);
    }

    // The directories under the output a run clears or owns, which nothing else may live in (upstream's OUTPUT_OWNED_DIRS).
    private static readonly string[] OutputOwnedDirs = ["results", "sessions", "videos"];

    /// <summary>
    /// The output directory for a run, <paramref name="flag"/> (<c>--output</c>) over the config's <c>output</c>. Upstream's <c>resolveOutput</c>
    /// run on this config's cache.
    /// </summary>
    internal string ResolveOutput(string? flag) => ResolveOutput(_rawOutput, flag, ProjectRoot, Cache);

    // Upstream's resolveOutput: the results directory, `--output` over the config's `output`, from the project root. A run clears
    // `<output>/results` and writes over its reports, so the directory must be one it can own: a directory (or a path that does not exist
    // yet) inside the project root and not the root itself, not the cache directory or inside it, and not wrapping the cache in a directory
    // the run clears or owns. Every path is compared through the filesystem, with the symlinks of its nearest existing ancestor resolved and a
    // dangling one followed to where it points. Not ported: the check against the test globs (the port has no `tests` key).
    private static string ResolveOutput(JsonElement? configured, string? flag, string projectRoot, CacheConfig cache)
    {
        var where = flag is null ? "output" : "--output";
        string? value = flag;
        if (flag is null && configured is { } raw)
        {
            value = raw.ValueKind == JsonValueKind.String ? raw.GetString() : null;
            if (value is null)
            {
                throw Invalid(
                    where + " must be a non-empty path relative to the project root, got " + raw.GetRawText()
                );
            }
        }

        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw Invalid(
                where + " must be a non-empty path relative to the project root, got " + JsonSerializer.Serialize(value)
            );
        }

        var output = Path.GetFullPath(value ?? ".e2e", projectRoot);
        var named = value is null ? where + " \".e2e\" (the default)" : where + " " + JsonSerializer.Serialize(value);
        ConfigurationException Refuse(string reason) => Invalid(named + " " + reason);
        var realRoot = Paths.RealPathOfExisting(projectRoot);
        var real = Paths.RealPathOfExisting(output);
        var realCache = Paths.RealPathOfExisting(cache.Directory);
        if (real == realRoot)
        {
            throw Refuse(
                "is the project root; the run clears <output>/results, so name a directory of its own, such as '.e2e'"
            );
        }

        if (!IsWithin(real, realRoot))
        {
            throw Refuse("is outside the project root " + projectRoot + "; name a directory inside it");
        }

        var existing = NearestExisting(output);
        if (existing is not null && !Directory.Exists(existing))
        {
            throw Refuse(
                existing == output
                    ? "is a file; name a directory, which the run creates when it is missing"
                    : "is under the file "
                        + Path.GetRelativePath(realRoot, Paths.RealPathOfExisting(existing))
                        + "; name a directory, which the run creates when it is missing"
            );
        }

        var cacheName = Path.GetRelativePath(realRoot, realCache);
        if (IsWithin(real, realCache))
        {
            throw Refuse(
                "is the cache directory " + cacheName + " or inside it; keep results and the replay cache apart"
            );
        }

        foreach (var owned in OutputOwnedDirs)
        {
            if (IsWithin(realCache, Paths.RealPathOfExisting(Path.Combine(output, owned))))
            {
                throw Refuse(
                    "would hold "
                        + cache.DirectorySource
                        + " "
                        + cacheName
                        + " under "
                        + owned
                        + "/, which the run owns; move "
                        + cache.DirectorySource
                        + " or the output"
                );
            }
        }

        return output;
    }

    // Whether `inner` is `outer` or a path below it. A name that merely starts with `..` (`..reports`, `..cache`)
    // is an entry inside, not a way out.
    private static bool IsWithin(string inner, string outer) =>
        Path.GetRelativePath(outer, inner) == "." || Paths.IsStrictlyInside(outer, inner);

    // The nearest of `target` and its ancestors that exists, or null when none does.
    private static string? NearestExisting(string target)
    {
        for (var current = target; ; current = Path.GetDirectoryName(current)!)
        {
            // A dangling symlink does not exist, as upstream's existsSync follows links.
            if (
                Directory.Exists(current)
                || (File.Exists(current) && new FileInfo(current).ResolveLinkTarget(true)?.Exists != false)
            )
            {
                return current;
            }

            if (Path.GetDirectoryName(current) is null)
            {
                return null;
            }
        }
    }

    // Upstream's removedRecordingReplacement: what replaces the removed recording facts of `artifacts`, read together. The kinds list (bare or as
    // `kinds`, null when the config had none) and the `trace` block. A list holding `trace` beside `trace: { record: 'retries' }` meant retries
    // only, and a list without `trace` recorded none whatever the block said. Then the video option for a `video` kind, and the failure
    // screenshot a list without `screenshot` used to turn off.
    private static string RemovedRecordingReplacement(IReadOnlyList<string?>? kinds, JsonElement? trace)
    {
        var traced = kinds is null || kinds.Contains("trace");
        var mode = RecordingMode.On;
        if (traced && trace is { } value)
        {
            var block = value.ValueKind == JsonValueKind.Object;
            var record =
                block
                    ? (
                        value.TryGetProperty("record", out var inner) && inner.ValueKind == JsonValueKind.String
                            ? inner.GetString()
                            : null
                    )
                : value.ValueKind == JsonValueKind.String ? value.GetString()
                : null;
            if (RecordingModes.TryLegacyTraceSpelling(record, block, out _, out var meant))
            {
                mode = meant;
            }
        }

        var parts = new List<string>
        {
            "write trace: '"
                + (traced ? RecordingModes.Name(mode) : "off")
                + "' at the config root instead (the modes are "
                + RecordingModes.List
                + ")",
        };
        if (kinds?.Contains("video") == true)
        {
            parts.Add(VideoMoved);
        }

        if (kinds is not null && !kinds.Contains("screenshot"))
        {
            parts.Add("failure screenshots are always captured now");
        }

        return string.Join("; ", parts);
    }

    // Upstream's resolveArtifactStore, which reads the `artifacts` key, `{ store }`. The port's key holds no store (it is code: see
    // `WithArtifactStore`), so what is left is the refusal of what is recorded: the old kinds list (bare or as `kinds`) and the `trace` block
    // are refused with the `trace` mode they meant, and `video` with the option that replaced it.
    private static void ReadArtifacts(JsonElement? raw)
    {
        if (raw is not { } value)
        {
            return;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            throw Invalid("artifacts no longer lists kinds: " + RemovedRecordingReplacement(KindsOf(value), null));
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("artifacts must be an object");
        }

        var removed = new[] { "kinds", "trace" }.Where(key => value.TryGetProperty(key, out _)).ToList();
        if (removed.Count > 0)
        {
            var kinds = value.TryGetProperty("kinds", out var list) ? KindsOf(list) : null;
            var keys = string.Join(" and ", removed.Select(key => "artifacts." + key));
            throw Invalid(
                keys
                    + (removed.Count == 1 ? " was" : " were")
                    + " removed: "
                    + RemovedRecordingReplacement(kinds, Property(value, "trace"))
            );
        }

        foreach (var property in value.EnumerateObject())
        {
            if (property.Name == "video")
            {
                throw Invalid("artifacts.video was removed: " + VideoMoved);
            }
        }

        CheckKeys(value, "artifacts config", ArtifactsKeys, UnsupportedArtifactsKeys, null);
    }

    // The kinds a removed `artifacts` list names; a `kinds` value that is no list names none (upstream's `'kinds' in block ? []`).
    private static List<string?> KindsOf(JsonElement list) =>
        list.ValueKind == JsonValueKind.Array
            ?
            [
                .. list.EnumerateArray()
                    .Select(kind => kind.ValueKind == JsonValueKind.String ? kind.GetString() : null),
            ]
            : [];

    private static CacheConfig ResolveCacheConfig(
        JsonElement? raw,
        string projectRoot,
        bool ci,
        Func<string, string?> environment,
        IStepCache? store,
        CliOverrides cli
    )
    {
        // Upstream's resolveCacheDir: --cache-dir (the port's E2E_CACHE_DIR_OVERRIDE, or cli.CacheDir from code), else a non-blank E2E_CACHE_DIR, replaces cache.dir
        // and the default; the mode stays as configured. A store has no directory: the flag is refused beside it and the variable is ignored.
        var flag = cli.CacheDir
            ?? (environment("E2E_CACHE_DIR_OVERRIDE") is { Length: > 0 } overridden ? overridden : null);
        string? shared = null;
        var sharedSource = "E2E_CACHE_DIR";
        if (flag is not null)
        {
            if (string.IsNullOrWhiteSpace(flag))
            {
                throw Invalid("--cache-dir must be a non-empty path");
            }

            if (store is not null)
            {
                throw Invalid(
                    "--cache-dir names a file store directory, but cache.store replaces the file store; drop one"
                );
            }

            shared = flag;
            sharedSource = "--cache-dir";
        }
        else if (store is null && environment("E2E_CACHE_DIR") is { } variable && !string.IsNullOrWhiteSpace(variable))
        {
            shared = variable;
        }

        var sharedDirectory = shared is null ? null : Path.GetFullPath(Path.Combine(projectRoot, ExpandHome(shared)));
        var defaultDirectory = sharedDirectory ?? Path.Combine(projectRoot, ".e2e", "cache");

        // E2E_NO_CACHE is the port's --no-cache (upstream's `cli.cache = 'off'`, `noCache` of the run options): it turns the cache off whatever the config says, even a store.
        var noCache = cli.NoCache || IsFlagOn(environment("E2E_NO_CACHE"));
        if (raw is null)
        {
            RejectStrictWithoutCache(noCache ? CacheMode.Off : CacheMode.ReadWrite, false, cli, noCache);
            return new CacheConfig
            {
                Mode =
                    noCache ? CacheMode.Off
                    : ci && store is null ? CacheMode.ReadOnly
                    : CacheMode.ReadWrite,
                Directory = defaultDirectory,
                Strict = cli.CacheStrict,
                StrictSource = cli.CacheStrict ? new CacheStrictSource(false, true) : null,
                Store = store,
                DirectorySource = sharedDirectory is null ? "cache.dir" : sharedSource,
            };
        }

        if (raw.Value.ValueKind == JsonValueKind.String)
        {
            // The bare mode form (upstream's `cache: 'read-write'`): an explicit mode and nothing else.
            var bareMode = raw.Value.GetString() switch
            {
                "off" => CacheMode.Off,
                "read-only" => CacheMode.ReadOnly,
                "read-write" => CacheMode.ReadWrite,
                var given => throw Invalid(
                    $"cache mode must be 'off', 'read-only', or 'read-write', got {JsonSerializer.Serialize(given)}"
                ),
            };
            RejectStrictWithoutCache(noCache ? CacheMode.Off : bareMode, false, cli, noCache);
            return new CacheConfig
            {
                Mode = noCache ? CacheMode.Off : bareMode,
                Directory = defaultDirectory,
                Strict = cli.CacheStrict,
                StrictSource = cli.CacheStrict ? new CacheStrictSource(false, true) : null,
                Store = store,
                DirectorySource = sharedDirectory is null ? "cache.dir" : sharedSource,
            };
        }

        if (raw.Value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("cache must be 'off', 'read-only', or 'read-write', or an options object");
        }

        var value = raw.Value;
        CheckKeys(value, "cache config", CacheKeys, UnsupportedCacheKeys, null);
        CacheMode mode;
        if (Property(value, "mode") is { } rawMode)
        {
            mode = (rawMode.ValueKind == JsonValueKind.String ? rawMode.GetString() : null) switch
            {
                "off" => CacheMode.Off,
                "read-only" => CacheMode.ReadOnly,
                "read-write" => CacheMode.ReadWrite,
                _ => throw Invalid("cache.mode must be \"off\", \"read-only\", or \"read-write\""),
            };
        }
        else
        {
            // An unset mode is read-write locally. CI treats recordings as untrusted input and only reads them.
            mode = ci && store is null ? CacheMode.ReadOnly : CacheMode.ReadWrite;
        }

        var directory = defaultDirectory;
        if (Property(value, "dir") is { } rawDir)
        {
            var dir = rawDir.ValueKind == JsonValueKind.String ? rawDir.GetString() : null;
            if (string.IsNullOrWhiteSpace(dir))
            {
                throw Invalid("cache.dir must be a non-empty path");
            }

            directory = sharedDirectory ?? Path.GetFullPath(Path.Combine(projectRoot, dir));
        }

        var strict = false;
        if (Property(value, "strict") is { } rawStrict)
        {
            strict = rawStrict.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw Invalid("cache.strict must be a boolean"),
            };
        }

        RejectStrictWithoutCache(noCache ? CacheMode.Off : mode, strict, cli, noCache);
        return new CacheConfig
        {
            Mode = noCache ? CacheMode.Off : mode,
            Directory = directory,
            Strict = strict || cli.CacheStrict,
            StrictSource = strict || cli.CacheStrict ? new CacheStrictSource(strict, cli.CacheStrict) : null,
            Store = store,
            DirectorySource = sharedDirectory is null ? "cache.dir" : sharedSource,
        };
    }

    /// <summary>
    /// Upstream's check in <c>resolveCacheConfig</c>: strict promises a run that spends nothing on <c>act</c>, which a run with no cache cannot
    /// keep. <c>--no-cache</c> over a config's <c>strict</c> is the one-run override it always was.
    /// </summary>
    private static void RejectStrictWithoutCache(CacheMode mode, bool strict, CliOverrides cli, bool noCache)
    {
        if (mode != CacheMode.Off || !(cli.CacheStrict || (strict && !noCache)))
        {
            return;
        }

        throw Invalid(
            (cli.CacheStrict ? "--strict-cache" : "cache.strict")
                + " replays recordings, so it needs the replay cache: "
                + (noCache ? (cli.NoCache ? "drop --no-cache" : "unset E2E_NO_CACHE") : "cache mode is 'off'")
        );
    }

    /// <summary>The value with a leading <c>~</c> or <c>~/</c> read as the home directory, which no shell expands in an env file.</summary>
    internal static string ExpandHome(string value)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (value == "~")
        {
            return home;
        }

        return
            value.StartsWith("~/", StringComparison.Ordinal)
            || value.StartsWith("~" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? Path.Join(home, value[2..])
            : value;
    }

    /// <summary>
    /// The <c>credentials</c> entries, each with its password as the secret <c>&lt;name&gt;.password</c> (the credentials half of upstream's
    /// <c>resolveSecrets</c>). <c>E2E_USER_&lt;NAME&gt;_USERNAME</c> and <c>E2E_USER_&lt;NAME&gt;_PASSWORD</c> win over the config. A
    /// message never holds a username or a password.
    /// </summary>
    private static Dictionary<string, ResolvedCredential> ReadCredentials(
        JsonElement? raw,
        Func<string, string?> environment,
        IReadOnlyDictionary<string, CredentialProvider> providers
    )
    {
        var credentials = new Dictionary<string, ResolvedCredential>(StringComparer.Ordinal);
        if (raw is not null && raw.Value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("credentials must be an object of { username, password } by name");
        }

        var (entries, fileNames) = ObjectEntries(raw);
        List<string> names = [.. fileNames, .. providers.Keys.Where(name => !entries.ContainsKey(name))];
        CheckEnvNameCollisions("E2E_USER", "credentials", names);
        foreach (var name in names)
        {
            var prefix = ConfigSecrets.EnvName("E2E_USER", name);
            var provided = providers.GetValueOrDefault(name);
            string? username;
            string? password;
            if (provided is null)
            {
                var entry = entries[name];
                CheckCredentialShape(name, entry);
                username = environment(prefix + "_USERNAME") ?? Property(entry, "username")?.GetString();
                // An env override always wins: the operator rotating a credential must not need to know how it was configured.
                password = environment(prefix + "_PASSWORD")
                    ?? (
                        Property(entry, "password") is { ValueKind: JsonValueKind.String } text
                            ? text.GetString()
                            : null
                    );
            }
            else
            {
                username = environment(prefix + "_USERNAME") ?? provided.Username;
                password = environment(prefix + "_PASSWORD");
            }

            if (username is null)
            {
                throw Invalid("credential \"" + name + "\" has no username; set username or " + prefix + "_USERNAME");
            }

            var handle = ConfigSecrets.CredentialSecretName(name);
            if (provided is not null && password is null)
            {
                credentials[name] = new ResolvedCredential(
                    name,
                    username,
                    Secret.Create(handle, provided.Password, "password")
                );
                continue;
            }

            if (!ConfigSecrets.IsSecretValue(password))
            {
                throw Invalid("credential \"" + name + "\" password " + ConfigSecrets.SecretValueProblem(password));
            }

            credentials[name] = new ResolvedCredential(name, username, Secret.Create(handle, password!, "password"));
        }

        return credentials;
    }

    /// <summary>
    /// A credential entry is <c>{ username, password }</c>, with <c>username</c> a string when set (<c>E2E_USER_&lt;NAME&gt;_USERNAME</c> may
    /// supply it). Upstream's <c>checkCredentialShape</c>; a JSON config has no provider functions, so its messages leave that out.
    /// </summary>
    private static void CheckCredentialShape(string name, JsonElement credential)
    {
        if (credential.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(
                "credential \"" + name + "\" must be an object of { username, password }, got " + KindOf(credential)
            );
        }

        foreach (var property in credential.EnumerateObject())
        {
            if (!CredentialKeys.Contains(property.Name, StringComparer.Ordinal))
            {
                throw Invalid(
                    "unknown key \""
                        + property.Name
                        + "\" in credential \""
                        + name
                        + "\"; a credential has username and password"
                        + Suggestions.DidYouMean(property.Name, CredentialKeys)
                );
            }
        }

        if (Property(credential, "username") is { ValueKind: not JsonValueKind.String } username)
        {
            throw Invalid(
                "credential \""
                    + name
                    + "\" username must be a string, got "
                    + KindOf(username)
                    + "; only password may be a provider function"
            );
        }
    }

    /// <summary>
    /// The kind of a JSON value, never its content: a credential entry written as a bare string may be the password. Upstream's
    /// <c>describeValue</c> quotes the value here; a message that holds a secret is worse than one that names the kind.
    /// </summary>
    private static string KindOf(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => "a string",
            JsonValueKind.Number => "a number",
            JsonValueKind.True or JsonValueKind.False => "a boolean",
            JsonValueKind.Null => "null",
            JsonValueKind.Array => "an array",
            _ => "an object",
        };

    /// <summary>
    /// Two entries of one namespace whose names map to the same override variable (<c>api-key</c> and <c>api_key</c> both read
    /// <c>E2E_SECRET_API_KEY</c>) would both take one rotated value, so the config load refuses them, whether or not the variable is set.
    /// The message names the entries and the variable, never a value. Upstream's <c>checkEnvNameCollisions</c>.
    /// </summary>
    internal static void CheckEnvNameCollisions(string prefix, string namespaceName, IReadOnlyList<string> names)
    {
        var shared = names
            .GroupBy(name => ConfigSecrets.EnvName(prefix, name), StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (shared is null)
        {
            return;
        }

        var quoted = shared.Select(name => "\"" + name + "\"").ToArray();
        var variables =
            prefix == "E2E_USER"
                ? "the override variables " + shared.Key + "_USERNAME and " + shared.Key + "_PASSWORD"
                : "the override variable " + shared.Key;
        throw Invalid(
            namespaceName
                + " "
                + string.Join(", ", quoted[..^1])
                + " and "
                + quoted[^1]
                + " share "
                + variables
                + ", so one value set there would replace all of them; rename all but one"
        );
    }

    /// <summary>The properties of a JSON object by name and in file order. A name written twice stays in the list, so the variable collision check refuses it.</summary>
    private static (Dictionary<string, JsonElement> Entries, List<string> Names) ObjectEntries(JsonElement? raw)
    {
        Dictionary<string, JsonElement> entries = new(StringComparer.Ordinal);
        List<string> names = [];
        if (raw is { } value)
        {
            foreach (var property in value.EnumerateObject())
            {
                entries[property.Name] = property.Value;
                names.Add(property.Name);
            }
        }

        return (entries, names);
    }

    private static Secrets ReadSecrets(
        JsonElement? raw,
        IReadOnlyDictionary<string, string> secretValues,
        IReadOnlyDictionary<string, ResolvedCredential> credentials,
        IReadOnlyDictionary<string, SecretProvider> providers
    )
    {
        if (raw is not null && raw.Value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("secrets must be an object of secret values by name");
        }

        var (entries, fileNames) = ObjectEntries(raw);
        List<string> names = [.. fileNames, .. providers.Keys.Where(name => !entries.ContainsKey(name))];
        if (names.Count == 0)
        {
            return credentials.Count == 0
                ? Secrets.Empty
                : new Secrets(new Dictionary<string, Secret>(StringComparer.Ordinal), credentials);
        }

        var values = new Dictionary<string, Secret>(StringComparer.Ordinal);
        if (names.Any(name => name.Trim().Length == 0))
        {
            throw Invalid("secret names must be non-empty");
        }

        CheckEnvNameCollisions("E2E_SECRET", "secrets", names);
        foreach (var name in names)
        {
            if (credentials.Values.FirstOrDefault(credential => credential.Password.Name == name) is { } owner)
            {
                throw Invalid(
                    "secret \""
                        + name
                        + "\" has the name of credential \""
                        + owner.Name
                        + "\"'s password handle; rename the secret"
                );
            }

            var variable = Secrets.EnvironmentVariable(name);
            var provided = providers.GetValueOrDefault(name);
            string? entry = null;
            if (provided is null)
            {
                entry = entries[name].ValueKind switch
                {
                    JsonValueKind.String => entries[name].GetString(),
                    JsonValueKind.Null => null,
                    _ => throw Invalid(
                        "secret \"" + name + "\" must be a non-empty string, or null to read only " + variable
                    ),
                };
            }

            // The caller's selected value wins over the file entry, a provider included (see WithProjectSecrets).
            var value = secretValues.GetValueOrDefault(name) ?? entry;
            if (value is null && provided is not null)
            {
                values[name] = Secret.Create(name, provided, "generic-secret");
                continue;
            }

            if (value is null)
            {
                throw Invalid("secret \"" + name + "\" has no value; set " + variable);
            }

            if (!ConfigSecrets.IsSecretValue(value))
            {
                throw Invalid("secret \"" + name + "\" " + ConfigSecrets.SecretValueProblem(value));
            }

            values[name] = Secret.Create(name, value, "generic-secret");
        }

        return new Secrets(values, credentials);
    }

    private static void CheckKeys(
        JsonElement value,
        string label,
        string[] allowed,
        string[] unsupported,
        Dictionary<string, string>? moved,
        Dictionary<string, string>? removed = null,
        string? namedAs = null
    )
    {
        foreach (var property in value.EnumerateObject())
        {
            var key = property.Name;
            if (removed is not null && removed.TryGetValue(key, out var replacement))
            {
                throw Invalid((label == "config" ? key : label + "." + key) + " was removed: " + replacement);
            }

            if (allowed.Contains(key, StringComparer.Ordinal))
            {
                continue;
            }

            var where = label == "config" ? "config key" : label + " key";
            if (unsupported.Contains(key, StringComparer.Ordinal))
            {
                throw Invalid(
                    where
                        + " \""
                        + key
                        + "\" is not supported by the .NET port"
                        + (
                            key switch
                            {
                                "executor" =>
                                    ": an executor is code, so set AgentOptions.Executor, or call E2EConfig.WithExecutor",
                                "store" when label == "cache config" =>
                                    ": a store is code, so call E2EConfig.WithCacheStore",
                                "store" => ": a store is code, so call E2EConfig.WithArtifactStore",
                                _ => "",
                            }
                        )
                );
            }

            if (namedAs is not null && (moved is null || !moved.ContainsKey(key)))
            {
                // Upstream's unknownKeyMessage: the label, the key, the nearest known key or the list of keys.
                var nearest = Suggestions.DidYouMean(key, allowed);
                throw Invalid(
                    namedAs
                        + " has unknown key \""
                        + key
                        + "\""
                        + (nearest.Length == 0 ? "; expected one of " + string.Join(", ", allowed) : nearest)
                );
            }

            string hint;
            if (moved is not null && moved.TryGetValue(key, out var movedHint))
            {
                hint = "; " + movedHint;
            }
            else
            {
                hint = Suggestions.DidYouMean(key, allowed);
            }

            throw Invalid("unknown " + where + " \"" + key + "\"" + hint);
        }
    }

    private static JsonElement? Property(JsonElement value, string name)
    {
        return value.TryGetProperty(name, out var property) ? property : null;
    }

    private static bool ReadFailOnSkippedFailure(JsonElement? value)
    {
        return value is not { } raw ? false
            : raw.ValueKind is JsonValueKind.True or JsonValueKind.False ? raw.GetBoolean()
            : throw Invalid("failOnSkippedFailure must be a boolean");
    }

    private static bool ReadFailOnAppError(JsonElement? value) => ReadOptionalBoolean(value, "failOnAppError") ?? false;

    private static bool? ReadOptionalBoolean(JsonElement? value, string where) =>
        value is not { } raw ? null
        : raw.ValueKind is JsonValueKind.True or JsonValueKind.False ? raw.GetBoolean()
        : throw Invalid(where + " must be a boolean");

    private static bool ReadIgnoreSnapshots(JsonElement? value)
    {
        return value is not { } raw ? false
            : raw.ValueKind is JsonValueKind.True or JsonValueKind.False ? raw.GetBoolean()
            : throw Invalid("ignoreSnapshots must be a boolean");
    }

    private static string? OptionalString(JsonElement value, string name, string label)
    {
        if (Property(value, name) is not { } property)
        {
            return null;
        }

        var text = property.ValueKind == JsonValueKind.String ? property.GetString() : null;
        if (string.IsNullOrWhiteSpace(text))
        {
            throw Invalid(label + " must be a non-empty string");
        }

        return text;
    }

    // Checks environment: one of test, staging, production.
    private static string? ReadEnvironment(JsonElement? raw, string label)
    {
        if (raw is not { } value)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return text is not null && Environments.Contains(text, StringComparer.Ordinal)
            ? text
            : throw Invalid(
                label + " must be one of " + string.Join(", ", Environments) + ", got " + value.GetRawText()
            );
    }

    // Checks app.basicAuth: an object of { username, password } strings. The password's length and the app's origin are
    // TargetApps.CheckBasicAuth's, run by ResolveTargetApp below as the config resolves. The refusal names only the JSON
    // type of a non-object, never its value: it may be the credential itself.
    private static EngineBasicAuth? ReadBasicAuth(JsonElement rawApp, string at, string name)
    {
        if (Property(rawApp, "basicAuth") is not { } raw)
        {
            return null;
        }

        var label = "target \"" + name + "\" app.basicAuth";
        if (raw.ValueKind != JsonValueKind.Object)
        {
            var type = raw.ValueKind switch
            {
                JsonValueKind.String => "string",
                JsonValueKind.Number => "number",
                JsonValueKind.Null => "null",
                JsonValueKind.Array => "an array",
                JsonValueKind.True or JsonValueKind.False => "boolean",
                _ => "an object",
            };
            throw Invalid(label + " must be an object of { username, password }, got " + type);
        }

        CheckKeys(raw, at + ".app.basicAuth", ["username", "password"], [], null, namedAs: label);
        var username = OptionalString(raw, "username", at + ".app.basicAuth.username") ?? "";
        var password = OptionalString(raw, "password", at + ".app.basicAuth.password") ?? "";
        return new EngineBasicAuth(username, password);
    }

    // Checks app.permissions: 'all', or an object of permission name to grant, deny, or reset.
    private static ReadOnlyDictionary<string, AppPermissionState>? ReadPermissions(JsonElement? raw, string label)
    {
        if (raw is not { } value)
        {
            return null;
        }

        // 'all' is AppConfig.AllPermissions, not a map.
        if (value is { ValueKind: JsonValueKind.String } && value.GetString() == "all")
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(label + " must be 'all' or an object of permission name to grant, deny, or reset");
        }

        var permissions = new Dictionary<string, AppPermissionState>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            var state = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            permissions[property.Name] = state switch
            {
                "grant" => AppPermissionState.Grant,
                "deny" => AppPermissionState.Deny,
                "reset" => AppPermissionState.Reset,
                _ => throw Invalid(
                    label + "." + property.Name + " must be grant, deny, or reset, got " + property.Value.GetRawText()
                ),
            };
        }

        return new ReadOnlyDictionary<string, AppPermissionState>(permissions);
    }

    // A string that may be empty, as upstream system and context.
    private static string? AnyString(JsonElement value, string name, string label)
    {
        if (Property(value, name) is not { } property)
        {
            return null;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            throw Invalid(label + " must be a string");
        }

        return property.GetString();
    }

    /// <summary>
    /// Upstream's <c>resolveExpectConfig</c> (#2676): the matcher defaults, read from the <c>expect</c> group or their older
    /// top-level spellings (<c>assertionTimeout</c> and <c>toPass</c>), with a default set under both spellings refused. The
    /// group's <c>poll</c> is the default <c>Intervals</c> of <c>Expect.Poll</c>, and its <c>toHaveScreenshot</c> is the tolerance every
    /// screenshot call starts from (upstream's <c>resolveExpectConfig</c>, <c>config/expect-group.ts</c>).
    /// </summary>
    private static (
        TimeSpan Timeout,
        PassOptions ToPass,
        IReadOnlyList<TimeSpan> PollIntervals,
        ScreenshotDefaults ToHaveScreenshot
    ) ResolveExpectConfig(JsonElement root)
    {
        var group = Property(root, "expect");
        if (group is { } raw)
        {
            if (raw.ValueKind != JsonValueKind.Object)
            {
                throw Invalid("expect must be an object, got " + Command.DescribeValue(raw));
            }

            CheckKeys(raw, "expect", ExpectKeys, [], null, namedAs: "expect");
        }

        var timeout = group is { } grouped ? Property(grouped, "timeout") : null;
        var toPass = group is { } groupedToPass ? Property(groupedToPass, "toPass") : null;
        if (timeout is not null && Property(root, "assertionTimeout") is not null)
        {
            throw Invalid("assertionTimeout and expect.timeout are both set; keep expect.timeout");
        }

        if (toPass is not null && Property(root, "toPass") is not null)
        {
            throw Invalid("toPass and expect.toPass are both set; keep expect.toPass");
        }

        return (
            Command.PositiveMs(timeout, "expect.timeout")
                ?? Command.PositiveMs(Property(root, "assertionTimeout"), "assertionTimeout")
                ?? E2EDefaults.AssertionTimeout,
            toPass is not null ? ReadToPass(toPass, "expect.toPass") : ReadToPass(Property(root, "toPass")),
            ReadPollIntervals(group is { } pollGroup ? Property(pollGroup, "poll") : null),
            ScreenshotTolerance.Resolve(group is { } screenshots ? Property(screenshots, "toHaveScreenshot") : null)
        );
    }

    /// <summary>Upstream's <c>resolvePollIntervals</c>: <c>expect.poll</c> is an object with only <c>intervals</c>, a non-empty list of positive milliseconds.</summary>
    private static IReadOnlyList<TimeSpan> ReadPollIntervals(JsonElement? value)
    {
        if (value is not { } raw)
        {
            return ExpectRetry.DefaultIntervals;
        }

        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("expect.poll must be an object, got " + Command.DescribeValue(raw));
        }

        foreach (var member in raw.EnumerateObject())
        {
            if (member.Name is not "intervals")
            {
                throw Invalid(
                    "expect.poll has unknown key \""
                        + member.Name
                        + "\""
                        + Suggestions.DidYouMean(member.Name, ["intervals"])
                );
            }
        }

        return Property(raw, "intervals") is { } list
            ? CheckIntervals(list, "expect.poll.intervals")
            : ExpectRetry.DefaultIntervals;
    }

    /// <summary>Upstream's <c>checkIntervals</c>: a non-empty array of positive safe integers of milliseconds, read as pauses.</summary>
    private static IReadOnlyList<TimeSpan> CheckIntervals(JsonElement list, string label)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
        {
            throw Invalid(label + " must be a non-empty array of milliseconds");
        }

        var index = 0;
        var pauses = new List<TimeSpan>();
        foreach (var entry in list.EnumerateArray())
        {
            pauses.Add(
                Command.PositiveMs(entry, label + "[" + index++.ToString(CultureInfo.InvariantCulture) + "]")
                    ?? TimeSpan.Zero
            );
        }

        return pauses;
    }

    /// <summary>Upstream's <c>resolvePassOptions</c>: <c>timeout</c> 0 or a positive safe integer, <c>intervals</c> a non-empty list of them.</summary>
    private static PassOptions ReadToPass(JsonElement? value, string label = "toPass")
    {
        if (value is not { } raw)
        {
            return new PassOptions { Timeout = TimeSpan.Zero, Intervals = ExpectRetry.DefaultIntervals };
        }

        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(label + " must be an object, got " + Command.DescribeValue(raw));
        }

        foreach (var member in raw.EnumerateObject())
        {
            if (member.Name is not ("timeout" or "intervals"))
            {
                throw Invalid(
                    label
                        + " has unknown key \""
                        + member.Name
                        + "\""
                        + Suggestions.DidYouMean(member.Name, ["timeout", "intervals"])
                );
            }
        }

        var timeout =
            Property(raw, "timeout") is { ValueKind: JsonValueKind.Number } zero
            && zero.TryGetDouble(out var z)
            && z == 0
                ? TimeSpan.Zero
                : Command.PositiveMs(Property(raw, "timeout"), label + ".timeout");
        var intervals = Property(raw, "intervals") is { } list
            ? CheckIntervals(list, label + ".intervals")
            : ExpectRetry.DefaultIntervals;

        return new PassOptions { Timeout = timeout ?? TimeSpan.Zero, Intervals = intervals };
    }

    private static TimeSpan Milliseconds(JsonElement root, string name, TimeSpan fallback)
    {
        return Command.PositiveMs(Property(root, name), name) ?? fallback;
    }

    private static int Integer(JsonElement value, string label, int min, int max)
    {
        if (
            value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var number)
            || number < min
            || number > max
        )
        {
            throw Invalid(
                max == int.MaxValue
                    ? label + " must be a positive integer"
                    : label
                        + " must be an integer from "
                        + min.ToString(CultureInfo.InvariantCulture)
                        + " through "
                        + max.ToString(CultureInfo.InvariantCulture)
            );
        }

        return number;
    }

    internal static bool ValidName(string name)
    {
        return name.Length > 0
            && name.Any(ch => ch != '.')
            && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or '.');
    }

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", message);
}

/// <summary>One entry of <c>targets</c>. The port drives the <c>web</c>, <c>ios</c>, and <c>android</c> platforms.</summary>
public sealed class TargetConfig
{
    public required string Name { get; init; }

    public required string Platform { get; init; }

    public required AppConfig App { get; init; }

    /// <summary>
    /// Names the app under test (upstream's <c>appIdentity</c>): recordings and saved sessions are reused only for the same app. Unset, the
    /// engine names it: the URL's origin and path, <c>service:&lt;name&gt;</c>, or a bundle id or build path. Never share one across apps.
    /// </summary>
    public string? AppIdentity { get; init; }

    /// <summary>What the target is: <c>test</c>, <c>staging</c>, or <c>production</c> (upstream's <c>environment</c>). Defaults to <c>test</c>.</summary>
    public string Environment { get; init; } = "test";

    /// <summary>The names of <c>services</c> this target uses (upstream's <c>needs</c>): a service with <c>autoStart: false</c> starts only when a target lists its name here, and only this target sees its value.</summary>
    /// <remarks>The service <see cref="AppConfig.Service"/> names is needed too, and listed first (upstream's <c>resolveNeeds</c>).</remarks>
    public IReadOnlyList<string> Needs
    {
        get =>
            App.Service is { } served
                ? [served, .. field.Where(name => !string.Equals(name, served, StringComparison.Ordinal))]
                : field;
        init;
    } = [];

    /// <summary>This target with another app: the one with its service's URL.</summary>
    internal TargetConfig WithApp(AppConfig app) =>
        new()
        {
            Name = Name,
            Platform = Platform,
            App = app,
            AppIdentity = AppIdentity,
            Environment = Environment,
            Trace = Trace,
            Video = Video,
            FailOnAppError = FailOnAppError,
            Needs = Needs,
            EngineHandle = EngineHandle,
            Engine = Engine,
        };

    /// <summary>
    /// The engine handle this target runs (upstream's <c>engine</c> of a target, <c>defineEngine(...)</c>); null for a JSON
    /// target, whose engine its platform chooses. <see cref="E2EConfig.WithTarget(string, EngineHandle)"/> sets it. The runner
    /// and <c>E2EFixture</c> run it as it is. Explore, mcp, and doctor drive it as it is (doctor runs its
    /// <see cref="EngineHandle.Doctor"/>); <c>Launch.LaunchAsync</c> takes it as its first argument too.
    /// .NET-only name: <c>Engine</c> is also the namespace of the engine types.
    /// </summary>
    public EngineHandle? EngineHandle { get; init; }

    /// <summary>
    /// The v2 engine this target runs, when it was set in code with <c>E2EConfig.WithTarget(string, Engine{TWorkerData})</c>.
    /// Null for a JSON target, whose engine its platform chooses.
    /// </summary>
    public IEngineDefinition? Engine { get; init; }

    /// <summary>Which attempts write <c>trace.md</c>: <c>E2E_TRACE</c>, else this target's <c>trace</c>, else the config's, else <c>retain-on-failure</c>.</summary>
    public ResolvedRecording Trace { get; init; } = new(RecordingMode.RetainOnFailure, RecordingSource.Default);

    /// <summary>Which attempts record a video: <c>E2E_VIDEO</c>, else this target's <c>video</c>, else the config's, else <c>off</c>.</summary>
    public ResolvedRecording Video { get; init; } = new(RecordingMode.Off, RecordingSource.Default);

    /// <summary>
    /// Whether a test on this target fails when the app threw an error nothing caught (upstream's <c>failOnAppError</c> resolved): the target's
    /// own, else the config's, else false. A test's or group's own wins over it.
    /// </summary>
    public bool FailOnAppError { get; init; }
}

/// <summary>One kind's modes before any target speaks: the environment variable, the config root, and the default under both.</summary>
internal sealed record RunRecording(RecordingMode? Flag, RecordingMode? Config, RecordingMode Fallback)
{
    /// <summary>A target's effective mode and where it came from: the variable, else the target's own, else the config root's, else the default.</summary>
    public ResolvedRecording For(RecordingMode? own)
    {
        if (Flag is { } flag)
        {
            return new ResolvedRecording(flag, RecordingSource.Run);
        }

        if (own is { } target)
        {
            return new ResolvedRecording(target, RecordingSource.Target);
        }

        return Config is { } config
            ? new ResolvedRecording(config, RecordingSource.Run)
            : new ResolvedRecording(Fallback, RecordingSource.Default);
    }
}

public sealed class AppConfig
{
    /// <summary>
    /// Base URL for <c>App.OpenAsync</c>, normalized: a missing scheme becomes <c>https://</c>, or <c>http://</c> for a loopback host.
    /// Relative URLs resolve against it.
    /// </summary>
    public string? Url { get; init; }

    /// <summary>
    /// The name of a service whose value has a string <c>url</c>, such as a <c>Define.Server</c> (upstream's <c>app.service</c>): the app
    /// opens that URL, and the run starts the service first, even with <c>autoStart: false</c>. A web target declares exactly one of
    /// <see cref="Url"/> and this. The replay cache and saved sessions key on <c>service:&lt;name&gt;</c>, not on the URL, unless the
    /// target's <see cref="TargetConfig.AppIdentity"/> is set.
    /// </summary>
    public string? Service { get; init; }

    /// <summary>The service this app's <see cref="Url"/> came from, on an app the run resolved; <see cref="Service"/> is then null.</summary>
    internal string? ServedBy { get; init; }

    /// <summary>
    /// HTTP Basic credentials for <see cref="Url"/>'s origin (upstream's <c>app.basicAuth</c>): the browser answers a
    /// challenge from that origin with them, and no other. A plain-string password is registered as the secret
    /// <c>&lt;target&gt;.basicAuth.password</c> and redacted (at least 6 characters); a <c>Secrets.Get</c> handle is the only
    /// place one is accepted besides <c>secrets</c> itself. Needs a <see cref="Url"/> with an origin.
    /// </summary>
    public EngineBasicAuth? BasicAuth { get; init; }

    /// <summary>The bundle id (iOS) or package (Android) of an installed app a device target launches.</summary>
    public string? BundleId { get; init; }

    /// <summary>The build a device target installs, relative to the folder of <c>e2e.config.json</c>.</summary>
    public string? AppPath { get; init; }

    /// <summary>
    /// The base <c>Screen.NavigateAsync(path)</c> joins a path to on a device target (upstream's <c>app.linkBase</c>): an absolute URL such as
    /// <c>https://shop.example.com</c>, or a bare scheme such as <c>shopapp://</c>, with no query or fragment. The joined link opens in the pinned
    /// app; an absolute link opens as given. Needs an engine that opens links, such as the device engine.
    /// </summary>
    public string? LinkBase { get; init; }

    /// <summary>
    /// Arguments every fresh launch of the app takes, as a list of strings: process arguments on iOS, <c>am start</c> arguments on Android, the command
    /// line on Windows. Upstream's <c>app.launchArguments</c> takes this list or an object; the object is <see cref="LaunchArgumentValues"/>, and at most one is set.
    /// </summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>
    /// Arguments every fresh launch of the app takes, as an object of argument name (no leading dash, the engine adds it) to a string, number, boolean,
    /// or list of strings: <c>NSUserDefaults</c> arguments on iOS, <c>am start</c> extras of each value's type on Android. A null value leaves its entry out.
    /// The object form of upstream's <c>app.launchArguments</c>; .NET-only property, because C# has no union type.
    /// </summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    /// <summary>
    /// Permissions the app holds, by permission name (upstream's <c>app.permissions</c>). A device target sets each before every fresh
    /// launch and takes the names of <c>DevicePermission</c>. A web target takes <see cref="AppPermissionState.Grant"/> only, for the names its
    /// browser grants (Playwright's), and every page of the attempt holds the grant; headless Chromium refuses what is left out.
    /// </summary>
    public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }

    /// <summary>
    /// <c>app.permissions: 'all'</c> (upstream's string form of <c>app.permissions</c>): grant every permission the engine can grant, in place
    /// of <see cref="Permissions"/>. A web target grants each permission its browser takes; a device grants all of them in one agent-device
    /// <c>all</c> grant. Only an engine that grants <c>'all'</c> takes it; for any other the config is refused.
    /// </summary>
    public bool AllPermissions { get; init; }

    /// <summary>This app with another URL: the one of the service that serves it.</summary>
    internal AppConfig WithUrl(string? url) =>
        new()
        {
            Url = url,
            // A URL takes the service's place: the two are never both set.
            Service = url is null ? Service : null,
            ServedBy = url is null ? ServedBy : Service ?? ServedBy,
            BasicAuth = BasicAuth,
            BundleId = BundleId,
            AppPath = AppPath,
            LinkBase = LinkBase,
            LaunchArguments = LaunchArguments,
            LaunchArgumentValues = LaunchArgumentValues,
            Permissions = Permissions,
            AllPermissions = AllPermissions,
        };
}

/// <summary>What a permission is set to before a launch (upstream's <c>AppPermissionState</c>): held, refused, or not asked for yet, so the OS asks again.</summary>
public enum AppPermissionState
{
    /// <summary>The app holds the permission.</summary>
    Grant,

    /// <summary>The permission is refused.</summary>
    Deny,

    /// <summary>The permission is not asked for yet.</summary>
    Reset,
}

/// <summary>
/// One entry of <c>agents</c>. Upstream <c>model</c> and <c>judge</c> are AI SDK instances; here they are model ids
/// for <see cref="Provider"/>, which share <see cref="BaseUrl"/> and <see cref="ApiKeyEnv"/>.
/// Each entry starts from the defaults; none inherits another's values.
/// </summary>
public sealed class AgentConfig
{
    public const string DefaultProvider = "openai";

    /// <summary>
    /// The <c>provider</c> values: API keys (<c>openai</c>, <c>openai-responses</c>, <c>azure</c>, <c>anthropic</c>,
    /// <c>google</c>, <c>bedrock</c>, <c>xai</c>, <c>openrouter</c>, <c>gateway</c>, <c>openai-compatible</c>) and
    /// subscription logins (<c>chatgpt</c>, <c>copilot</c>, <c>grok</c>, <c>opencode-console</c>).
    /// </summary>
    public static IReadOnlyList<string> Providers { get; } =
    [
        "openai",
        "openai-responses",
        "azure",
        "anthropic",
        "google",
        "bedrock",
        "xai",
        "openrouter",
        "gateway",
        "openai-compatible",
        "chatgpt",
        "copilot",
        "grok",
        "opencode-console",
    ];

    public string? Model { get; init; }

    /// <summary>The model id that judges <c>assert</c>, <c>waitFor</c>, and <c>extract</c>. Unset, the judge is <see cref="Model"/>.</summary>
    public string? Judge { get; init; }

    /// <summary>Who serves <see cref="Model"/> and <see cref="Judge"/>. One of <see cref="Providers"/>; <c>openai</c> by default.</summary>
    public string Provider { get; init; } = DefaultProvider;

    /// <summary>Text appended to the act rules. Judges never see it.</summary>
    public string? System { get; init; }

    /// <summary>Project context told to every model call, at most <see cref="MaxContextBytes"/> UTF-8 bytes.</summary>
    public string? Context { get; init; }

    /// <summary>The API root. Unset, the provider's own; for <c>azure</c> it is built from <c>AZURE_RESOURCE_NAME</c>.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>The environment variable holding the key. Unset, the one the provider reads, such as <c>ANTHROPIC_API_KEY</c>.</summary>
    public string? ApiKeyEnv { get; init; }

    /// <summary>1 through 100. Null when the entry leaves it out: <see cref="E2EDefaults.MaxSteps"/> applies, and <c>Explore</c> sets its own.</summary>
    public int? MaxSteps { get; init; }

    /// <summary>1 through 100. Null when the entry leaves it out: <see cref="E2EDefaults.MaxModelCalls"/> applies, and <c>Explore</c> sets its own.</summary>
    public int? MaxModelCalls { get; init; }

    public TimeSpan JudgmentTimeout { get; init; } = E2EDefaults.JudgmentTimeout;

    /// <summary>1024 through 16777216. See <see cref="AgentOptions.MaxObservationBytes"/>.</summary>
    public int MaxObservationBytes { get; init; } = E2EDefaults.MaxObservationBytes;

    /// <summary>1 through 1000000. See <see cref="AgentOptions.MaxInputTokens"/>.</summary>
    public int MaxInputTokens { get; init; } = E2EDefaults.MaxInputTokens;

    /// <summary>1024 through 65536. See <see cref="AgentOptions.MaxContextBytes"/>.</summary>
    public int MaxContextBytes { get; init; } = E2EDefaults.MaxContextBytes;

    /// <summary>Provider options by provider. Each client adds the entry under its own key to its request body.</summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    /// <summary>The project tools <c>tools</c> declares, each a command (.NET-only: upstream's config holds <c>defineTool</c> calls, and a JSON file has no code). Null when the entry declares none.</summary>
    public IReadOnlyDictionary<string, AgentTool>? Tools
    {
        get => _tools;
        init => _tools = value;
    }

    private IAgentModel? _modelInstance;
    private IReadOnlyDictionary<string, AgentTool>? _tools;
    private IReadOnlyDictionary<string, AgentToolFactory>? _toolFactories;

    /// <summary>The tool factories <see cref="E2EConfig.WithToolFactories"/> gave, or null. The config file cannot hold one: a factory is code.</summary>
    public IReadOnlyDictionary<string, AgentToolFactory>? ToolFactories => _toolFactories;
    private IAgentModel? _judgeInstance;
    private IStepExecutor? _executor;
    private IStepExecutor? _presetExecutor;

    /// <summary>
    /// The coding agent the config file names as <c>executor</c>: <c>claude-code</c> or <c>codex</c> (upstream's <c>claudeCode()</c> and
    /// <c>codex()</c>, which <c>e2e init --gateway claude-code|codex</c> writes). .NET-only: a JSON file holds no code, so it names the preset
    /// and <c>E2E.Acp</c> builds it. Null for the built-in agent.
    /// </summary>
    public string? ExecutorPreset { get; init; }

    /// <summary>
    /// The executor <see cref="E2EConfig.WithExecutor"/> gave, else the preset <see cref="ExecutorPreset"/> names, or null for the built-in agent.
    /// Throws <c>INVALID_CONFIG</c> for a preset that is unknown or whose package is not referenced.
    /// </summary>
    public IStepExecutor? Executor =>
        _executor ?? (ExecutorPreset is null ? null : _presetExecutor ??= ExecutorPresets.Create(ExecutorPreset));

    /// <summary>
    /// Whether a model is configured, by id or by an instance, without creating it (upstream's <c>agent.model !== undefined</c>). .NET-only: the
    /// model is created from its id, which can throw for a provider that lacks its settings.
    /// </summary>
    internal bool HasModel => _modelInstance is not null || Model is not null;

    /// <summary>The model instance <see cref="E2EConfig.WithModel"/> gave, or null.</summary>
    internal IAgentModel? ModelInstance => _modelInstance;

    /// <summary>The judge instance <see cref="E2EConfig.WithModel"/> gave, or null.</summary>
    internal IAgentModel? JudgeInstance => _judgeInstance;

    /// <summary>
    /// Whether the judge is another model than the agent's, not another instance of the same one (upstream compares <c>modelLabel</c>). A model an instance gave is named by its <see cref="IAgentModel.Name"/>, one the
    /// config names by <see cref="Provider"/> and id.
    /// </summary>
    internal bool HasSeparateJudge
    {
        get
        {
            var judge = _judgeInstance?.Name ?? (Judge is null ? null : Provider + "/" + Judge);
            var model = _modelInstance?.Name ?? (Model is null ? null : Provider + "/" + Model);
            return judge is not null && (model is null || judge != model);
        }
    }

    /// <summary>The model for <see cref="Model"/>, or null when no model is set. A model instance <see cref="E2EConfig.WithModel"/> gave wins.</summary>
    public IAgentModel? CreateModel() => _modelInstance ?? Create(Model);

    /// <summary>The model for <see cref="Judge"/>, or null when no judge is set. A judge instance <see cref="E2EConfig.WithModel"/> gave wins.</summary>
    public IAgentModel? CreateJudge() => _judgeInstance ?? Create(Judge);

    /// <summary>
    /// This entry with its model and judge given as instances instead of provider and id: a program's model is code, so
    /// <c>launch()</c> takes it here, as <see cref="E2EConfig.WithModel"/> sets it on a config. <c>LaunchOptions.Agents</c> holds <see cref="AgentOptions"/>,
    /// not <see cref="AgentConfig"/>: call <c>CreateOptions()</c> on the result, or build the <see cref="AgentOptions"/> directly. .NET-only: upstream's
    /// <c>agents</c> entry takes a model instance or an id alike.
    /// </summary>
    public AgentConfig WithModel(IAgentModel model, IAgentModel? judge = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        return WithModelInstances(model, judge);
    }

    /// <summary>
    /// This entry with its executor given (<c>LaunchOptions.Agents</c> takes <see cref="AgentOptions"/>, so call <c>CreateOptions()</c> on the result): a program's executor is code, so <c>launch()</c> takes it here, as
    /// <see cref="E2EConfig.WithExecutor"/> sets it on a config. .NET-only, for the same reason.
    /// </summary>
    public AgentConfig WithExecutor(IStepExecutor executor)
    {
        var copy = (AgentConfig)MemberwiseClone();
        copy._executor = executor;
        return copy;
    }

    internal AgentConfig WithToolFactories(IReadOnlyDictionary<string, AgentToolFactory> factories)
    {
        var copy = (AgentConfig)MemberwiseClone();
        copy._toolFactories = factories;
        return copy;
    }

    internal AgentConfig WithTools(IReadOnlyDictionary<string, AgentTool> tools)
    {
        var copy = (AgentConfig)MemberwiseClone();
        copy._tools = tools;
        return copy;
    }

    internal AgentConfig WithModelInstances(IAgentModel model, IAgentModel? judge)
    {
        var copy = (AgentConfig)MemberwiseClone();
        copy._modelInstance = model;
        copy._judgeInstance = judge;
        return copy;
    }

    /// <summary>The <see cref="AgentOptions"/> this entry describes, with its models created.</summary>
    public AgentOptions CreateOptions()
    {
        return new AgentOptions
        {
            Model = CreateModel(),
            Judge = CreateJudge(),
            System = System,
            Context = Context,
            MaxSteps = MaxSteps,
            MaxModelCalls = MaxModelCalls,
            JudgmentTimeout = JudgmentTimeout,
            MaxObservationBytes = MaxObservationBytes,
            MaxInputTokens = MaxInputTokens,
            MaxContextBytes = MaxContextBytes,
            ProviderOptions = ProviderOptions,
            Tools = Tools,
            ToolFactories = _toolFactories,
            Executor = _executor,
        };
    }

    internal static bool IsSubscription(string provider) =>
        provider is "chatgpt" or "copilot" or "grok" or "opencode-console";

    private IAgentModel? Create(string? model)
    {
        if (model is null)
        {
            return null;
        }

        return Provider switch
        {
            "openai-responses" => new OpenAiResponsesModel(
                new OpenAiResponsesModelOptions
                {
                    Model = model,
                    BaseUrl = BaseUrl ?? "https://api.openai.com/v1",
                    ApiKeyEnv = ApiKeyEnv ?? "OPENAI_API_KEY",
                    RequireApiKey = true,
                }
            ),
            "azure" => new OpenAiResponsesModel(
                new OpenAiResponsesModelOptions
                {
                    Model = model,
                    BaseUrl = BaseUrl ?? AzureBaseUrl(),
                    Provider = "azure",
                    ApiKeyEnv = ApiKeyEnv ?? "AZURE_API_KEY",
                    RequireApiKey = true,
                    ApiKeyHeader = "api-key",
                    QueryParameters = new Dictionary<string, string>(StringComparer.Ordinal) { ["api-version"] = "v1" },
                }
            ),
            "anthropic" => new AnthropicModel(
                new AnthropicModelOptions
                {
                    Model = model,
                    BaseUrl = BaseUrl ?? "https://api.anthropic.com/v1",
                    ApiKeyEnv = ApiKeyEnv ?? "ANTHROPIC_API_KEY",
                    RequireApiKey = true,
                }
            ),
            "google" => new GoogleModel(
                new GoogleModelOptions
                {
                    Model = model,
                    BaseUrl = BaseUrl ?? "https://generativelanguage.googleapis.com/v1beta",
                    ApiKeyEnv = ApiKeyEnv ?? "GOOGLE_GENERATIVE_AI_API_KEY",
                    RequireApiKey = true,
                }
            ),
            "bedrock" => new BedrockModel(
                new BedrockModelOptions
                {
                    Model = model,
                    BaseUrl = BaseUrl,
                    ApiKeyEnv = ApiKeyEnv ?? "AWS_BEARER_TOKEN_BEDROCK",
                }
            ),
            "xai" => Compatible(model, "https://api.x.ai/v1", "xai", "XAI_API_KEY", null),
            "openrouter" => Compatible(model, "https://openrouter.ai/api/v1", "openrouter", "OPENROUTER_API_KEY", null),
            "gateway" => Compatible(
                model,
                "https://ai-gateway.vercel.sh/v1",
                "gateway",
                "AI_GATEWAY_API_KEY",
                "VERCEL_OIDC_TOKEN"
            ),
            "openai-compatible" => Compatible(
                model,
                "http://127.0.0.1:11434/v1",
                "openai-compatible",
                "LLM_API_KEY",
                null,
                false
            ),
            "chatgpt" => OAuth.Subscriptions.ChatGpt(model),
            "copilot" => OAuth.Subscriptions.Copilot(model),
            "grok" => OAuth.Subscriptions.Grok(model),
            "opencode-console" => OAuth.Subscriptions.OpenCodeConsole(model),
            _ => Compatible(model, "https://api.openai.com/v1", "openai", "OPENAI_API_KEY", null),
        };
    }

    private OpenAiCompatibleModel Compatible(
        string model,
        string baseUrl,
        string provider,
        string apiKeyEnv,
        string? fallbackEnv,
        bool requireApiKey = true
    )
    {
        return new OpenAiCompatibleModel(
            new OpenAiCompatibleModelOptions
            {
                Model = model,
                BaseUrl = BaseUrl ?? baseUrl,
                Provider = provider,
                ApiKeyEnv = ApiKeyEnv ?? apiKeyEnv,
                ApiKeyFallbackEnv = ApiKeyEnv is null ? fallbackEnv : null,
                RequireApiKey = requireApiKey,
            }
        );
    }

    private static string AzureBaseUrl()
    {
        var resource = Environment.GetEnvironmentVariable("AZURE_RESOURCE_NAME");
        return string.IsNullOrWhiteSpace(resource)
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                "provider \"azure\" needs baseUrl or AZURE_RESOURCE_NAME"
            )
            : "https://" + resource.Trim() + ".openai.azure.com/openai/v1";
    }
}

/// <summary>What turned <c>cache.strict</c> on for the run: the config key, the <c>--strict-cache</c> flag, or both (upstream's <c>CacheStrictSource</c>).</summary>
internal sealed record CacheStrictSource(bool Config, bool Flag);

/// <summary>Flags that replace config keys (upstream's <c>CliOverrides</c>). Only <c>actionTimeout</c>, <c>assertionTimeout</c>, <c>trace</c>, <c>video</c>, <c>ignoreSnapshots</c>, <c>cacheStrict</c>, <c>cacheDir</c>, <c>noCache</c>, and <c>agents</c> exist in the port.</summary>
internal sealed record CliOverrides
{
    /// <summary>Upstream's <c>--trace [mode]</c> (<c>trace</c>): which attempts record a trace, over the config's and every target's <c>trace</c>. The <c>E2E_TRACE</c> variable fills it when code passes none.</summary>
    public RecordingMode? Trace { get; init; }

    /// <summary>Upstream's <c>--video [mode]</c> (<c>video</c>): which attempts record a video, over the config's and every target's <c>video</c>. The <c>E2E_VIDEO</c> variable fills it when code passes none.</summary>
    public RecordingMode? Video { get; init; }

    /// <summary>Upstream's <c>--action-timeout &lt;ms&gt;</c> (<c>actionTimeout</c>), in milliseconds: the budget of every engine operation for the run, over the config's <c>actionTimeout</c>. A positive safe integer a timer can wait, as the config key.</summary>
    public double? ActionTimeout { get; init; }

    /// <summary>Upstream's <c>--assertion-timeout &lt;ms&gt;</c> (<c>assertionTimeout</c>), in milliseconds: the default <c>Expect</c> deadline for the run, over both spellings (<c>expect.timeout</c> and the top-level <c>assertionTimeout</c>). Bounded as the config key.</summary>
    public double? AssertionTimeout { get; init; }

    /// <summary>Upstream's <c>--agent</c> (<c>agents</c>): the configured agents unpinned tests run as, instead of <c>default</c> alone.</summary>
    public IReadOnlyList<string>? Agents { get; init; }

    /// <summary>Upstream's <c>--no-cache</c> (<c>noCache</c> of the run options, <c>cli.cache = 'off'</c>): turns the cache off for the run, whatever the config says.</summary>
    public bool NoCache { get; init; }

    /// <summary>Upstream's <c>--strict-cache</c>: turns <c>cache.strict</c> on for the run.</summary>
    public bool CacheStrict { get; init; }

    /// <summary>Upstream's <c>--ignore-snapshots</c>: every <c>ToHaveScreenshotAsync</c> passes without comparing, over the config's <c>ignoreSnapshots</c>. The <c>E2E_IGNORE_SNAPSHOTS</c> variable turns it on when code passes none.</summary>
    public bool IgnoreSnapshots { get; init; }

    /// <summary>Upstream's <c>--cache-dir</c> (<c>cacheDir</c>): the replay cache directory for the run, over <c>E2E_CACHE_DIR</c> and <c>cache.dir</c>.</summary>
    public string? CacheDir { get; init; }
}

public sealed class CacheConfig
{
    /// <summary>
    /// The cache mode as configured, or null when unset (upstream's <c>mode?</c>). Resolution defaults an unset mode to
    /// <see cref="CacheMode.ReadWrite"/>, or <see cref="CacheMode.ReadOnly"/> in CI unless a <see cref="Store"/> is set; an explicit mode is
    /// honored as written. A resolved config (from the config file) always carries the resolved mode.
    /// </summary>
    public CacheMode? Mode { get; init; }

    /// <summary>The bare mode form of <c>launch</c>'s <c>cache</c>: a <see cref="CacheMode"/> where a <see cref="CacheConfig"/> is expected, with every other setting at its default (upstream's <c>cache: CacheConfig | CacheMode</c>).</summary>
    public static implicit operator CacheConfig(CacheMode mode) => new() { Mode = mode };

    /// <summary>Absolute cache directory. <c>cache.dir</c> resolves against the config directory; the default is <c>.e2e/cache</c>. <c>--cache-dir</c> (the environment variable <c>E2E_CACHE_DIR_OVERRIDE</c>), else a non-blank <c>E2E_CACHE_DIR</c>, replaces both.</summary>
    public string Directory { get; init; } = Path.Combine(".e2e", "cache");

    /// <summary>
    /// When true, an <c>act</c> the cache does not replay whole fails (<c>REPLAY_STALE</c>, <c>REPLAY_MISSING</c>) instead of running live. Needs the
    /// replay cache: strict with the cache off is <c>INVALID_CONFIG</c>.
    /// </summary>
    public bool Strict { get; init; }

    /// <summary>
    /// Upstream's <c>ResolvedCacheConfig.strict</c> beyond the flag: which knobs turned <see cref="Strict"/> on, since a re-recording has to
    /// turn each of them off. Null when strict is off.
    /// </summary>
    internal CacheStrictSource? StrictSource { get; init; }

    /// <summary>What named <see cref="Directory"/>, for the errors that point at it (upstream's <c>CacheDirSource</c>): <c>cache.dir</c>, <c>--cache-dir</c>, or <c>E2E_CACHE_DIR</c>.</summary>
    internal string DirectorySource { get; init; } = "cache.dir";

    /// <summary>
    /// The store that replaces the file store at <see cref="Directory"/> (upstream's <c>cache.store</c>), or null. Set it with
    /// <see cref="E2EConfig.WithCacheStore"/>: the config file cannot name one.
    /// </summary>
    public IStepCache? Store { get; init; }
}

/// <summary>How the replay cache is used.</summary>
public enum CacheMode
{
    /// <summary>Never read or write recordings.</summary>
    Off,

    /// <summary>Replay recordings, never write or delete them.</summary>
    ReadOnly,

    /// <summary>Replay recordings, record verified acts, and delete unverified ones.</summary>
    ReadWrite,
}

/// <summary>
/// One artifact handed to <see cref="IArtifactStore.PutAsync"/> (upstream's <c>StoredArtifact</c>): the file, its digest, and the
/// identity the report files it under. <see cref="Path"/> is the report-relative path the record carries, stable across runs of the same
/// test, so a host may use it as its own key.
/// </summary>
public sealed record StoredArtifact
{
    /// <summary><see cref="ArtifactKind.Screenshot"/>, <see cref="ArtifactKind.Video"/>, <see cref="ArtifactKind.Download"/>, or <see cref="ArtifactKind.Log"/>.</summary>
    public required ArtifactKind Kind { get; init; }

    public required string MediaType { get; init; }

    /// <summary>
    /// The absolute path of the finished file, there until the store's call settles or runs out of time. Stream it from here
    /// (<see cref="System.IO.File.OpenRead(string)"/>), so a long video never sits in memory whole.
    /// </summary>
    public required string File { get; init; }

    /// <summary>
    /// The whole file, read synchronously the first time it is accessed. Deprecated: read <see cref="File"/> instead. Removed no earlier
    /// than April 1, 2027.
    /// </summary>
    public ReadOnlyMemory<byte> Bytes
    {
        get => _bytes ??= System.IO.File.ReadAllBytes(File);
        init => _bytes = value.ToArray();
    }

    private byte[]? _bytes;

    public required long Size { get; init; }

    public required string Sha256 { get; init; }

    /// <summary>Report-relative path with <c>/</c> separators.</summary>
    public required string Path { get; init; }

    /// <summary>
    /// How much of the file the runner rewrote, as the report records it. A <see cref="ArtifactKind.Screenshot"/> and a
    /// <see cref="ArtifactKind.Video"/> are <see cref="ArtifactRedaction.Incomplete"/>: they show whatever the screen showed. A
    /// <see cref="ArtifactKind.Download"/> is <see cref="ArtifactRedaction.Incomplete"/> unless the runner ran it as text through the session's secret values; a store that exports
    /// only what the runner vouches for reads this rather than the kind.
    /// </summary>
    public required ArtifactRedaction Redaction { get; init; }

    public required string RunId { get; init; }

    public required string TestId { get; init; }

    public required string AttemptId { get; init; }

    /// <summary>The step that produced it, when one was running.</summary>
    public string? StepId { get; init; }

    /// <summary>When a time-based artifact began recording (a video segment), so a host can align step timestamps with it without reading the report.</summary>
    public DateTimeOffset? StartedAt { get; init; }
}

/// <summary>One provider-hosted recording, handed to <see cref="IArtifactStore.PutLinkAsync"/> once the attempt stopped it (upstream's <c>StoredArtifactLink</c>).</summary>
public sealed record StoredArtifactLink
{
    /// <summary>Always <see cref="ArtifactKind.Video"/>: a hosted recording is the only link there is.</summary>
    public ArtifactKind Kind => ArtifactKind.Video;

    /// <summary>A recording masks nothing, so a link is always <see cref="ArtifactRedaction.Incomplete"/>.</summary>
    public ArtifactRedaction Redaction => ArtifactRedaction.Incomplete;

    /// <summary>The <c>http(s)</c> URL the service serves the recording from.</summary>
    public required string Url { get; init; }

    public required string MediaType { get; init; }

    public required string RunId { get; init; }

    public required string TestId { get; init; }

    public required string AttemptId { get; init; }

    /// <summary>When the recording started.</summary>
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>The step that was running when the recording was registered, if any.</summary>
    public string? StepId { get; init; }
}

/// <summary>
/// Where artifacts go (upstream's <c>ArtifactStore</c>, <c>artifacts.store</c>). The default keeps them under the artifacts directory, and
/// the report records their paths. A host-supplied store (object storage, an API) receives each artifact an attempt registers (a download, a video, an attached screenshot or log) as it is produced, not after the
/// run, and returns its own reference, which the report records as the artifact's <c>ref</c> beside the local path. The cloud seam for
/// evidence, the way <see cref="IStepCache"/> is for the replay cache. A failed <see cref="PutAsync"/> never fails the run: the record
/// simply carries no <c>ref</c>. Like every live value, a store never crosses a process boundary. Set it with
/// <see cref="E2EConfig.WithArtifactStore"/>, or override <c>E2EFixture.ArtifactStore</c>.
/// </summary>
public interface IArtifactStore
{
    /// <summary>
    /// Stores the artifact and returns the reference to record (upstream's <c>put</c>, which returns <c>{ ref }</c>). An empty reference is
    /// not recorded. The attempt waits at most five minutes for the call, then cancels <paramref name="cancellationToken"/> (upstream's
    /// <c>signal</c>) and records no reference, so a store that hangs delays its test by five minutes at most; a store that retries does so
    /// within that time. Hand the token to the upload so nothing runs on.
    /// </summary>
    Task<string> PutAsync(StoredArtifact artifact, CancellationToken cancellationToken = default);

    /// <summary>
    /// Receives a video a hosted service keeps (a browser or device provider's own recording): a link with no bytes, so <see cref="PutAsync"/>
    /// never sees it. Returns a reference the report records as the artifact's <c>ref</c> beside its <c>url</c>; the default returns none, so
    /// a link is only recorded (upstream's optional <c>putLink</c>). A passed attempt's link under <c>retain-on-failure</c> is never handed
    /// over, since the report leaves it out. A failed call never fails the run, like <see cref="PutAsync"/>, and the same five-minute deadline applies.
    /// </summary>
    Task<string?> PutLinkAsync(StoredArtifactLink link, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
