// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// .NET-only test helper (#4449): a wrapping fake declares its changed session-handle hooks over the handle the inner
/// <see cref="Engine{TWorkerData}"/> opens, as upstream's <c>defineEngine({ ...inner, observe })</c> does, instead of
/// restating every hook the inner engine declared.
/// </summary>
internal static class EngineDefinitionWrap
{
    /// <summary>The engine over <paramref name="inner"/> whose every opened handle <paramref name="modify"/> rewrites.</summary>
    public static Engine<object> Wrap(Engine<object> inner, Func<EngineSessionHandle, EngineSessionHandle> modify)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(modify);
        return inner with
        {
            Sibling = inner.Sibling is { } sibling ? () => Wrap(sibling(), modify) : null,
            Start = inner.Start is { } start
                ? async options =>
                {
                    var worker = await start(options).ConfigureAwait(false);
                    return new EngineWorker
                    {
                        Open = async open => modify(await worker.Open(open).ConfigureAwait(false)),
                        Dispose = worker.Dispose,
                    };
                }
                : null,
        };
    }
}
