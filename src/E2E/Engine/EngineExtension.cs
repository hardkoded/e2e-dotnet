// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// A step's budget (upstream's <c>EngineStepBudget</c>, <c>engine/index.ts</c>): the harness's action, assertion, or test timeout, a number of
/// milliseconds, or none when the step owns its deadline. .NET-only shape: TypeScript writes the union inline.
/// </summary>
public abstract record EngineStepBudget
{
    /// <summary>The harness's action timeout. The default.</summary>
    public static EngineStepBudget Action { get; } = new HarnessBudget("action");

    /// <summary>The harness's assertion timeout.</summary>
    public static EngineStepBudget Assertion { get; } = new HarnessBudget("assertion");

    /// <summary>The lifecycle timeout (<c>launch({ timeout })</c> or the config's <c>timeout</c>), capped by the test.</summary>
    public static EngineStepBudget Lifecycle { get; } = new HarnessBudget("lifecycle");

    /// <summary>The navigation timeout, which is the lifecycle timeout where none is set; capped by the test.</summary>
    public static EngineStepBudget Navigation { get; } = new HarnessBudget("navigation");

    /// <summary>The test's own timeout, for a step whose arguments ask for time on top of the action (a paced <c>keyboard.type</c>).
    /// 'test' is the time left in the test, or the action timeout in a session with no deadline, such as one from <c>launch()</c>.</summary>
    public static EngineStepBudget Test { get; } = new HarnessBudget("test");

    /// <summary>The step owns its deadline (upstream's <c>false</c>).</summary>
    public static EngineStepBudget None { get; } = new HarnessBudget("none");

    /// <summary>A number of milliseconds.</summary>
    public static EngineStepBudget Of(TimeSpan timeout) => new FixedBudget(timeout);

    /// <summary>One of the harness's budgets, by name.</summary>
    public sealed record HarnessBudget(string Name) : EngineStepBudget;

    /// <summary>A fixed time.</summary>
    public sealed record FixedBudget(TimeSpan Timeout) : EngineStepBudget;
}

/// <summary>What a successful step records as its viewport: positive integer dimensions and a finite positive scale.</summary>
public sealed record EngineStepViewport(int Width, int Height, double Scale);

/// <summary>
/// How one step <see cref="EngineStepFactory"/> builds is recorded and budgeted (upstream's <c>EngineStepOptions</c>). .NET-only shape: the
/// callbacks take the step's arguments as an array, since C# has no variadic generics.
/// </summary>
public sealed record EngineStepOptions
{
    /// <summary>The step's API name in reports and traces, such as <c>context.goto</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Whether the step is an assertion; a resource by default.</summary>
    public bool Assertion { get; init; }

    /// <summary>The step's label in reports and traces.</summary>
    public Func<object?[], string>? Label { get; init; }

    /// <summary>Read at invocation. A successful step records positive integer dimensions and a finite positive scale.</summary>
    public Func<object?[], EngineStepViewport?>? Viewport { get; init; }

    /// <summary>The step's budget, read at invocation: null is the action timeout.</summary>
    public Func<object?[], EngineStepBudget?>? Timeout { get; init; }

    /// <summary>The step verifies something; assertions do by default.</summary>
    public bool? Verifies { get; init; }
}

/// <summary>
/// The step builder <see cref="EngineSessionHandle.Extend"/> and <see cref="EngineExtension.Screen"/> receive, bound to one handle (and screen).
/// The function it returns records one step per call, resolves its budget, and passes <c>run</c> the <see cref="EngineCall"/> first. Upstream's
/// <c>EngineStepFactory</c>. .NET-only shape: an overload per argument count, since C# has no variadic generics.
/// </summary>
public abstract class EngineStepFactory
{
    /// <summary>A step without arguments.</summary>
    public abstract Func<Task<TResult>> Step<TResult>(EngineStepOptions options, Func<EngineCall, Task<TResult>> run);

    /// <summary>A step of one argument.</summary>
    public abstract Func<T1, Task<TResult>> Step<T1, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, Task<TResult>> run
    );

    /// <summary>A step of two arguments.</summary>
    public abstract Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, T2, Task<TResult>> run
    );
}

/// <summary>
/// What <see cref="EngineSessionHandle.Extend"/> returns (upstream's <c>EngineExtension</c>, <c>engine/index.ts</c>): the platform-specific test
/// APIs and agent tools an engine builds over its handle. .NET-only shape: the members TypeScript copies flat onto <c>context</c> and the
/// facts <c>context.metadata</c> reads are objects the harness reads as <c>context.Members&lt;T&gt;()</c> and <c>context.Metadata&lt;T&gt;()</c>.
/// </summary>
public sealed record EngineExtension
{
    /// <summary>
    /// What the engine adds to the test's <c>context</c>, read as <c>context.Members&lt;T&gt;()</c>. Upstream copies these members onto the context and
    /// refuses one named like a core one (<c>INVALID_CONFIG</c>, also on a launched context, which it then opens nothing for); a C# object takes no
    /// members at run time, so a member named like a core one sits on this object of its own and shadows nothing, and no check refuses it (#3683).
    /// An expectation surface attached with <see cref="EngineExtend.Expectable{T}"/> comes along, so <c>expect(context)</c> reaches it.
    /// </summary>
    public object? Context { get; init; }

    /// <summary>
    /// What <c>context.metadata</c> reads: facts about what the context runs on, such as a browser and its version. Properties are read on each
    /// access, so a fact the engine learns late is current.
    /// </summary>
    public object? Metadata { get; init; }

    /// <summary>
    /// What the engine adds to the test's <c>app</c> (upstream's <c>app</c>, copied onto <c>app</c> by <c>createApp(..., extension()?.app)</c>). .NET-only
    /// shape: <c>app.Members&lt;T&gt;()</c> reads it, as <see cref="Context"/> is read by <c>context.Members&lt;T&gt;()</c>.
    /// </summary>
    public object? App { get; init; }

    /// <summary>
    /// Builds each screen's <c>screen.Keyboard</c> from core's (upstream's <c>keyboard</c>, applied by <c>engineScreenExtender</c>): the function
    /// receives the core <see cref="E2E.Keyboard"/>, the screen it belongs to, and that screen's <see cref="EngineStepFactory"/>, and returns the
    /// keyboard the screen exposes. Subclass <see cref="E2E.Keyboard"/> over the core one to change or add a key. Requires
    /// <see cref="EngineSessionHandle.Screens"/> where the engine addresses screens.
    /// </summary>
    public Func<Keyboard, EngineScreen, EngineStepFactory, Keyboard>? Keyboard { get; init; }

    /// <summary>
    /// Members of each screen of the handle, built once per screen. The <see cref="EngineStepFactory"/> there is bound to that screen's id.
    /// Requires <see cref="EngineSessionHandle.Screens"/>. The context's own screen gets <see cref="EngineScreen.Id"/>
    /// <see cref="OperationContext.FirstScreen"/>, with <see cref="EngineScreen.First"/> set.
    /// </summary>
    public Func<Screen, EngineScreen, EngineStepFactory, object>? Screen { get; init; }

    /// <summary>
    /// Platform-specific tools offered to the agent beside the built-in grammar, by the name the model calls each one. A name a configured agent
    /// tool holds too is <c>INVALID_CONFIG</c>.
    /// </summary>
    public IReadOnlyDictionary<string, AgentTool>? AgentTools { get; init; }

    /// <summary>
    /// The deprecated top-level fixtures the engine keeps for tests written before its members moved onto <c>context</c>: <c>browser</c>,
    /// <c>device</c>, <c>electron</c>, or <c>desktop</c> (<see cref="EngineResults.DeprecatedContextAliases"/>). A new engine declares none.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Aliases { get; init; }
}
