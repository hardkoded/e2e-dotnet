// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests;

/// <summary>
/// The engine a harness drives: the runtime over a scripted client and the v2 engine built over it, as upstream's <c>helpers/harness.ts</c>
/// holds <c>h.runtime</c> and <c>h.engine</c>.
/// </summary>
internal sealed class TestEngine
{
    public TestEngine(
        MobileOptions options,
        DeviceClientFactory createClient,
        Func<CancellationToken, Task>? startDaemon = null
    )
    {
        Runtime = new MobileRuntime(options, createClient, startDaemon);
        Definition = MobileEngine.BuildEngine(Runtime);
    }

    public TestEngine(MobileOptions options)
        : this(options, MobileRuntime.ClientsOf(options)) { }

    public MobileRuntime Runtime { get; }

    /// <summary>Upstream's <c>h.engine</c>.</summary>
    public Engine<MobileResource> Definition { get; }

    public MobileOptions Options => Runtime.Options;

    public DevicePool Pool => Runtime.Pool;

    public IDeviceActions Actions
    {
        get => Runtime.Actions;
        set => Runtime.Actions = value;
    }

    public TimeProvider Clock
    {
        get => Runtime.Clock;
        set => Runtime.Clock = value;
    }

    public Func<TimeSpan, CancellationToken, Task> Delay
    {
        get => Runtime.Delay;
        set => Runtime.Delay = value;
    }

    public IReadOnlyList<MobileSurface> ActiveSurfaces => Runtime.ActiveSurfaces;

    public static implicit operator Engine<MobileResource>(TestEngine engine) => engine.Definition;

    public Task<MobilePrepareResult> PrepareAsync(MobilePrepareInfo info, CancellationToken cancellationToken) =>
        Runtime.PrepareAsync(info, cancellationToken);

    public Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken) =>
        Runtime.FinishAsync(info, cancellationToken);

    public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        EngineDoctorInfo info,
        CancellationToken cancellationToken
    ) => Runtime.DoctorAsync(info, cancellationToken);

    /// <summary>Starts the surface of one slot, as a worker's open does.</summary>
    public Task<MobileSurface> StartAsync(MobileStartInfo info, CancellationToken cancellationToken) =>
        Runtime.StartSurfaceAsync(info, cancellationToken);

    public Task EndAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Runtime.EndAllAttemptsAsync(timeout, cancellationToken);

    public Task DisposeAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Runtime.DisposeWorkersAsync(timeout, null, cancellationToken);

    public Task DisposeAsync(TimeSpan timeout, CancellationToken? reuse, CancellationToken cancellationToken) =>
        Runtime.DisposeWorkersAsync(timeout, reuse, cancellationToken);
}
