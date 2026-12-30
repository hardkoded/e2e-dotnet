// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.ExceptionServices;
using E2E.Engine;

namespace E2E;

/// <summary>
/// What an engine adds to one core object (<see cref="EngineMembersSpec.Context"/> to the <c>context</c>, <see cref="EngineMembersSpec.Screen"/> to a
/// screen): built from the declared factory on first read, over the attempt, and kept. Upstream's <c>addMembers</c> (<c>run/context.ts</c>) copies the
/// members onto the core object; a C# object takes none at run time, so <see cref="Context.Members{T}"/> and <see cref="Screen.Members{T}"/> read them as the
/// type the engine declares.
/// </summary>
internal sealed class EngineMembers(string what, Delegate? factory, Func<EngineFixtureContext> context)
{
    /// <summary>What the engine does to the screen's keyboard (<see cref="EngineExtension.Keyboard"/>); null for a screen it leaves alone.</summary>
    internal Func<Keyboard, Keyboard>? KeyboardHook { get; init; }

    private readonly object _gate = new();
    private Func<object?>? _extended;
    private object? _built;

    /// <summary>
    /// The members an engine's <see cref="EngineSessionHandle.Extend"/> adds (<see cref="EngineExtension.Context"/>, or what <see cref="EngineExtension.Screen"/>
    /// builds for one screen), read from <paramref name="extended"/> on first read and kept: null is a target whose engine adds none, which
    /// <see cref="Get{T}"/> refuses as <see cref="None"/> does. Upstream's <c>addMembers</c> reads the extension on first access too.
    /// </summary>
    public static EngineMembers Extended(
        string what,
        Func<object?> extended,
        Func<Keyboard, Keyboard>? keyboardHook = null
    ) =>
        new(what, null, () => throw new InvalidOperationException())
        {
            _extended = extended,
            KeyboardHook = keyboardHook,
        };

    /// <summary>What a core object has where the engine adds no members: every read is <c>UNSUPPORTED_CAPABILITY</c>.</summary>
    public static EngineMembers None(string what) => new(what, null, () => throw new InvalidOperationException());

    /// <summary>Runs the engine's <see cref="EngineSessionHandle.Extend"/> and keeps what it adds here, if anything.</summary>
    public void Read()
    {
        lock (_gate)
        {
            _built ??= _extended?.Invoke();
        }
    }

    /// <summary>The members as <typeparamref name="T"/>, built on first read. <paramref name="api"/> names the call for the error.</summary>
    public T Get<T>(string api)
        where T : class
    {
        if (factory is null && _extended is null)
        {
            throw new TestException("UNSUPPORTED_CAPABILITY", $"{api}: this target's engine adds no members to {what}");
        }

        object built;
        lock (_gate)
        {
            _built ??= _extended is null
                ? Build()
                : _extended()
                    ?? throw new TestException(
                        "UNSUPPORTED_CAPABILITY",
                        $"{api}: this target's engine adds no members to {what}"
                    );
            built = _built;
        }

        return built as T
            ?? throw new TestException(
                "INVALID_ARGUMENT",
                $"{api}: the engine's {what} members are {built.GetType().Name}, not {typeof(T).Name}"
            );
    }

    private object Build()
    {
        object? made;
        try
        {
            made = factory!.DynamicInvoke(context());
        }
        catch (TargetInvocationException invocation) when (invocation.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(invocation.InnerException).Throw();
            throw;
        }

        return made
            ?? throw new ConfigurationException("INVALID_CONFIG", $"the engine's {what} members must be an object");
    }
}
