// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>A task a test resolves itself. Upstream's <c>deferred</c>.</summary>
internal sealed class Deferred<T>
{
    private readonly TaskCompletionSource<T> _source = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<T> Promise => _source.Task;

    public void Resolve(T value) => _source.TrySetResult(value);
}

/// <summary>Upstream's <c>Deferred</c> for <c>void</c>.</summary>
internal sealed class Deferred
{
    private readonly TaskCompletionSource _source = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Promise => _source.Task;

    public void Resolve() => _source.TrySetResult();
}

/// <summary>.NET-only: the <see cref="EngineStepFactory"/> a test hands an engine extension. Upstream's <c>stepFactory</c>.</summary>
internal sealed class TestStepFactory : EngineStepFactory
{
    private readonly Func<EngineCall> _call;

    public TestStepFactory(Func<EngineCall>? call = null) => _call = call ?? (() => Harness.TestCall());

    public override Func<Task<TResult>> Step<TResult>(EngineStepOptions options, Func<EngineCall, Task<TResult>> run) =>
        () => run(_call());

    public override Func<T1, Task<TResult>> Step<T1, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, Task<TResult>> run
    ) => first => run(_call(), first);

    public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, T2, Task<TResult>> run
    ) => (first, second) => run(_call(), first, second);
}

/// <summary>Upstream's <c>recordedExtensions</c>: the extension members, with the step options of each call recorded.</summary>
internal sealed class RecordedExtensions
{
    private readonly Dictionary<string, EngineStepOptions> _steps = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, EngineStepOptions> Steps => _steps;

    public string? LabelOf(string name, params object?[] args) =>
        _steps.TryGetValue(name, out var options) ? options.Label?.Invoke(args) : null;

    public Device ContextFor(Harness h, Func<EngineCall>? callFor = null) => ContextOn(h.Handle, Recorder(callFor));

    public MobileScreenMembers ScreenFor(Harness h, Func<EngineCall>? callFor = null) => ScreenFor(h.Handle, callFor);

    public MobileApp AppFor(Harness h) => AppFor(h.Handle);

    public Device ContextOn(EngineSessionHandle handle, EngineStepFactory? step = null)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return (Device)handle.Extend!(step ?? Recorder(null), EngineHelpers.UnreadScreen()).Context!;
    }

    public MobileScreenMembers ScreenFor(EngineSessionHandle handle, Func<EngineCall>? callFor = null)
    {
        ArgumentNullException.ThrowIfNull(handle);
        var step = Recorder(callFor);
        var screen = EngineHelpers.UnreadScreen();
        var extension = handle.Extend!(step, screen);
        return (MobileScreenMembers)extension.Screen!(screen, new EngineScreen("first", "", false, true), step);
    }

    public MobileApp AppFor(EngineSessionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return (MobileApp)handle.Extend!(Recorder(null), EngineHelpers.UnreadScreen()).App!;
    }

    private TestRecorder Recorder(Func<EngineCall>? callFor) => new(_steps, callFor);

    private sealed class TestRecorder(Dictionary<string, EngineStepOptions> steps, Func<EngineCall>? callFor)
        : EngineStepFactory
    {
        private readonly Func<EngineCall> _call = callFor ?? (() => Harness.TestCall());

        public override Func<Task<TResult>> Step<TResult>(
            EngineStepOptions options,
            Func<EngineCall, Task<TResult>> run
        ) =>
            () =>
            {
                steps[options.Name] = options;
                return run(_call());
            };

        public override Func<T1, Task<TResult>> Step<T1, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, Task<TResult>> run
        ) =>
            first =>
            {
                steps[options.Name] = options;
                return run(_call(), first);
            };

        public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, T2, Task<TResult>> run
        ) =>
            (first, second) =>
            {
                steps[options.Name] = options;
                return run(_call(), first, second);
            };
    }
}

/// <summary>.NET-only: the shared helpers of the engine tests. Upstream's <c>helpers/engine.ts</c>.</summary>
internal static class EngineHelpers
{
    /// <summary>Upstream's <c>UNREAD_SCREEN</c>: a screen no extension member calls through.</summary>
    public static E2E.Screen UnreadScreen() => (E2E.Screen)RuntimeHelpers.GetUninitializedObject(typeof(E2E.Screen));

    public static Device ContextOn(EngineSessionHandle handle, EngineStepFactory? step = null) =>
        new RecordedExtensions().ContextOn(handle, step);

    public static MobileKeyboard KeyboardOn(EngineSessionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        var step = new TestStepFactory();
        var screen = UnreadScreen();
        var core = (E2E.Keyboard)RuntimeHelpers.GetUninitializedObject(typeof(E2E.Keyboard));
        return (MobileKeyboard)
            handle.Extend!(step, screen).Keyboard!(core, new EngineScreen("first", "", false, true), step);
    }

    /// <summary>Upstream's <c>remoteTool</c>: one press through the <c>tv_remote</c> agent tool.</summary>
    public static Task<string> RemoteTool(Harness h, string key) =>
        MobileTools
            .TvTools(h.Engine)["tv_remote"]
            .ExecuteAsync(new JsonObject { ["key"] = key }, CancellationToken.None);

    public static async Task<SemanticNode> Observed(Harness h, string name)
    {
        var snapshot = await h.Handle.Observe!(null, Harness.Operation()).ConfigureAwait(false);
        return Named(snapshot.Root, name);
    }

    public static SemanticNode Named(SemanticNode root, string name)
    {
        foreach (var node in Walk(root))
        {
            if (node.Name == name)
            {
                return node;
            }
        }

        throw new InvalidOperationException($"no node named {name}");
    }

    public static IEnumerable<SemanticNode> Walk(SemanticNode root)
    {
        foreach (var node in root.Children ?? [])
        {
            yield return node;
            foreach (var inner in Walk(node))
            {
                yield return inner;
            }
        }
    }

    public static async Task<SemanticNode> ScreenRootOf(Harness h) =>
        (await h.Handle.Observe!(null, Harness.Operation()).ConfigureAwait(false)).Root;

    public static LocatorExpression TestIdQuery(string value) =>
        new()
        {
            Kind = "testid",
            Value = TextMatch.FromString(value),
            Exact = true,
        };

    public static async Task SleepAsync(int ms, CancellationToken signal = default) =>
        await Task.Delay(TimeSpan.FromMilliseconds(ms), signal).ConfigureAwait(false);

    public static Func<string, MobileNavigateOptions?, Task> NavigatorFor(Harness h) =>
        (url, options) =>
            h.Handle.Navigate!(
                new EngineNavigateOptions(url, options),
                new EngineCall(CancellationToken.None, TimeSpan.FromSeconds(30), OperationOrigin.Test)
            );
}
