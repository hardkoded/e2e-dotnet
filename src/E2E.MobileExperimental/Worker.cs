// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental;

/// <summary>
/// What a worker shares between its attempts: the options, the app, the device pool, the surface settings and the state command
/// runner. Upstream's <c>MobileRuntime</c> (<c>worker.ts</c>); its <c>open</c> set of running surfaces comes with the engine slice.
/// </summary>
internal sealed record MobileRuntime
{
    public required MobileOptions Options { get; init; }

    public required NamedMobileApp App { get; init; }

    public required DevicePool Pool { get; init; }

    public required SurfaceSettings Settings { get; init; }

    public IStateCommandRunner? StateRunner { get; init; }
}
