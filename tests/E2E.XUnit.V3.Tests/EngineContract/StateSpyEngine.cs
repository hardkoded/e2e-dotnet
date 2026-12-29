// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.XUnit.V3.Tests.EngineContract;

/// <summary>
/// The stand-in for upstream's <c>createFakeEngine({ state })</c>: the web engine, with the state hooks recorded and, when asked, hidden
/// or failing. The engine runs for real, so a saved state is a real browser state.
/// </summary>
internal sealed class StateSpyEngine(bool state = true, bool failRestore = false)
{
    public List<EngineStorageData> Captured { get; } = [];

    public List<EngineStorageData> Restored { get; } = [];

    public int Started;

    public int Ended;

    /// <summary>The web engine with its handles spied on. One instance, since core keys what it prepared on the engine.</summary>
    public Engine<WebResource> Engine => field ??= Spy(WebEngine.Create(new WebEngineOptions()));

    private Engine<WebResource> Spy(Engine<WebResource> inner) =>
        inner with
        {
            Start = async options =>
            {
                var worker = await inner.Start!(options).ConfigureAwait(false);
                return new EngineWorker
                {
                    Open = async open =>
                    {
                        var handle = await worker.Open(open).ConfigureAwait(false);
                        Interlocked.Increment(ref Started);
                        return Spy(handle);
                    },
                    Dispose = worker.Dispose,
                };
            },
        };

    private EngineSessionHandle Spy(EngineSessionHandle handle) =>
        handle with
        {
            Storage = state ? Spy(handle.Storage!) : null,
            Dispose = options =>
            {
                Interlocked.Increment(ref Ended);
                return handle.Dispose!(options);
            },
        };

    private EngineStorage Spy(EngineStorage storage) =>
        new()
        {
            Get = async call =>
            {
                var captured = await storage.Get!(call).ConfigureAwait(false);
                Captured.Add(captured);
                return captured;
            },
            Set = (restoring, call) =>
            {
                Restored.Add(restoring);
                return failRestore
                    ? Task.FromException(new EngineException("ENGINE_FAILURE", "cannot seed storage"))
                    : storage.Set!(restoring, call);
            },
        };
}
