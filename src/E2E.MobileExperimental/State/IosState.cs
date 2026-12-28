// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.MobileExperimental.State;

/// <summary>An iOS app's data as a saved session holds it. Upstream's <c>IosAppStateData</c>.</summary>
internal sealed record IosAppStateData
{
    public required string AppId { get; init; }

    public required byte[] ContainerTar { get; init; }

    public required IReadOnlyDictionary<string, byte[]> Preferences { get; init; }

    public required IReadOnlyDictionary<string, byte[]> AppGroups { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyDictionary<string, byte[]>> AppGroupPreferences { get; init; }

    public byte[]? KeychainDb { get; init; }
}

/// <summary>Upstream's <c>state/ios.ts</c>, which is not ported yet: each call refuses.</summary>
internal static class IosState
{
    private const string NotPorted = "mobile session state on iOS is not supported yet";

    /// <summary>Upstream's <c>captureIosState</c>.</summary>
    public static Task<EngineStorageData> CaptureIosStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    ) => throw Support.Unsupported(NotPorted);

    /// <summary>Upstream's <c>restoreIosState</c>.</summary>
    public static Task RestoreIosStateAsync(
        IosAppStateData data,
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    ) => throw Support.Unsupported(NotPorted);

    /// <summary>Upstream's <c>clearIosState</c>.</summary>
    public static Task ClearIosStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    ) => throw Support.Unsupported(NotPorted);
}
