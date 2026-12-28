// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.State;

/// <summary>Saves, restores, and clears an app's data on a local simulator or emulator, and reads a saved session. Upstream's <c>state/index.ts</c>.</summary>
internal static class MobileState
{
    /// <summary>The backend of a local device: the host commands of <see cref="MobileStateContext.Runner"/>. Upstream's <c>createLocalStorageBackend</c>.</summary>
    public static IStorageBackend CreateLocalStorageBackend(
        MobilePlatform platform,
        string deviceId,
        string? deviceKind,
        bool hasAppPath,
        Action<string> onAppStopped,
        IReadOnlyDictionary<string, string?> env,
        IStateCommandRunner? runner = null
    ) => new LocalStorageBackend(platform, deviceId, deviceKind, hasAppPath, onAppStopped, env, runner);

    private sealed class LocalStorageBackend(
        MobilePlatform platform,
        string deviceId,
        string? deviceKind,
        bool hasAppPath,
        Action<string> onAppStopped,
        IReadOnlyDictionary<string, string?> env,
        IStateCommandRunner? runner
    ) : IStorageBackend
    {
        private MobileStateContext Context(StateBackendCall call) =>
            new()
            {
                Platform = platform,
                DeviceId = deviceId,
                DeviceKind = deviceKind,
                HasAppPath = hasAppPath,
                OnAppStopped = onAppStopped,
                Env = env,
                Runner = runner,
                AppId = call.AppId,
                OnMutate = call.OnMutate,
            };

        public Task<EngineStorageData> GetAsync(StateBackendCall call) =>
            CaptureMobileStateAsync(Context(call), call.Signal);

        public Task SetAsync(EngineStorageData storage, StateBackendCall call) =>
            RestoreMobileStateAsync(storage, Context(call), call.Signal);

        public Task ClearAsync(StateBackendCall call) => ClearMobileStateAsync(Context(call), call.Signal);
    }

    private static Task<EngineStorageData> CaptureMobileStateAsync(MobileStateContext context, CancellationToken signal)
    {
        var runner = context.Runner ?? DefaultStateCommandRunner.Instance;
        AssertSafeAppId(context.AppId);
        return context.Platform == MobilePlatform.Ios
            ? IosState.CaptureIosStateAsync(context, runner, signal)
            : AndroidState.CaptureAndroidStateAsync(context, runner, signal);
    }

    private static async Task RestoreMobileStateAsync(
        EngineStorageData storage,
        MobileStateContext context,
        CancellationToken signal
    )
    {
        var runner = context.Runner ?? DefaultStateCommandRunner.Instance;
        AssertSafeAppId(context.AppId);
        var data = await ParseMobileAppStateAsync(storage, context.Platform, context.AppId, cancellationToken: signal)
            .ConfigureAwait(false);
        if (data is IosAppStateData ios)
        {
            await IosState.RestoreIosStateAsync(ios, context, runner, signal).ConfigureAwait(false);
        }
        else
        {
            await AndroidState
                .RestoreAndroidStateAsync((AndroidAppStateData)data, context, runner, signal)
                .ConfigureAwait(false);
        }
    }

    private static Task ClearMobileStateAsync(MobileStateContext context, CancellationToken signal)
    {
        var runner = context.Runner ?? DefaultStateCommandRunner.Instance;
        AssertSafeAppId(context.AppId);
        return context.Platform == MobilePlatform.Ios
            ? IosState.ClearIosStateAsync(context, runner, signal)
            : AndroidState.ClearAndroidStateAsync(context, runner, signal);
    }

    /// <summary>Reads a saved session for the platform and app, refusing any other. Upstream's <c>parseMobileAppState</c>. The result is an <see cref="IosAppStateData"/> or an <see cref="AndroidAppStateData"/>.</summary>
    public static async Task<object> ParseMobileAppStateAsync(
        EngineStorageData storage,
        MobilePlatform expectedPlatform,
        string expectedAppId,
        SnapshotLimits? limits = null,
        CancellationToken cancellationToken = default
    )
    {
        var (rawManifest, files) = await StateCodec
            .UnpackMobileStateBlobAsync(storage, limits, cancellationToken)
            .ConfigureAwait(false);
        if (rawManifest is not JsonObject manifest)
        {
            throw DeviceSupport.InvalidState("invalid mobile session state payload");
        }

        var format = manifest["format"] is JsonValue f && f.TryGetValue<string>(out var formatText) ? formatText : null;
        var version =
            manifest["version"] is JsonValue v && v.TryGetValue<double>(out var versionNumber)
                ? versionNumber
                : (double?)null;
        if (format != StateCodec.MobileStateFormat || version != StateCodec.MobileStateVersion)
        {
            throw DeviceSupport.InvalidState(
                $"unsupported mobile session state format (expected {StateCodec.MobileStateFormat}@{StateCodec.MobileStateVersion})"
            );
        }

        var keys = new HashSet<string>(manifest.Select(pair => pair.Key), StringComparer.Ordinal);
        var platformText =
            manifest["platform"] is JsonValue p && p.TryGetValue<string>(out var platformValue) ? platformValue : null;
        var appId = manifest["appId"] is JsonValue a && a.TryGetValue<string>(out var appValue) ? appValue : null;
        if (
            !keys.SetEquals(["format", "version", "platform", "appId"])
            || platformText is not ("ios" or "android")
            || appId is null
            || !MobileStateLifecycle.IsValidAppId(appId)
        )
        {
            throw DeviceSupport.InvalidState("invalid mobile session state payload");
        }

        if (platformText != expectedPlatform.WireName())
        {
            throw DeviceSupport.InvalidState(
                $"saved session is for platform \"{platformText}\", not \"{expectedPlatform.WireName()}\""
            );
        }

        if (appId != expectedAppId)
        {
            throw DeviceSupport.InvalidState($"saved session is for a different app than \"{expectedAppId}\"");
        }

        if (platformText == "android")
        {
            byte[] dataTar = [];
            foreach (var (entryPath, bytes) in files)
            {
                if (entryPath != "data.tar")
                {
                    throw DeviceSupport.InvalidState("invalid mobile session state payload");
                }

                dataTar = bytes;
            }

            return new AndroidAppStateData(appId, dataTar);
        }

        if (!files.TryGetValue("container.tar", out var containerTar))
        {
            throw DeviceSupport.InvalidState("invalid mobile session state payload");
        }

        var preferences = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var appGroups = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var appGroupPreferences = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.Ordinal);
        byte[]? keychainDb = null;
        foreach (var (entryPath, bytes) in files)
        {
            if (entryPath == "container.tar")
            {
                continue;
            }

            if (entryPath == "keychain.db")
            {
                keychainDb = bytes;
                continue;
            }

            var parts = entryPath.Split('/');
            if (parts.Length == 2 && parts[0] == "preferences")
            {
                if (!StateCodec.IsValidPlistName(parts[1]))
                {
                    throw DeviceSupport.InvalidState("invalid iOS preference file name");
                }

                preferences[parts[1]] = bytes;
                continue;
            }

            if (parts[0] == "app-groups" && parts.Length > 1 && StateCodec.IsValidGroupId(parts[1]))
            {
                var groupId = parts[1];
                if (parts.Length == 3 && parts[2] == "container.tar")
                {
                    appGroups[groupId] = bytes;
                    continue;
                }

                if (parts.Length == 4 && parts[2] == "preferences" && StateCodec.IsValidPlistName(parts[3]))
                {
                    if (!appGroupPreferences.TryGetValue(groupId, out var groupPrefs))
                    {
                        appGroupPreferences[groupId] = groupPrefs = new Dictionary<string, byte[]>(
                            StringComparer.Ordinal
                        );
                    }

                    groupPrefs[parts[3]] = bytes;
                    continue;
                }
            }

            throw DeviceSupport.InvalidState("invalid mobile session state payload");
        }

        return new IosAppStateData
        {
            AppId = appId,
            ContainerTar = containerTar,
            Preferences = preferences,
            AppGroups = appGroups,
            AppGroupPreferences = appGroupPreferences.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyDictionary<string, byte[]>)pair.Value,
                StringComparer.Ordinal
            ),
            KeychainDb = keychainDb,
        };
    }

    private static void AssertSafeAppId(string appId)
    {
        if (!MobileStateLifecycle.IsValidAppId(appId))
        {
            throw DeviceSupport.Unsupported(
                $"mobile session state requires a bundle id or Android package name (for example, \"com.example.app\"), got {JsonSerializer.Serialize(appId)}"
            );
        }
    }
}
