// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.MobileExperimental.State;

/// <summary>An Android app's data as a saved session holds it. Upstream's <c>AndroidAppStateData</c>.</summary>
internal sealed record AndroidAppStateData(string AppId, byte[] DataTar);

/// <summary>Upstream's <c>state/android.ts</c>, which is not ported yet: each call refuses.</summary>
internal static class AndroidState
{
    private const string NotPorted = "mobile session state on Android is not supported yet";

    /// <summary>Upstream's <c>captureAndroidState</c>.</summary>
    public static Task<EngineStorageData> CaptureAndroidStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    ) => throw Support.Unsupported(NotPorted);

    /// <summary>Upstream's <c>restoreAndroidState</c>.</summary>
    public static Task RestoreAndroidStateAsync(
        AndroidAppStateData data,
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    ) => throw Support.Unsupported(NotPorted);

    /// <summary>Upstream's <c>clearAndroidState</c>.</summary>
    public static Task ClearAndroidStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    ) => throw Support.Unsupported(NotPorted);
}
