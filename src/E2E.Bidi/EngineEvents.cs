// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi;

/// <summary>
/// What a surface is opened with. Upstream's <c>EngineOpenOptions</c> (<c>engine/index.ts</c>). .NET-only name: the port's
/// <see cref="EngineOpenOptions"/> is the contract's, and a surface takes the few fields of it the BiDi engine reads.
/// </summary>
/// <param name="Signal">Aborts with the attempt, and when the open exceeds the launch timeout. Upstream's <c>signal</c>.</param>
/// <param name="OnEvent">Takes what the handle reports. Upstream's <c>onEvent</c>.</param>
/// <param name="Traced">The handle keeps a trace: it may report <see cref="EngineEvent.Snapshot"/>. Upstream's <c>traced</c>.</param>
/// <param name="BasicAuth">Resolved HTTP Basic credentials, which a <c>bidi()</c> target cannot send yet. Upstream's <c>basicAuth</c>.</param>
internal sealed record SurfaceOpenOptions(
    CancellationToken Signal,
    Action<EngineEvent>? OnEvent = null,
    bool Traced = false,
    EngineBasicAuth? BasicAuth = null
);
