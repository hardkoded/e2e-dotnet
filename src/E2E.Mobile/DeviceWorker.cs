// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile.State;

namespace E2E.Mobile;

/// <summary>
/// The device a worker slot drives, kept across the attempts that run on it: the agent-device client, the session and device it
/// booted, and the recording still marked on the device. Upstream's <c>AgentDeviceSurface</c> holds these fields for the whole worker
/// (<c>client</c>, <c>bound</c>, <c>recording</c>). The port's attempt is a <see cref="MobileSurface"/>, so the engine holds this for
/// the slot. .NET-only holder, see <see cref="MobileRuntime.WorkerOf"/>.
/// </summary>
internal sealed class DeviceWorker
{
    /// <summary>The binding the worker's device came from. Its lease, when it has one, is what a reusable session keeps (upstream's <c>device.leaseId</c>).</summary>
    public SlotBinding? Binding { get; init; }

    /// <summary>
    /// Drops this worker's in-process claim on an attached session, once the worker is disposed and its commands have settled. Null for a
    /// worker that is not on an attached session. Upstream's <c>MobileWorkerScope.releaseClaim</c>.
    /// </summary>
    public Action? ReleaseClaim { get; set; }

    /// <summary>The agent-device client the worker's session runs on (upstream's <c>client</c>). Null once the worker is disposed.</summary>
    public IDeviceClient? Client { get; set; }

    /// <summary>The client wrapped in the in-flight tracking the attempts share, built on first use.</summary>
    public IDeviceClient? Tracked { get; set; }

    /// <summary>The agent-device session and device the boot opened under it (upstream's <c>bound</c>).</summary>
    public BoundDevice? Bound { get; set; }

    /// <summary>What the worker's handles left on the device and the receipt that names it. Upstream's <c>stateLifecycle</c>. Null until the device boots, and after the worker is disposed.</summary>
    public MobileStateLifecycle? Lifecycle { get; set; }

    /// <summary>The receipt directory of a worker prepare made none for, which the worker prunes when it is disposed (upstream's <c>startUnprepared</c> <c>receiptDir</c>).</summary>
    public string? OwnReceiptDir { get; set; }

    /// <summary>The recording still marked on the device, retained across attempts until a stop or native session reset is confirmed (upstream's <c>recording</c>).</summary>
    public MobileSurface.Recording? Recording { get; set; }

    /// <summary>
    /// The device locale to put back when the attempt ends, from the first <c>context.setLocale</c> that changed it: what agent-device reported
    /// the device held before, <c>null</c> for none. Kept until a restore succeeds, so a failed one is tried again before the next attempt
    /// starts (upstream's <c>localeToRestore</c>).
    /// </summary>
    public LocaleRestore? LocaleToRestore { get; set; }

    /// <summary><c>settings locale</c> changes still pending, including one its caller abandoned past its budget (upstream's <c>localeChanges</c>).</summary>
    public HashSet<Task> LocaleChanges { get; } = [];

    /// <summary>
    /// True while the worker's agent-device session is device-only (no app launched yet), persisting across handle reuse until an app opens or
    /// the session closes (upstream's <c>deviceOnlySession</c>).
    /// </summary>
    public bool DeviceOnlySession { get; set; }

    /// <summary>The in-flight device-only session open shared by concurrent device commands before <c>app.open()</c> (upstream's <c>openingDeviceSession</c>).</summary>
    public Task? OpeningDeviceSession { get; set; }

    /// <summary>Guards <see cref="OpeningDeviceSession"/>.</summary>
    public object OpeningDeviceSessionGate { get; } = new();

    /// <summary>
    /// The surface of the attempt using this worker, so a late device-only open can check whether the current handle already has an app open.
    /// .NET-only: upstream's surface outlives its handles and checks its own <c>handle.session</c>.
    /// </summary>
    public MobileSurface? ActiveSurface { get; set; }
}

/// <summary>The locale a restore puts back: <c>null</c> is agent-device's <c>reset</c>. Upstream's <c>{ locale: string | null }</c>.</summary>
internal sealed record LocaleRestore(string? Locale);
