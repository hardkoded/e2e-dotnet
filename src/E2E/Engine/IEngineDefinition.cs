// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Engine;

/// <summary>
/// The static facts of a v2 <see cref="Engine{TWorkerData}"/>: its name, version and platform, the secrets its options hold,
/// and its optional <see cref="Engine{TWorkerData}.Validate"/> and <see cref="Engine{TWorkerData}.Doctor"/>. A
/// <see cref="Engine{TWorkerData}"/> implements it, so a target can carry an engine without naming its worker data type.
/// </summary>
public interface IEngineDefinition
{
    /// <summary>Engine name, for diagnostics.</summary>
    string Name { get; }

    /// <summary>Implementation version, recorded as provenance and part of the trace cache identity.</summary>
    string Version { get; }

    /// <summary>Platform label this engine drives (<c>web</c>, <c>ios</c>, <c>android</c>, or a label of the engine's own).</summary>
    string Platform { get; }

    /// <summary>The secrets the engine's options hold, as handles; each name is kept once.</summary>
    IReadOnlyList<Secret>? Secrets { get; }

    /// <summary>Names the app under test; see <see cref="IEngine.AppIdentity"/>.</summary>
    Func<EngineAppDeclaration, string, string> AppIdentity { get; }

    /// <summary>Checks the app a target declares, at config load.</summary>
    Action<EngineAppDeclaration, EngineValidateOptions>? Validate { get; }

    /// <summary>Read-only checks of this machine for <c>e2e doctor</c>.</summary>
    Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor { get; }

    /// <summary>Effective non-secret settings that distinguish replays; unset, the launch overrides are the profile. Upstream's <c>replayProfile</c>.</summary>
    Func<object?, JsonObject?>? ReplayProfile { get; }
}
