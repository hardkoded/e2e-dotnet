// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace E2E;

/// <summary>
/// One named agent, as upstream <c>agents.&lt;name&gt;</c>. Each entry starts from the built-in
/// defaults; no agent inherits another's values. A call picks one with its <c>Agent</c> option.
/// </summary>
public class AgentOptions
{
    /// <summary>
    /// The model behind <c>act</c>. There is no implicit default. A custom <see cref="Executor"/> that brought a model of its
    /// own supplies it; naming a different one here is <c>INVALID_CONFIG</c>.
    /// </summary>
    public IAgentModel? Model { get; init; }

    /// <summary>
    /// The model that judges <c>assert</c>, <c>waitFor</c>, and <c>extract</c>. Defaults to
    /// <see cref="Model"/>. A judge of its own separates the model that grades a flow from the one that drove it.
    /// </summary>
    public IAgentModel? Judge { get; init; }

    /// <summary>
    /// The custom brain <c>act</c> and <c>assert</c> dispatch to, upstream's <c>executor</c>. Without one, the built-in agent
    /// acts. An executor replaces the built-in agent's prompt and tools, so it cannot be combined with <see cref="System"/> or
    /// <see cref="Tools"/>. It cannot be written in <c>e2e.config.json</c>: an executor is code.
    /// </summary>
    public IStepExecutor? Executor { get; init; }

    /// <summary>
    /// How the acting agent should work, appended to the built-in execution rules. Only the act loop
    /// reads it; the judges never see it.
    /// </summary>
    public string? System { get; init; }

    /// <summary>
    /// What the app calls things, told to every model call this agent makes, act turns and judgments
    /// alike. At most <see cref="MaxContextBytes"/> UTF-8 bytes.
    /// </summary>
    public string? Context { get; init; }

    /// <summary>Committed actions per <c>act</c>, 1 through 100. Null leaves it unset: <see cref="E2EDefaults.MaxSteps"/> applies, and <c>Explore</c> sets its own.</summary>
    public int? MaxSteps { get; init; }

    /// <summary>Model requests per agent call, 1 through 100. Null leaves it unset: <see cref="E2EDefaults.MaxModelCalls"/> applies, and <c>Explore</c> sets its own.</summary>
    public int? MaxModelCalls { get; init; }

    /// <summary>Deadline of one <c>assert</c>, <c>waitFor</c>, or <c>extract</c>.</summary>
    public TimeSpan JudgmentTimeout { get; init; } = E2EDefaults.JudgmentTimeout;

    /// <summary>
    /// The most bytes of the screen one model request carries, upstream's <c>maxObservationBytes</c>, 1024 through 16777216. A
    /// screen over it is cut and ends with a marker. The per-call <see cref="MaxInputTokens"/> ceiling binds first on a large screen.
    /// </summary>
    public int MaxObservationBytes { get; init; } = E2EDefaults.MaxObservationBytes;

    /// <summary>
    /// The input one model request of this agent may carry, upstream's <c>maxInputTokens</c>, 1 through 1000000, counted as upstream's
    /// <c>tokenUpperBound</c> does: in UTF-8 bytes. The screen is cut to fit under it. The step's instruction and <c>Params</c> count against it and
    /// leave the screen less room: an <c>ActAsync</c> step, and an <c>AssertAsync</c> that explores or runs on a custom executor, count their
    /// params as a judgment does. A judgment whose request is over it fails
    /// with <c>STEP_BUDGET_EXHAUSTED</c> before it is sent.
    /// </summary>
    public int MaxInputTokens { get; init; } = E2EDefaults.MaxInputTokens;

    /// <summary>
    /// The bytes <see cref="Context"/> may take, upstream's <c>maxContextBytes</c>, 1024 through 65536. The context counts against
    /// <see cref="MaxInputTokens"/> byte for byte and leaves the screen less room, so raise both together. A context that leaves the
    /// screen no room under <see cref="MaxInputTokens"/> fails the config load.
    /// </summary>
    public int MaxContextBytes { get; init; } = E2EDefaults.MaxContextBytes;

    /// <summary>
    /// Provider options every model call carries, keyed by provider. <see cref="OpenAiCompatibleModel"/>
    /// adds the fields under its <see cref="OpenAiCompatibleModelOptions.Provider"/> key to the request body as given.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    /// <summary>
    /// Project tools offered to the model beside the agent's own, by name. A tool is offered only on the platforms it
    /// declares, and a name the agent already uses is refused.
    /// </summary>
    public IReadOnlyDictionary<string, AgentTool>? Tools { get; init; }

    /// <summary>
    /// Project tools built from the config's services, by name: upstream's <c>({ services }) =&gt; defineTool(...)</c> entries of <c>tools</c>
    /// (<c>AgentToolFactory</c>), kept apart from <see cref="Tools"/> so existing callers keep their types. A factory tool is offered like
    /// any other, and a read-only call of it ends a cached replay as a gap, since it reads data the replay cannot check. A name may not
    /// be in both <see cref="Tools"/> and here. A program's agents take none: <c>launch()</c> starts no services for a factory to read.
    /// </summary>
    public IReadOnlyDictionary<string, AgentToolFactory>? ToolFactories { get; init; }
}

/// <summary>An agent with its settings checked and its judge resolved.</summary>
internal sealed class ResolvedAgent
{
    /// <summary>The smallest <c>maxContextBytes</c> an agent may configure (upstream's <c>MIN_CONTEXT_BYTES</c>).</summary>
    public const int MinContextBytes = 1_024;

    /// <summary>The largest <c>maxContextBytes</c> an agent may configure (upstream's <c>MAX_CONTEXT_BYTES</c>, the report schema's ceiling).</summary>
    public const int MaxContextBytesLimit = 65_536;

    /// <summary>The largest <c>maxSteps</c> and <c>maxModelCalls</c> an agent may configure.</summary>
    public const int MaxBudget = 100;

    /// <summary>The smallest <c>maxObservationBytes</c> an agent may configure (1 KiB).</summary>
    public const int MinObservationBytes = 1_024;

    /// <summary>The largest <c>maxObservationBytes</c> an agent may configure (16 MiB).</summary>
    public const int MaxObservationBytesLimit = 16_777_216;

    /// <summary>The largest <c>maxInputTokens</c> an agent may configure.</summary>
    public const int MaxInputTokensLimit = 1_000_000;

    public required string Name { get; init; }

    /// <summary>The built-in agent needs an explicit model when not replaying from cache.</summary>
    public IAgentModel? Model { get; init; }

    public IAgentModel? Judge { get; init; }

    public string? System { get; init; }

    public string? Context { get; init; }

    /// <summary>The bytes <see cref="Context"/> may take.</summary>
    public int MaxContextBytes { get; init; } = E2EDefaults.MaxContextBytes;

    /// <summary>The custom brain, or null for the built-in agent.</summary>
    public IStepExecutor? Executor { get; init; }

    public int MaxSteps { get; init; } = E2EDefaults.MaxSteps;

    public int MaxModelCalls { get; init; } = E2EDefaults.MaxModelCalls;

    public TimeSpan JudgmentTimeout { get; init; } = E2EDefaults.JudgmentTimeout;

    public int MaxObservationBytes { get; init; } = E2EDefaults.MaxObservationBytes;

    public int MaxInputTokens { get; init; } = E2EDefaults.MaxInputTokens;

    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    public IReadOnlyDictionary<string, AgentTool>? Tools { get; init; }

    /// <summary>The factory entries of <c>tools</c>, until <see cref="WithServices"/> builds them into <see cref="Tools"/>.</summary>
    public IReadOnlyDictionary<string, AgentToolFactory>? ToolFactories { get; init; }

    /// <summary>The names of the tools in <see cref="Tools"/> a factory built: a read-only call of one still records a trace gap.</summary>
    public IReadOnlySet<string> ServiceTools { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    // The tools each (factories, services) pair built, so a factory runs once per pair, not once per attempt (upstream's `builtTools`).
    private static readonly ConditionalWeakTable<
        IReadOnlyDictionary<string, AgentToolFactory>,
        ConditionalWeakTable<ServiceValues, Dictionary<string, AgentTool>>
    > BuiltTools = new();

    /// <summary>
    /// Upstream's <c>resolveAgentTools</c>: this agent with each factory called with <paramref name="services"/> and its tool added to
    /// <see cref="Tools"/>. A factory runs synchronously; a throw, or a null return, is <c>INVALID_CONFIG</c>. The result is kept per factories and
    /// services object, so every attempt of a worker reads one set of tools, and two configs or two service sets never share one.
    /// </summary>
    public ResolvedAgent WithServices(ServiceValues services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (ToolFactories is not { Count: > 0 })
        {
            return this;
        }

        var (tools, built) = ResolveAgentTools(Name, Tools, ToolFactories, services);
        return CopyWith(tools, built);
    }

    /// <summary>
    /// Upstream's <c>checkAgentTools</c>: calls the tool factories of every agent in <paramref name="agents"/> with
    /// <paramref name="services"/>, so a factory that throws or returns no tool fails once, before any session opens, rather
    /// than in every test that runs the agent. The built tools are kept per factories and services object, as
    /// <see cref="WithServices"/> keeps them, so the session that follows builds none again.
    /// </summary>
    internal static void CheckAgentTools(IReadOnlyDictionary<string, AgentOptions> agents, ServiceValues services)
    {
        ArgumentNullException.ThrowIfNull(agents);
        ArgumentNullException.ThrowIfNull(services);
        foreach (var (name, options) in agents)
        {
            _ = From(name, options).WithServices(services);
        }
    }

    /// <summary>
    /// Upstream's <c>resolveAgentTools</c> over one agent's entries: <paramref name="tools"/> with each factory called with <paramref name="services"/>,
    /// and the names the factories built.
    /// </summary>
    internal static (IReadOnlyDictionary<string, AgentTool> Tools, IReadOnlySet<string> Built) ResolveAgentTools(
        string agent,
        IReadOnlyDictionary<string, AgentTool>? tools,
        IReadOnlyDictionary<string, AgentToolFactory> factories,
        ServiceValues services
    )
    {
        var byServices = BuiltTools.GetOrCreateValue(factories);
        Dictionary<string, AgentTool> built;
        lock (byServices)
        {
            if (!byServices.TryGetValue(services, out built!))
            {
                built = [];
                foreach (var (name, factory) in factories)
                {
                    built[name] = CallToolFactory(factory, services, "agents." + agent + ".tools." + name);
                }

                byServices.Add(services, built);
            }
        }

        var merged = new Dictionary<string, AgentTool>(
            tools ?? new Dictionary<string, AgentTool>(),
            StringComparer.Ordinal
        );
        foreach (var (name, tool) in built)
        {
            merged[name] = tool;
        }

        return (merged, new HashSet<string>(built.Keys, StringComparer.Ordinal));
    }

    // Upstream's `callToolFactory`: one factory's tool, checked as config resolution checks a defined tool. Upstream also refuses a
    // returned promise and a tool with no execute function; neither can be written here, since the delegate returns an AgentTool
    // synchronously and its constructor refuses a missing execute function (a factory that tries fails as a throw, above).
    private static AgentTool CallToolFactory(AgentToolFactory factory, ServiceValues services, string key)
    {
        AgentTool? returned;
        try
        {
            returned = factory(services);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                key + " threw while it built its tool: " + ex.Message,
                ex
            );
        }

        return returned
            ?? throw new ConfigurationException(
                "INVALID_CONFIG",
                key + " was not created with defineTool; undeclared semantics are not trusted"
            );
    }

    /// <summary>
    /// This agent's project tools with the engine's (<see cref="E2E.Engine.EngineExtension.AgentTools"/>) beside them, each held to what a project tool is held to.
    /// A name both hold is <c>INVALID_CONFIG</c>: which of the two the model would call is not the project's to guess. Upstream's <c>withEngineTools</c>
    /// (<c>run/fixtures.ts</c>).
    /// </summary>
    internal ResolvedAgent WithEngineTools(IReadOnlyDictionary<string, AgentTool>? engineTools, string engineName)
    {
        if (engineTools is not { Count: > 0 })
        {
            return this;
        }

        CheckTools(engineTools, $"engine {engineName}'s extend().agentTools");
        var merged = new Dictionary<string, AgentTool>(
            Tools ?? new Dictionary<string, AgentTool>(),
            StringComparer.Ordinal
        );
        foreach (var (name, tool) in engineTools)
        {
            if (!merged.TryAdd(name, tool))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"agents.{Name}.tools.{name}: engine {engineName} offers the agent a tool of that name; rename it"
                );
            }
        }

        return CopyWith(merged, ServiceTools);
    }

    private ResolvedAgent CopyWith(IReadOnlyDictionary<string, AgentTool> tools, IReadOnlySet<string> serviceTools) =>
        new()
        {
            Name = Name,
            Model = Model,
            Judge = Judge,
            System = System,
            Context = Context,
            Executor = Executor,
            MaxSteps = MaxSteps,
            MaxModelCalls = MaxModelCalls,
            JudgmentTimeout = JudgmentTimeout,
            MaxObservationBytes = MaxObservationBytes,
            MaxInputTokens = MaxInputTokens,
            MaxContextBytes = MaxContextBytes,
            ProviderOptions = ProviderOptions,
            Tools = tools,
            ToolFactories = ToolFactories,
            ServiceTools = serviceTools,
        };

    /// <summary>
    /// The run's limits over its configured agents (upstream's <c>runLimits</c>, <c>config/agent.ts</c>). A pinned agent's calls are bounded
    /// by its own values, so the run-level number is the largest any agent may use: the report must not read lower than what a step could
    /// actually send. Without agents the limits are the defaults.
    /// </summary>
    internal static ReportLimits RunLimits(IEnumerable<ResolvedAgent> agents)
    {
        ArgumentNullException.ThrowIfNull(agents);
        var all = agents.ToList();
        return all.Count == 0
            ? ReportLimits.Default
            : ReportLimits.Default with
            {
                MaxAgentContextBytes = all.Max(agent => agent.MaxContextBytes),
                MaxObservationBytes = all.Max(agent => agent.MaxObservationBytes),
                MaxModelTokensPerCall = all.Max(agent => agent.MaxInputTokens),
            };
    }

    /// <summary>
    /// This agent with the test's <c>agentContext</c> joined into its <see cref="Context"/>: the agent's own context, then the
    /// test's, one per line. A blank part is left out. The test's title is not part of the context: it opens the user message.
    /// The 16 KiB limit applies to the agent's own context, as upstream's <c>joinAgentContext</c> runs after it.
    /// </summary>
    public ResolvedAgent WithTestContext(string? testContext)
    {
        return new ResolvedAgent
        {
            Name = Name,
            Model = Model,
            Judge = Judge,
            System = System,
            Context = JoinAgentContext(Context, testContext),
            Executor = Executor,
            MaxSteps = MaxSteps,
            MaxModelCalls = MaxModelCalls,
            JudgmentTimeout = JudgmentTimeout,
            MaxObservationBytes = MaxObservationBytes,
            MaxInputTokens = MaxInputTokens,
            MaxContextBytes = MaxContextBytes,
            ProviderOptions = ProviderOptions,
            Tools = Tools,
            ToolFactories = ToolFactories,
            ServiceTools = ServiceTools,
        };
    }

    // Joins the non-blank context parts in order, one per line.
    private static string? JoinAgentContext(params string?[] contexts)
    {
        var parts = contexts.Where(part => !string.IsNullOrWhiteSpace(part)).ToArray();
        return parts.Length == 0 ? null : string.Join('\n', parts);
    }

    /// <summary>Checks one agent's settings. Throws <see cref="ConfigurationException"/> with <c>INVALID_CONFIG</c>.</summary>
    public static ResolvedAgent From(string name, AgentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var label = "agents." + name;
        Check(options.MaxSteps ?? E2EDefaults.MaxSteps, label + ".maxSteps");
        Check(options.MaxModelCalls ?? E2EDefaults.MaxModelCalls, label + ".maxModelCalls");
        if (options.JudgmentTimeout <= TimeSpan.Zero)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + ".judgmentTimeout must be a positive safe integer of milliseconds, got "
                    + ((long)options.JudgmentTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)
            );
        }

        if (options.JudgmentTimeout.TotalMilliseconds > int.MaxValue)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + ".judgmentTimeout must be at most "
                    + int.MaxValue.ToString(CultureInfo.InvariantCulture)
                    + " milliseconds, got "
                    + ((long)options.JudgmentTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)
            );
        }

        Check(
            options.MaxObservationBytes,
            label + ".maxObservationBytes",
            MinObservationBytes,
            MaxObservationBytesLimit
        );
        Check(options.MaxInputTokens, label + ".maxInputTokens", 1, MaxInputTokensLimit);
        Check(options.MaxContextBytes, label + ".maxContextBytes", MinContextBytes, MaxContextBytesLimit);
        CheckContext(options.Context, label, options.MaxContextBytes, options.MaxInputTokens);
        CheckProviderOptions(options.ProviderOptions, label);
        CheckTools(options.Tools, label);
        CheckToolFactories(options, label);
        var executor = CheckExecutor(options, label);
        var model = Canonical(options.Model, executor?.Model, label, "model");
        return new ResolvedAgent
        {
            Name = name,
            Model = model,
            Judge = Canonical(options.Judge, executor?.Judge, label, "judge") ?? model,
            Executor = executor,
            System = options.System,
            Context = options.Context,
            MaxContextBytes = options.MaxContextBytes,
            MaxSteps = options.MaxSteps ?? E2EDefaults.MaxSteps,
            MaxModelCalls = options.MaxModelCalls ?? E2EDefaults.MaxModelCalls,
            JudgmentTimeout = options.JudgmentTimeout,
            MaxObservationBytes = options.MaxObservationBytes,
            MaxInputTokens = options.MaxInputTokens,
            ProviderOptions = options.ProviderOptions,
            Tools = options.Tools,
            ToolFactories = options.ToolFactories,
        };
    }

    // A custom brain replaces the built-in agent, so the options only the built-in agent reads are refused beside it.
    private static IStepExecutor? CheckExecutor(AgentOptions options, string label)
    {
        if (options.Executor is not { } executor)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(executor.Name))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + ".executor must be a StepExecutor: an IStepExecutor with a name, such as ToolLoop.CreateToolLoopExecutor(...)"
            );
        }

        foreach (
            var (key, set, brings) in new[]
            {
                ("system", options.System is not null, "prompt"),
                ("tools", options.Tools is not null || options.ToolFactories is not null, "tools"),
            }
        )
        {
            if (set)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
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

        return executor;
    }

    // One model per slot: the model a custom executor brought is it, and without one the entry's own. An entry naming another
    // model than the executor's is refused: two configured models for one slot would split the run silently.
    private static IAgentModel? Canonical(IAgentModel? configured, IAgentModel? brought, string label, string slot)
    {
        if (brought is null)
        {
            return configured;
        }

        if (
            configured is not null
            && !ReferenceEquals(configured, brought)
            && !string.Equals(configured.Name, brought.Name, StringComparison.Ordinal)
        )
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + "."
                    + slot
                    + " ("
                    + configured.Name
                    + ") and the executor's own "
                    + slot
                    + " ("
                    + brought.Name
                    + ") differ; configure the "
                    + slot
                    + " in one place"
            );
        }

        return brought;
    }

    /// <summary>
    /// The failure for an agent that needs a model and has none: <paramref name="needs"/> names what needs it, and the message
    /// names the entry to write, under that agent's own key.
    /// </summary>
    internal static AgentException MissingModelError(string name, string needs = "the agent requires a model") =>
        new(
            "MODEL_UNAVAILABLE",
            needs
                + ", and agents."
                + name
                + " has none: set Model on it to an IAgentModel, or model and provider in e2e.config.json"
        );

    internal static void Check(int value, string label) => Check(value, label, 1, MaxBudget);

    /// <summary>Upstream's <c>boundedInt</c>: an integer within [<paramref name="min"/>, <paramref name="max"/>].</summary>
    internal static void Check(int value, string label, int min, int max)
    {
        if (value < min || value > max)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + " must be an integer from "
                    + min.ToString(CultureInfo.InvariantCulture)
                    + " through "
                    + max.ToString(CultureInfo.InvariantCulture)
            );
        }
    }

    /// <summary>
    /// Upstream's <c>validateContext</c>: the agent's app vocabulary, within its context budget and with room left for the screen under
    /// <paramref name="maxInputTokens"/>. <paramref name="agent"/> is the entry's label, such as <c>agents.default</c>.
    /// </summary>
    internal static void CheckContext(string? context, string agent, int maxContextBytes, int maxInputTokens)
    {
        if (context is null)
        {
            return;
        }

        var label = agent + ".context";
        var bytes = Encoding.UTF8.GetByteCount(context);
        if (bytes > maxContextBytes)
        {
            var raise =
                maxContextBytes < MaxContextBytesLimit
                    ? ", raise it with "
                        + agent
                        + ".maxContextBytes (up to "
                        + MaxContextBytesLimit.ToString(CultureInfo.InvariantCulture)
                        + ")"
                    : string.Empty;
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + " is "
                    + bytes.ToString(CultureInfo.InvariantCulture)
                    + " bytes; the maximum is "
                    + maxContextBytes.ToString(CultureInfo.InvariantCulture)
                    + raise
            );
        }

        // The context rides in every model request, and maxInputTokens counts a request in bytes: past this point the screen is
        // already cut to its floor.
        var needed = (long)bytes + ObservationBudget.InstructionReserve + ObservationBudget.MinObservationBytes;
        if (needed > maxInputTokens)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + " is "
                    + bytes.ToString(CultureInfo.InvariantCulture)
                    + " bytes, which leaves no room for the screen under "
                    + agent
                    + ".maxInputTokens "
                    + maxInputTokens.ToString(CultureInfo.InvariantCulture)
                    + " (a request is counted in bytes); set "
                    + agent
                    + ".maxInputTokens to at least "
                    + needed.ToString(CultureInfo.InvariantCulture)
                    + ", more for dense screens"
            );
        }
    }

    // Upstream's `resolveTools` for a factory entry: the name checks of a defined tool (the tool itself is checked when `WithServices` calls
    // the factory), and one name in one place, since upstream's tools is one object by name.
    private static void CheckToolFactories(AgentOptions options, string label)
    {
        if (options.ToolFactories is null)
        {
            return;
        }

        foreach (var (name, factory) in options.ToolFactories)
        {
            var key = label + ".tools." + name;
            if (factory is null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    key + " is a null tool factory; leave the entry out"
                );
            }

            if (options.Tools?.ContainsKey(name) == true)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    key + " is both a tool and a tool factory; an agent's tools hold one entry by name"
                );
            }

            if (name == "__proto__")
            {
                throw new ConfigurationException("INVALID_CONFIG", key + ": __proto__ cannot name a tool; rename it");
            }

            if (AgentTools.IsReserved(name))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    key + ": the " + name + " tool name is reserved for the agent's own tools"
                );
            }

            if (AgentTools.HarnessToolNames.TryGetValue(name, out var surface))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    key
                        + ": the "
                        + name
                        + " tool name is reserved for the tool the harness adds in "
                        + surface
                        + "; rename it"
                );
            }
        }
    }

    /// <summary>
    /// Upstream's <c>checkPlainTools</c>: a program, an engine or a step must provide the tools themselves, so a tool factory is
    /// refused where no services run for it to read. Failing with the error <paramref name="invalid"/> builds.
    /// </summary>
    internal static void CheckPlainTools(
        IReadOnlyDictionary<string, AgentToolFactory>? factories,
        string label,
        Func<string, Exception> invalid
    )
    {
        if (factories is null)
        {
            return;
        }

        foreach (var name in factories.Keys)
        {
            throw invalid(
                label
                    + ".tools."
                    + name
                    + " is a function; "
                    + label
                    + " takes tools from defineTool only, since no services run for a tool factory to read"
            );
        }
    }

    internal static void CheckTools(IReadOnlyDictionary<string, AgentTool>? tools, string label) =>
        CheckTools(tools, label, message => new ConfigurationException("INVALID_CONFIG", message));

    /// <summary>
    /// Upstream's <c>resolveTools</c> for the tools of one <c>agent.act</c> call: the same checks as an agents entry's, failing
    /// <c>INVALID_ARGUMENT</c>. A null entry is the tool left out; null when the call offers none.
    /// </summary>
    internal static IReadOnlyDictionary<string, AgentTool>? ResolveCallTools(
        IReadOnlyDictionary<string, AgentTool?>? tools,
        string label
    )
    {
        if (tools is null)
        {
            return null;
        }

        var defined = new Dictionary<string, AgentTool>(StringComparer.Ordinal);
        foreach (var (name, tool) in tools)
        {
            if (tool is not null)
            {
                defined[name] = tool;
            }
        }

        CheckTools(defined, label, message => new TestException("INVALID_ARGUMENT", message));
        return defined.Count == 0 ? null : defined;
    }

    private static void CheckTools(
        IReadOnlyDictionary<string, AgentTool>? tools,
        string label,
        Func<string, Exception> invalid
    )
    {
        if (tools is null)
        {
            return;
        }

        foreach (var (name, tool) in tools)
        {
            // A toolset is a plain object by name upstream: this key would set its prototype and the tool would never be offered.
            if (name == "__proto__")
            {
                throw invalid(label + ".tools." + name + ": __proto__ cannot name a tool; rename it");
            }

            if (AgentTools.IsReserved(name))
            {
                throw invalid(
                    label + ".tools." + name + ": the " + name + " tool name is reserved for the agent's own tools"
                );
            }

            if (!tool.IsHarness && AgentTools.HarnessToolNames.TryGetValue(name, out var surface))
            {
                throw invalid(
                    label
                        + ".tools."
                        + name
                        + ": the "
                        + name
                        + " tool name is reserved for the tool the harness adds in "
                        + surface
                        + "; rename it"
                );
            }
        }
    }

    internal static void CheckProviderOptions(IReadOnlyDictionary<string, JsonElement>? providerOptions, string label)
    {
        if (providerOptions is null)
        {
            return;
        }

        foreach (var pair in providerOptions)
        {
            if (pair.Value.ValueKind != JsonValueKind.Object)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    label + ".providerOptions." + pair.Key + " must be an object of provider options"
                );
            }
        }
    }
}
