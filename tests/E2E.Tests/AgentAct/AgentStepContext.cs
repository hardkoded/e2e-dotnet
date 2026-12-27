// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.AgentAct;

/// <summary>
/// A step context for tests that drive the built-in agent directly (upstream's <c>fakeExecutorContext</c> with the overrides those
/// tests apply): observes the screen the test gives it, offers the verbs it names, runs the one action handler it overrides and refuses
/// the rest. <c>AgentStepContextFactory.Create</c> builds one.
/// </summary>
internal sealed class AgentStepContext : StepExecutorContext
{
    private Func<bool>? _verifyOnly;

    private Func<ExecutorObservation>? _observe;

    /// <summary>The live answer of <see cref="StepExecutorContext.VerifyOnly"/> when set (upstream's <c>get verifyOnly()</c>).</summary>
    public Func<bool>? VerifyOnlyWhen
    {
        init => _verifyOnly = value;
    }

    /// <summary>The screen every observation reads when set (upstream's <c>observe</c> override).</summary>
    public Func<ExecutorObservation>? ScreenWhen
    {
        init => _observe = value;
    }

    protected override bool VerifyOnlyNow() => _verifyOnly?.Invoke() ?? base.VerifyOnlyNow();

    public override Task<ExecutorObservation> ObserveAsync(
        ExecutorObserveOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _observe is { } observe ? Task.FromResult(observe()) : base.ObserveAsync(options, cancellationToken);
}

internal static class AgentStepContextFactory
{
    /// <summary>
    /// Builds a <see cref="AgentStepContext"/> for an act step. <paramref name="verbs"/> are the target's verbs (every verb when null),
    /// <paramref name="action"/> handles the one action a test lets run (such as <c>TapAsync</c>) and <paramref name="observe"/> returns the
    /// screen.
    /// </summary>
    public static AgentStepContext Create(
        IReadOnlySet<ExecutorVerb>? verbs = null,
        IReadOnlyDictionary<string, AgentTool>? tools = null,
        IReadOnlyList<ExecutorSecret>? secrets = null,
        Func<ExecutorObservation>? observe = null,
        Func<string, object?[], Task>? action = null,
        RecordChecksDelegate? recordChecks = null,
        Func<bool>? verifyOnly = null,
        IAgentModel? model = null,
        int maxActions = 25,
        int maxModelCalls = 25
    )
    {
        var offered = verbs ?? new HashSet<ExecutorVerb>(Enum.GetValues<ExecutorVerb>());
        var capabilities = EngineCapabilities.Observation | EngineCapabilities.Actions;
        if (offered.Contains(ExecutorVerb.PressKey) || offered.Contains(ExecutorVerb.TypeText))
        {
            capabilities |= EngineCapabilities.Keyboard;
        }

        if (
            offered.Contains(ExecutorVerb.Scroll)
            || offered.Contains(ExecutorVerb.ScrollTo)
            || offered.Contains(ExecutorVerb.ScrollUntil)
        )
        {
            capabilities |= EngineCapabilities.Scroll;
        }

        if (offered.Contains(ExecutorVerb.Upload))
        {
            capabilities |= EngineCapabilities.Upload;
        }

        if (offered.Contains(ExecutorVerb.Back))
        {
            capabilities |= EngineCapabilities.History;
        }

        if (offered.Contains(ExecutorVerb.Resize))
        {
            capabilities |= EngineCapabilities.Resize;
        }

        if (offered.Contains(ExecutorVerb.SwitchTab))
        {
            capabilities |= EngineCapabilities.SwitchTab;
        }

        if (offered.Contains(ExecutorVerb.CloseTab))
        {
            capabilities |= EngineCapabilities.CloseTab;
        }

        // The locator and pointer kinds the offered verbs unlock (ActContext.VerbsOf derives the grammar from them).
        var actionKinds = new HashSet<string>(StringComparer.Ordinal);
        var pointerKinds = new HashSet<string>(StringComparer.Ordinal);
        if (offered.Contains(ExecutorVerb.Tap))
        {
            actionKinds.Add("tap");
        }

        if (offered.Contains(ExecutorVerb.DoubleTap))
        {
            actionKinds.Add("doubleTap");
        }

        if (offered.Contains(ExecutorVerb.Type) || offered.Contains(ExecutorVerb.TypeSecret))
        {
            actionKinds.Add("fill");
        }

        if (offered.Contains(ExecutorVerb.Clear))
        {
            actionKinds.Add("clear");
        }

        if (offered.Contains(ExecutorVerb.Press))
        {
            actionKinds.Add("press");
        }

        if (offered.Contains(ExecutorVerb.Select))
        {
            actionKinds.Add("selectOption");
        }

        if (offered.Contains(ExecutorVerb.Check))
        {
            actionKinds.Add("check");
            actionKinds.Add("uncheck");
        }

        if (offered.Contains(ExecutorVerb.TapAt))
        {
            actionKinds.Add("tap");
            pointerKinds.Add("tap");
        }

        if (offered.Contains(ExecutorVerb.HoverAt))
        {
            actionKinds.Add("hover");
            pointerKinds.Add("hover");
        }

        if (offered.Contains(ExecutorVerb.DragAt))
        {
            actionKinds.Add("dragTo");
            pointerKinds.Add("dragTo");
        }

        if (offered.Contains(ExecutorVerb.SwipeAt))
        {
            actionKinds.Add("swipeTo");
            pointerKinds.Add("swipeTo");
        }

        var scope = new AttemptScope
        {
            Target = new FixedTarget(pointerKinds, observe),
            Agents = new Dictionary<string, ResolvedAgent>(),
            Cache = null,
            CacheEnabled = false,
            TestTitle = "test",
            EnginePlatform = "web",
            EngineCapabilities = capabilities,
            ActionKinds = actionKinds,
        };
        var budget = new global::E2E.StepAccounting(maxActions, maxModelCalls);
        var feed = new ObservationFeed(scope.Target, TimeProvider.System) { Scope = scope, Accounting = budget };
        var proxy = DispatchProxy.Create<IExecutorActions, ActionsProxy>();
        ((ActionsProxy)(object)proxy).Run = action;
        return new AgentStepContext
        {
            Step = new ExecutorStep
            {
                Kind = ExecutorStepKind.Act,
                Index = 0,
                Instruction = "exercise the vocabulary",
                Secrets = secrets ?? [],
                Tools = tools,
            },
            Attempt = scope.ToExecutorAttempt(),
            Target = new ExecutorTargetInfo
            {
                Name = "web",
                Platform = "web",
                Verbs = offered,
                TapModifiers = false,
            },
            Budgets = budget,
            Actions = proxy,
            Host = new ActHost(scope, feed, budget, null),
            RecordChecks = recordChecks,
            VerifyOnlyWhen = verifyOnly,
            ScreenWhen = observe,
            Model = model,
        };
    }

    private class ActionsProxy : DispatchProxy
    {
        public Func<string, object?[], Task>? Run { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var name = targetMethod!.Name;
            try
            {
                if (targetMethod.ReturnType != typeof(Task))
                {
                    throw new NotSupportedException(name);
                }

                return Run is { } run
                    ? run(name, args ?? [])
                    : throw new InvalidOperationException(name + " must not run in this test");
            }
            catch (Exception ex) when (ex is not NotSupportedException)
            {
                return Task.FromException(ex);
            }
        }
    }

    private sealed class FixedTarget(IReadOnlySet<string> pointerActions, Func<ExecutorObservation>? observe)
        : ITargetSession
    {
        public IReadOnlySet<string> Verbs => new HashSet<string>();

        public IReadOnlySet<string> Actions => new HashSet<string>();

        public IReadOnlySet<string> PointerActions => pointerActions;

        public bool TapModifiers => false;

        public bool ReportsLogs => false;

        public bool ReportsErrors => false;

        public bool MeasuresViewport => false;

        public ISessionKeyboard Keyboard => throw new NotSupportedException();

        public ISessionApp App => throw new NotSupportedException();

        public ISessionWindows Windows => throw new NotSupportedException();

        public ISessionArtifacts Artifacts => throw new NotSupportedException();

        public global::E2E.Engine.AppLogRoute AppLog => throw new NotSupportedException();

        public ScreenRoute Screens => throw new NotSupportedException();

        public global::E2E.Engine.EnvironmentFacts Environment => new();

        public Func<OperationContext, Task<EngineStorageData>>? CaptureState => null;

        public Func<EngineStorageData, OperationContext, Task>? RestoreState => null;

        public Task<SessionObservation> ObserveAsync(OperationContext operation, ObserveOptions? options = null)
        {
            var text = observe?.Invoke().Text ?? "#n1 button \"Peek\"";
            var nodes = NodesOf(text);
            return Task.FromResult(
                new SessionObservation
                {
                    Kind = "semantic",
                    Root = new NodeRef("root", "1"),
                    Revision = "1",
                    CapturedAt = "2026-01-01T00:00:00.000Z",
                    Viewport = new ViewportSize { Width = 800, Height = 600 },
                    Redaction = new ObservationRedaction(0, 0),
                    Tree = new SemanticNode(new NodeRef("root", "1"), Role: "root", Children: nodes),
                }
            );
        }

        private static List<SemanticNode> NodesOf(string text)
        {
            var nodes = new List<SemanticNode>();
            foreach (var line in text.Split('\n'))
            {
                var match = Regex.Match(
                    line,
                    @"^\s*#(?<id>\S+)\s+(?<role>\S+)(?:\s+""(?<name>[^""]*)""(?:\s+(?:text=)?""(?<text>[^""]*)""(?:\s+value=""[^""]*"")?)?)?"
                );
                if (!match.Success)
                {
                    continue;
                }

                nodes.Add(
                    new SemanticNode(
                        new NodeRef(match.Groups["id"].Value, ""),
                        Role: match.Groups["role"].Value,
                        Name: match.Groups["name"].Success ? match.Groups["name"].Value : null,
                        Text: match.Groups["text"].Success ? match.Groups["text"].Value : null
                    )
                );
            }

            return nodes;
        }

        public Task<IReadOnlyList<SemanticNode>> LocateNodesAsync(
            LocatorExpression expression,
            OperationContext operation
        ) => throw new NotSupportedException();

        public Task<global::E2E.Engine.ViewportIntersection> ViewportIntersectionAsync(
            NodeRef reference,
            OperationContext operation
        ) => throw new NotSupportedException();

        public Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext operation) =>
            throw new NotSupportedException();

        public Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext operation) =>
            throw new NotSupportedException();

        public Task<NodeRef> RootRefAsync(OperationContext operation) => throw new NotSupportedException();

        public Task PerformAtAsync(Point point, PointerAction action, OperationContext operation) =>
            throw new NotSupportedException();

        public Task SettleAsync(OperationContext operation) => Task.CompletedTask;

        public void ThrowPending() { }

        public Task CloseAsync(OperationContext operation) => Task.CompletedTask;
    }
}
