// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using System.Text.Json;
using E2E.Internal;

namespace E2E.Acp;

/// <summary>
/// Runs <c>agent.act</c> and <c>agent.assert</c> on any agent that speaks the Agent Client Protocol on stdio: one agent session per test
/// attempt, started by its first agent step and closed when the attempt ends. Upstream's <c>acp</c> (<c>@e2e-dev/acp</c>,
/// <c>executor.ts</c>); <see cref="ClaudeCode"/> and <see cref="Codex"/> start Claude Code and Codex with the step tools as their only tools (Codex can still start a subagent, which fails the step like any tool of its own); <see cref="Devin"/> and <see cref="Antigravity"/> start the native ACP commands of Devin CLI and Antigravity CLI.
/// </summary>
public static class AcpExecutor
{
    /// <summary>What the session is, before the built-in agent's rules for the same tools.</summary>
    private const string SessionRules =
        "This conversation drives a real application for an end-to-end test, one step per message: an action to perform, or an assertion to judge, with the current screen.\n"
        + "Use only the tools of this conversation. You have no access to the application's source, files, shell, or network.\n"
        + "The rules below are for each step. A step ends when you call complete_step; then wait for the next message. For an assertion, judge the condition from the screen without changing anything.";

    private static readonly string Rules = $"{SessionRules}\n\n{DefaultAgent.BaseRules}\n\n{AgentTools.VerdictRules}";

    /// <summary>What a step that only verifies a cached replay is told. Upstream's <c>VERIFY_ONLY</c>.</summary>
    private const string VerifyOnly =
        "Verify only: this step's actions may already have run, and the runner could not confirm their outcome. Do not act: no tap, type, press, scroll, navigation, or tool that changes anything. "
        + "Judge from the current screen alone whether it shows the outcome the step asks for: call complete_step with passed when it does, and failed when it does not or when you cannot tell.";

    private const string ReplayRanAll =
        "Every recorded action ran, but the runner could not confirm the recorded outcome.";

    /// <summary>Why the replay stopped, in plain words. Upstream's <c>REPLAY_STOPPED</c>.</summary>
    private static string ReplayStopped(ReplayHandOffReason reason) =>
        reason switch
        {
            ReplayHandOffReason.Gap => "It stopped because the next recorded action cannot be replayed safely.",
            ReplayHandOffReason.TargetNotFound =>
                "It stopped because the target of the next recorded action was not on the screen.",
            ReplayHandOffReason.TargetAmbiguous =>
                "It stopped because more than one node matched the target of the next recorded action.",
            ReplayHandOffReason.ViewportChanged =>
                "It stopped because the screen is not the size the step was recorded at.",
            ReplayHandOffReason.ActionFailed => "It stopped because the next recorded action failed.",
            ReplayHandOffReason.ActionUncertain =>
                "It stopped because the next recorded action failed, and it may still have taken effect.",
            ReplayHandOffReason.EndMismatch =>
                "It stopped because the outcome was already on the screen, or an alert appeared: the remaining recorded actions did not run.",
            // The two reasons the port has and upstream does not.
            ReplayHandOffReason.ActionBudget => "It stopped because the step has no actions left in its budget.",
            ReplayHandOffReason.InvalidEntry =>
                "It stopped because the next recorded action is not valid in the recording.",
            _ => $"It stopped ({ReplayHandOffReasons.Name(reason)}).",
        };

    /// <summary>How long a step waits for the turn of a step the runner gave up on to stop.</summary>
    private static readonly TimeSpan LastTurnGrace = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Creates an executor that runs agent steps on the agent <paramref name="command"/> starts in ACP mode on stdio, such as Cursor's
    /// <c>agent</c> with <c>["acp"]</c>. The agent signs in the way it does on its own (its CLI login or its own API key variable).
    /// Upstream's <c>acp({ command, args })</c>.
    /// </summary>
    /// <param name="command">The command that starts the agent. It is run without a shell, so on Windows it must be an executable, not a <c>.cmd</c> shim.</param>
    /// <param name="args">Its arguments, passed one by one.</param>
    /// <param name="options">The agent's environment, model, mode, and rules.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c> when <paramref name="command"/> is empty.</exception>
    public static IStepExecutor Create(string command, IReadOnlyList<string>? args = null, AcpOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "AcpExecutor.Create takes a command and its args, e.g. AcpExecutor.Create(\"agent\", [\"acp\"])"
            );
        }

        options ??= new AcpOptions();
        var launch = new AgentLaunch(
            command,
            args ?? [],
            options.Env,
            options.Model,
            options.Effort,
            options.Mode,
            options.SessionMeta
        );
        return Build(options.Name ?? "acp", options, _ => Task.FromResult(launch), NoLogin);
    }

    /// <summary>
    /// Creates an executor that runs agent steps on Claude Code through Zed's adapter (<c>@agentclientprotocol/claude-agent-acp</c>), signed in
    /// with your <c>claude</c> login. The adapter must be installed in the project (<c>npm install -D @agentclientprotocol/claude-agent-acp</c>)
    /// and found from the working directory up, and Node must be on the <c>PATH</c>. Upstream's <c>claudeCode()</c>.
    /// </summary>
    /// <param name="options">The agent's environment, model, and rules.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c> when the adapter is not installed.</exception>
    public static IStepExecutor ClaudeCode(AcpAgentOptions? options = null)
    {
        options ??= new AcpAgentOptions();
        return Build(options.Name ?? "claude-code", options, Presets.ClaudeCodeLaunch(options), NoLogin);
    }

    /// <summary>
    /// Creates an executor that runs agent steps on Codex through its adapter (<c>@agentclientprotocol/codex-acp</c>), signed in with your
    /// <c>codex</c> login. The adapter must be installed in the project (<c>npm install -D @agentclientprotocol/codex-acp</c>) and found from the
    /// working directory up, and Node must be on the <c>PATH</c>. Upstream's <c>codex()</c>.
    /// </summary>
    /// <param name="options">The agent's environment, model, and rules.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c> when the adapter is not installed.</exception>
    public static IStepExecutor Codex(AcpAgentOptions? options = null)
    {
        options ??= new AcpAgentOptions();
        return Build(options.Name ?? "codex", options, Presets.CodexLaunch(options), () =>
            Presets.RegisterSavedCodexLogin(options.Env)
        );
    }

    /// <summary>Creates an executor that runs agent steps on Devin CLI through its native ACP command. Model aliases are resolved by the CLI. Upstream's <c>devin()</c>.</summary>
    /// <param name="options">The agent's environment, model, CLI arguments, and rules.</param>
    public static IStepExecutor Devin(NativeAcpOptions? options = null)
    {
        options ??= new NativeAcpOptions();
        return Build(
            options.Name ?? "devin",
            options,
            _ => Task.FromResult(NativePresets.DevinLaunch(options)),
            NoLogin
        );
    }

    /// <summary>Creates an executor that runs agent steps on Google Antigravity CLI through its native ACP command. Upstream's <c>antigravity()</c>.</summary>
    /// <param name="options">The agent's environment, model, CLI arguments, and rules.</param>
    public static IStepExecutor Antigravity(NativeAcpOptions? options = null)
    {
        options ??= new NativeAcpOptions();
        return Build(
            options.Name ?? "antigravity",
            options,
            _ => Task.FromResult(NativePresets.AntigravityLaunch(options)),
            NoLogin
        );
    }

    /// <summary>Upstream's <c>NO_LOGIN</c>: the agents that keep no login on disk the run could redact.</summary>
    private static void NoLogin() { }

    /// <summary>
    /// Upstream's <c>executor</c>: the step executor over how to start an agent. <paramref name="registerLogin"/> has the run redact the login
    /// the agent keeps on disk: it runs once now, for a login saved before the run, then for each step once the agent is up, since the agent
    /// renews a login between turns, and again once the turn is over, before anything the agent said in it is returned.
    /// </summary>
    internal static IStepExecutor Build(
        string name,
        AcpAgentOptions options,
        Func<CancellationToken, Task<AgentLaunch>> launch,
        Action registerLogin
    )
    {
        // Know the agent's keys before the first step's text is built.
        AcpSession.RegisterAgentProviderKeys(AcpSession.AgentEnvironment(AcpSession.ProcessEnvironment(), options.Env));
        // A login the agent saved before this run, known before its first start: that start's stderr or the first step's text may quote it.
        registerLogin();
        return new Runner(
            name,
            options,
            launch,
            registerLogin,
            new Dictionary<string, AgentTool>(StringComparer.Ordinal)
        );
    }

    /// <summary>What an attempt keeps for its steps.</summary>
    private sealed class Held
    {
        public required HeldSession Agent { get; init; }

        public required StepSlot Slot { get; init; }

        /// <summary>The tools the session lists, fixed for its life.</summary>
        public required IReadOnlyList<ServedTool> Tools { get; init; }

        /// <summary>The tools the session lists beside the action tools: the extension's, and the <c>agent.act</c> tools of its steps so far.</summary>
        public required IReadOnlyDictionary<string, AgentTool> Offered { get; init; }

        /// <summary>The attempt whose steps offered them: the members of a serial group share <c>attempt.memory</c>.</summary>
        public required string AttemptId { get; init; }

        /// <summary>The turn in flight, settled or not: one the runner gave up on may still be running.</summary>
        public Task<TurnReport>? Turn { get; set; }
    }

    private sealed class Runner(
        string name,
        AcpAgentOptions options,
        Func<CancellationToken, Task<AgentLaunch>> launch,
        Action registerLogin,
        IReadOnlyDictionary<string, AgentTool> extra
    ) : IStepExecutor
    {
        // Where an attempt's session lives in the attempt's memory: one key per executor, so two ACP agents never share a session.
        private readonly string _memoryKey = "E2E.Acp.session." + Guid.NewGuid().ToString("N");

        private readonly Func<ExecutorQuestion, CancellationToken, Task<ExecutorAnswer>> _answer =
            Judgment.CreateAnswer(launch, registerLogin);

        public string Name => name;

        public string? Version => "1";

        public ExecutorCache Cache => ExecutorCache.Inherit;

        public bool Answers => true;

        public bool Tools => true;

        public Task<ExecutorAnswer> AnswerAsync(ExecutorQuestion question, CancellationToken cancellationToken) =>
            _answer(question, cancellationToken);

        /// <summary>A copy that also follows the extension's guidance and offers its tools beside the step tools. Upstream's <c>extend</c>.</summary>
        public IStepExecutor? Extend(ExecutorExtension extension)
        {
            ArgumentNullException.ThrowIfNull(extension);
            var system = string.Join(
                "\n\n",
                new[] { options.System, extension.System }.Where(part => !string.IsNullOrWhiteSpace(part))
            );
            var extended = new Dictionary<string, AgentTool>(extra, StringComparer.Ordinal);
            foreach (var (tool, definition) in extension.Tools ?? new Dictionary<string, AgentTool>())
            {
                extended[tool] = definition;
            }

            return new Runner(
                name,
                system == "" ? options : options with { System = system },
                launch,
                registerLogin,
                extended
            );
        }

        /// <summary>The attempt's open session and the step's unsent message for it, read from the screen. Upstream's <c>opened</c>.</summary>
        private async Task<(Held Held, AcpSession Session, ActiveStep Active, string Text)> OpenedAsync(
            StepExecutorContext context,
            CancellationToken token
        )
        {
            // The login the agent's start wrote is registered by now, before any of the step's text is built.
            var (held, session) = await ReadyAsync(context, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var active = new ActiveStep(context, OfferedBy(context, extra));
            // With the step's own redactor, and only now: `system` is the config's text, which core never saw, and a key the agent's start or its saved login made known may be in step text core built before it knew the key.
            var text = Redact(
                context,
                await StepMessageAsync(
                        active,
                        held.Tools,
                        held.Agent.Introduced
                            ? null
                            :
                            [
                                Rules,
                                $"Use the tools on the {session.ServerName} MCP server. If they are not listed directly, use your MCP discovery and call tools with that server name.",
                                options.System,
                                context.AgentContext,
                            ],
                        token
                    )
                    .WaitAsync(token)
                    .ConfigureAwait(false)
            );

            // A step that ended while its screen was read sends no prompt, which no cancel would reach.
            token.ThrowIfCancellationRequested();
            // A tool of the agent's own that the last turn reported late, while the screen was read, closed the session: the message goes to a fresh one.
            if (held.Agent.Closed)
            {
                return await OpenedAsync(context, token).ConfigureAwait(false);
            }

            return (held, session, active, text);
        }

        public async Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken)
        {
            // Before ReadyAsync, which closes a session that does not list the step's tools.
            CheckStepTools(context);
            var (held, session, active, text) = await OpenedAsync(context, cancellationToken).ConfigureAwait(false);
            held.Agent.Introduced = true;
            held.Slot.Active = active;
            StepTools.Note(active, $"> {text}");
            TurnReport report;
            try
            {
                var turn = session.PromptAsync(text);
                held.Turn = turn;
                report = await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    // The step ended: it is no longer the one a tool of the agent's own fails, so that tool (run as the turn
                    // stops, once the cancel reaches the agent) closes the session instead. Upstream clears the slot before any
                    // agent message can arrive; here the cancel's write is awaited first, so the slot is cleared before it.
                    if (ReferenceEquals(held.Slot.Active, active))
                    {
                        held.Slot.Active = null;
                    }

                    // Stop the agent's turn, which the next step waits for.
                    await session.Cancel().ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                }

                held.Agent.Close();
                throw new AgentException(
                    "MODEL_PROVIDER_FAILED",
                    $"The ACP agent session failed: {Redact(context, error.Message)}",
                    error
                );
            }
            finally
            {
                if (ReferenceEquals(held.Slot.Active, active))
                {
                    held.Slot.Active = null;
                }

                registerLogin();
            }

            // The agent's own words may quote what only the step's redactor knows: masked before the note is cut.
            StepTools.Note(active, Redact(context, TurnEnd(report)));
            if (!cancellationToken.IsCancellationRequested)
            {
                context.Budgets.RecordModelCall(Turns.Usage(session, report));
            }

            if (active.Halted is { } halted)
            {
                // The cancel reaches the agent before the step's error does.
                await held.Slot.Halted.ConfigureAwait(false);
                ExceptionDispatchInfo.Capture(halted).Throw();
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (active.Denied is { } denied)
            {
                await held.Slot.Halted.ConfigureAwait(false);
                // The conversation holds what the tool read: the next step starts a fresh agent.
                held.Agent.Close();
                return OwnToolUsed(denied);
            }

            return StepTools.VerdictOf(active) ?? NoConclusion(context, report);
        }

        /// <summary>The attempt's session once the turn of the step before it stopped, or a fresh one when that turn's end closed it.</summary>
        private async Task<(Held Held, AcpSession Session)> ReadyAsync(
            StepExecutorContext context,
            CancellationToken token
        )
        {
            while (true)
            {
                var held = Hold(context, token);
                var session = await held.Agent.StartedAsync(token, text => Redact(context, text)).ConfigureAwait(false);
                if (!await SettledAsync(held.Turn, LastTurnGrace, token).ConfigureAwait(false))
                {
                    held.Agent.Close();
                    throw new AgentException(
                        "MODEL_PROVIDER_FAILED",
                        "The ACP agent did not stop the turn of a step that already ended"
                    );
                }

                // A tool of the agent's own that ran as that turn stopped closed the session.
                if (held.Agent.Closed)
                {
                    continue;
                }

                // An agent lists its tools once, when its session starts: a step with an agent.act tool the session does not list gets a session that lists it too.
                if (!Lists(held, OfferedBy(context, extra)))
                {
                    held.Agent.Close();
                    continue;
                }

                return (held, session);
            }
        }

        /// <summary>The attempt's session, started on its first step, and again after a step that closed it.</summary>
        private Held Hold(StepExecutorContext context, CancellationToken token)
        {
            var found = context.Attempt.Memory.TryGetValue(_memoryKey, out var previous) ? previous as Held : null;
            if (found is { Agent.Closed: false })
            {
                return found;
            }

            HeldSession? agent = null;
            var slot = new StepSlot(() => agent?.Cancel() ?? Task.CompletedTask);
            // A session that replaces a closed one of the same attempt keeps listing its tools, so steps that alternate tools do not restart the agent each time; this step's own win a name they share.
            var offered = new Dictionary<string, AgentTool>(
                found?.AttemptId == context.Attempt.AttemptId ? found.Offered : new Dictionary<string, AgentTool>(),
                StringComparer.Ordinal
            );
            foreach (var (name, tool) in OfferedBy(context, extra))
            {
                offered[name] = tool;
            }

            var tools = StepTools.Create(slot, context, offered);
            agent = HeldSession.Hold(
                new HoldSpec(
                    launch,
                    tools,
                    context.Attempt,
                    token,
                    title =>
                    {
                        if (slot.Active is not { } active)
                        {
                            // Run in the tail of a step that already ended: no step to fail, so no later step gets this conversation.
                            agent?.Close();
                            return;
                        }

                        active.Deny(title);
                        slot.Halt();
                    },
                    registerLogin
                )
            );
            var held = new Held
            {
                Agent = agent,
                Slot = slot,
                Tools = tools,
                Offered = offered,
                AttemptId = context.Attempt.AttemptId,
            };
            context.Attempt.Memory[_memoryKey] = held;
            return held;
        }

        /// <summary>
        /// The extension's tools and the step's own <c>agent.act</c> tools, which take a name they share, as the built-in agent's do: those of the
        /// step's platform. Upstream's <c>offeredBy</c>.
        /// </summary>
        private static Dictionary<string, AgentTool> OfferedBy(
            StepExecutorContext context,
            IReadOnlyDictionary<string, AgentTool> extra
        )
        {
            var offered = new Dictionary<string, AgentTool>(extra, StringComparer.Ordinal);
            foreach (var (name, tool) in context.Step.Tools ?? new Dictionary<string, AgentTool>())
            {
                offered[name] = tool;
            }

            return offered
                .Where(pair => pair.Value.AppliesTo(context.Target.Platform))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        }

        /// <summary>
        /// Whether the session lists each tool the step offers as the step defines it: the same <see cref="AgentTool"/> value, since the list shows
        /// its description and schema. An extension's tool counts too, for a session an earlier step's <c>agent.act</c> tool of the same name
        /// started. Upstream's <c>lists</c>.
        /// </summary>
        private static bool Lists(Held held, IReadOnlyDictionary<string, AgentTool> offered) =>
            offered.All(pair =>
                held.Offered.TryGetValue(pair.Key, out var listed) && ReferenceEquals(listed, pair.Value)
            );

        /// <summary>Refuses an <c>agent.act</c> tool an MCP server cannot list, before the step closes a session for it. Upstream's <c>checkStepTools</c>.</summary>
        private static void CheckStepTools(StepExecutorContext context)
        {
            foreach (var (name, defined) in context.Step.Tools ?? new Dictionary<string, AgentTool>())
            {
                if (!defined.AppliesTo(context.Target.Platform))
                {
                    continue;
                }

                // An executor fails a step with an agent code: a configuration problem it finds is a policy denial, as core maps one.
                if (StepTools.Unlistable(defined.InputSchema) is { } unlisted)
                {
                    throw new AgentException(
                        "POLICY_DENIED",
                        $"agent.act options.tools.{name} cannot be listed to an ACP agent: {unlisted}"
                    );
                }
            }
        }

        /// <summary>Whether <paramref name="turn"/> settles within <paramref name="grace"/>; no turn has nothing to wait for.</summary>
        private static async Task<bool> SettledAsync(Task? turn, TimeSpan grace, CancellationToken token)
        {
            if (turn is null)
            {
                return true;
            }

            try
            {
                await turn.WaitAsync(grace, token).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return false;
            }
            catch (Exception) when (turn.IsCompleted)
            {
                // A turn that failed has stopped.
                return true;
            }

            return true;
        }

        /// <summary>The message for one step: the rules on the first, then the step, what already ran, and the screen. Upstream's <c>stepMessage</c>.</summary>
        private static async Task<string> StepMessageAsync(
            ActiveStep active,
            IReadOnlyList<ServedTool> tools,
            string?[]? introduction,
            CancellationToken token
        )
        {
            var context = active.Context;
            var parts = new List<string>();
            if (introduction is not null)
            {
                parts.AddRange(introduction.Where(part => !string.IsNullOrWhiteSpace(part))!);
            }

            var step = context.Step;
            var verifyOnly = context.VerifyOnly;
            var label = verifyOnly ? "Step to verify, without acting" : "Step";
            parts.Add($"{(step.Kind == ExecutorStepKind.Assert ? "Assertion" : label)}: {step.Instruction}");
            if (verifyOnly)
            {
                parts.Add(VerifyOnly);
                if (context.ReplayedPrefix is null)
                {
                    parts.Add("No action ran in this step. Fail if the goal requires a new action or a fresh result.");
                }
            }

            if (StepTools.RecordsChecks(context))
            {
                var seen = verifyOnly ? "the current screen" : "a screen you saw after your last action";
                parts.Add(
                    $"This step is recorded for replay: with a passed verdict, send verify as complete_step describes it, written from {seen}."
                );
            }

            if (PlainParams(step.Params) is { } parameters)
            {
                parts.Add($"Parameters: {JsonSerializer.Serialize(parameters)}");
            }

            if (
                !verifyOnly
                && step.InputParams is { Count: > 0 } inputs
                && context.Target.Verbs.Contains(ExecutorVerb.Type)
            )
            {
                parts.Add(
                    $"For listed fields, fill these fresh inputs with type_param using target and the exact JSON Pointer as param: {JsonSerializer.Serialize(inputs)}"
                );
            }

            if (!verifyOnly && step.Secrets.Count > 0)
            {
                parts.Add(
                    $"Secrets to fill with type_secret, by name: {string.Join(", ", step.Secrets.Select(secret => secret.Purpose is null ? secret.Name : $"{secret.Name} ({secret.Purpose})"))}"
                );
            }

            if (StepTools.ToolsNote(active, tools) is { } toolsLine)
            {
                parts.Add(toolsLine);
            }

            if (context.Ledger != "")
            {
                parts.Add(
                    $"Steps completed so far in this test, including any replayed without you:\n{context.Ledger}"
                );
            }

            if (context.ReplayedPrefix is { } prefix)
            {
                var ranAll =
                    prefix.StopReason == ReplayHandOffReason.EndMismatch
                    && prefix.ReplayedActions.Count == prefix.TotalActions;
                var stopped = ranAll ? ReplayRanAll : ReplayStopped(prefix.StopReason);
                var judge = verifyOnly ? "Judge the current screen; do not act." : null;
                parts.Add(
                    prefix.ReplayedActions.Count == 0
                        ? $"A cached replay started this step, and no recorded action completed. {stopped} {judge ?? "Continue from the current screen."}"
                        : $"A cached replay already performed these actions for this step: {string.Join("; ", prefix.ReplayedActions)}. {stopped} {judge ?? "Continue from the current screen; do not redo them."}"
                );
                if (prefix.UncertainAction is not null)
                {
                    parts.Add(
                        $"This replayed action may have taken effect although it failed: {prefix.UncertainAction}. Check the screen before doing anything like it again."
                    );
                }
            }

            parts.Add(await StepTools.OpeningScreenAsync(active, token).ConfigureAwait(false));
            return string.Join("\n\n", parts);
        }

        /// <summary>The params without secret placeholders, which are listed by name instead.</summary>
        private static Dictionary<string, JsonElement>? PlainParams(
            IReadOnlyDictionary<string, JsonElement>? parameters
        )
        {
            var plain = parameters
                ?.Where(pair => !IsSecretPlaceholder(pair.Value))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            return plain is { Count: > 0 } ? plain : null;
        }

        /// <summary>A secret in the params, as the runner projects it: <c>{ "kind": "secret", "name", "purpose" }</c>.</summary>
        private static bool IsSecretPlaceholder(JsonElement value) =>
            value.ValueKind == JsonValueKind.Object
            && value.TryGetProperty("kind", out var kind)
            && kind.ValueKind == JsonValueKind.String
            && kind.GetString() == "secret";

        /// <summary>The verdict of a step where the agent acted with a tool of its own, which the runner neither saw nor recorded. Upstream's <c>ownToolUsed</c>.</summary>
        private static StepVerdict OwnToolUsed(string title) =>
            new(
                StepVerdictStatus.Failed,
                $"The agent ran a tool of its own without asking ({title}); only the step tools may act, so the step was stopped.",
                "POLICY_DENIED"
            );

        private static StepVerdict NoConclusion(StepExecutorContext context, TurnReport report)
        {
            // Redacted whole, before the last line is taken and cut: a value can span lines, and half a key is no longer a match.
            var written = ProviderKeys.RedactSecrets(report.Text.Trim());
            var said = Redact(context, written[(written.LastIndexOf('\n') + 1)..].TrimEnd('\r'));
            said = said.Length > 300 ? said[..300] : said;
            return new StepVerdict(
                StepVerdictStatus.Failed,
                $"The agent ended its turn ({report.StopReason}) without complete_step{(said == "" ? "" : $": {said}")}",
                "STEP_NO_CONCLUSION"
            );
        }

        private static string TurnEnd(TurnReport report) =>
            string.Join(
                '\n',
                [
                    .. report.Rejected.Count == 0
                        ? (string[])[]
                        : [$"rejected tools of the agent's own: {string.Join(", ", report.Rejected)}"],
                    .. report.Ran.Count == 0
                        ? (string[])[]
                        : [$"tools of the agent's own that ran without asking: {string.Join(", ", report.Ran)}"],
                    $"stop: {report.StopReason}",
                    report.Text,
                ]
            );

        /// <summary>Text from the agent or its process goes through the step's redactor before it reaches an error or a verdict.</summary>
        private static string Redact(StepExecutorContext context, string text) => StepTools.Redact(context, text);
    }
}
