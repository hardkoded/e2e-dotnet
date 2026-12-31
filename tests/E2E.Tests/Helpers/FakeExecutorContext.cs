// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.Helpers;

/// <summary>
/// Upstream's <c>fakeExecutorContext</c> (<c>tests/helpers/fake-executor-context.ts</c>): a step context whose actions refuse to run, so a test
/// overrides the one it exercises with <see cref="FakeExecutorContext.On"/>. Every verb a test does not override is recorded in
/// <see cref="FakeExecutorContext.Dispatched"/> and throws <c>"&lt;verb&gt; must not run in this test"</c>. The screen is the one
/// <see cref="FakeExecutorContext.Screen"/> reads, the stand-in for upstream's <c>observe</c> override.
/// </summary>
internal sealed class FakeExecutorContext
{
    private readonly Dictionary<string, Func<object?[], Task>> _overrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<object?[], object>> _answers = new(StringComparer.Ordinal);
    private readonly List<string> _dispatched = [];

    private FakeExecutorContext(
        IReadOnlySet<ExecutorVerb> verbs,
        bool tapModifiers,
        IReadOnlyList<ExecutorSecret> secrets,
        Func<SessionObservation>? observe
    )
    {
        var proxy = DispatchProxy.Create<IExecutorActions, ActionsProxy>();
        ((ActionsProxy)(object)proxy).Owner = this;
        var capabilities = EngineCapabilities.Observation | EngineCapabilities.Actions;
        if (verbs.Contains(ExecutorVerb.PressKey) || verbs.Contains(ExecutorVerb.TypeText))
        {
            capabilities |= EngineCapabilities.Keyboard;
        }

        var declared = observe is not null;
        var target = new FakeTarget(
            observe ?? (() => Screen),
            declared && verbs.Contains(ExecutorVerb.TapAt) ? ["tap"] : []
        );
        var scope = new AttemptScope
        {
            Target = target,
            // A test that gives a screen reads its tools from the verbs, so the scope declares the action kinds behind them.
            ActionKinds = declared
                ?
                [
                    .. verbs.Contains(ExecutorVerb.Tap) ? ["tap"] : Array.Empty<string>(),
                    .. verbs.Contains(ExecutorVerb.Type) ? ["fill"] : Array.Empty<string>(),
                ]
                : null,
            Agents = new Dictionary<string, ResolvedAgent>(),
            Cache = null,
            CacheEnabled = false,
            TestTitle = "test",
            EnginePlatform = "web",
            EngineCapabilities = capabilities,
        };
        var budget = new global::E2E.StepAccounting(25, 25);
        var feed = new ObservationFeed(scope.Target, TimeProvider.System) { Scope = scope, Accounting = budget };
        Context = new StepExecutorContext
        {
            Step = new ExecutorStep
            {
                Kind = ExecutorStepKind.Act,
                Index = 0,
                Instruction = "exercise the vocabulary",
                Secrets = secrets,
            },
            Attempt = scope.ToExecutorAttempt(),
            Target = new ExecutorTargetInfo
            {
                Name = "web",
                Platform = "web",
                Verbs = verbs,
                TapModifiers = tapModifiers,
            },
            Budgets = budget,
            Actions = proxy,
            Host = new ActHost(scope, feed, budget, null),
        };
    }

    /// <summary>The context to hand to <see cref="AgentTools.CreateGrammarTools"/>.</summary>
    public StepExecutorContext Context { get; }

    /// <summary>The verbs that ran with no override (upstream's <c>dispatched</c>).</summary>
    public IReadOnlyList<string> Dispatched
    {
        get
        {
            lock (_dispatched)
            {
                return [.. _dispatched];
            }
        }
    }

    /// <summary>The screen every observation reads (upstream's <c>observe</c> override): a revision, no text, and an 800 by 600 viewport.</summary>
    public static SessionObservation Screen { get; } =
        new()
        {
            Kind = "semantic",
            Root = new NodeRef("root", "1"),
            Revision = "1",
            CapturedAt = "2026-01-01T00:00:00.000Z",
            Viewport = new ViewportSize { Width = 800, Height = 600 },
            Redaction = new ObservationRedaction(0, 0),
            Tree = new SemanticNode(new NodeRef("root", "1"), Role: "root", Children: []),
        };

    /// <summary>
    /// Upstream's <c>fakeExecutorContext(options)</c>. <paramref name="verbs"/> are the verbs the target offers (every verb when null),
    /// <paramref name="tapModifiers"/> and <paramref name="secrets"/> the target's and the step's own.
    /// </summary>
    public static FakeExecutorContext Create(
        IReadOnlySet<ExecutorVerb>? verbs = null,
        bool tapModifiers = false,
        IReadOnlyList<ExecutorSecret>? secrets = null,
        Func<SessionObservation>? observe = null
    ) =>
        new(
            verbs ?? new HashSet<ExecutorVerb>(Enum.GetValues<ExecutorVerb>()),
            tapModifiers,
            secrets ?? [new ExecutorSecret("admin", "password")],
            observe
        );

    /// <summary>
    /// Overrides one verb of the actions (upstream's <c>{ ...context.actions, pressKey }</c>), such as <c>PressKeyAsync</c>. The handler gets
    /// the call's arguments.
    /// </summary>
    public FakeExecutorContext On(string verb, Func<object?[], Task> handler)
    {
        _overrides[verb] = handler;
        return this;
    }

    /// <summary>Overrides one verb that answers with a value, such as <c>HitTestAsync</c>: the handler returns its task.</summary>
    public FakeExecutorContext Answers(string verb, Func<object?[], object> handler)
    {
        _answers[verb] = handler;
        return this;
    }

    private Task Run(string verb, object?[] arguments)
    {
        if (_overrides.TryGetValue(verb, out var handler))
        {
            return handler(arguments);
        }

        lock (_dispatched)
        {
            _dispatched.Add(verb);
        }

        throw new InvalidOperationException(verb + " must not run in this test");
    }

    private class ActionsProxy : DispatchProxy
    {
        public FakeExecutorContext Owner { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var name = targetMethod!.Name;
            if (Owner._answers.TryGetValue(name, out var answer))
            {
                return answer(args ?? []);
            }

            try
            {
                return targetMethod.ReturnType == typeof(Task)
                    ? Owner.Run(name, args ?? [])
                    : throw new NotSupportedException(name);
            }
            catch (Exception ex) when (ex is not NotSupportedException)
            {
                return Task.FromException(ex);
            }
        }
    }

    private sealed class FakeTarget(Func<SessionObservation> screen, IReadOnlyList<string> pointerKinds)
        : ITargetSession
    {
        public IReadOnlySet<string> Verbs => new HashSet<string>();

        public IReadOnlySet<string> Actions => new HashSet<string>();

        public IReadOnlySet<string> PointerActions => new HashSet<string>(pointerKinds);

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

        public Task<SessionObservation> ObserveAsync(OperationContext operation, ObserveOptions? options = null) =>
            Task.FromResult(screen());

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
