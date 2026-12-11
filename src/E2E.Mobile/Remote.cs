// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>A TV remote key <see cref="Device.PressRemoteAsync"/> takes. Upstream's <c>RemoteKey</c>.</summary>
public enum RemoteKey
{
    Up,
    Down,
    Left,
    Right,
    Select,
    Back,
    Menu,
    Home,
    Play,
    Pause,
    PlayPause,
    Stop,
    Rewind,
    FastForward,
    Next,
    Previous,
}

/// <summary>A TV's remote buttons, pressed through agent-device's <c>tv-remote</c>. Upstream's <c>remote.ts</c>.</summary>
internal static class Remote
{
    /// <summary>
    /// Every remote key, in the order the docs and the agent tool list them. Upstream's <c>REMOTE_KEYS</c>.
    /// </summary>
    public static readonly IReadOnlyList<RemoteKey> RemoteKeys =
    [
        RemoteKey.Up,
        RemoteKey.Down,
        RemoteKey.Left,
        RemoteKey.Right,
        RemoteKey.Select,
        RemoteKey.Back,
        RemoteKey.Menu,
        RemoteKey.Home,
        RemoteKey.Play,
        RemoteKey.Pause,
        RemoteKey.PlayPause,
        RemoteKey.Stop,
        RemoteKey.Rewind,
        RemoteKey.FastForward,
        RemoteKey.Next,
        RemoteKey.Previous,
    ];

    /// <summary>The name the docs and the agent tool know a remote key by: <c>play-pause</c>, <c>fast-forward</c>.</summary>
    public static string WireName(this RemoteKey key) =>
        key switch
        {
            RemoteKey.Up => "up",
            RemoteKey.Down => "down",
            RemoteKey.Left => "left",
            RemoteKey.Right => "right",
            RemoteKey.Select => "select",
            RemoteKey.Back => "back",
            RemoteKey.Menu => "menu",
            RemoteKey.Home => "home",
            RemoteKey.Play => "play",
            RemoteKey.Pause => "pause",
            RemoteKey.PlayPause => "play-pause",
            RemoteKey.Stop => "stop",
            RemoteKey.Rewind => "rewind",
            RemoteKey.FastForward => "fast-forward",
            RemoteKey.Next => "next",
            RemoteKey.Previous => "previous",
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown remote key."),
        };

    /// <summary>
    /// agent-device's button for each remote key. On an Apple TV, <c>back</c> and <c>menu</c> press the same Siri Remote button,
    /// which goes back. <c>play</c> is the dedicated Play button; the one that toggles, which most Android TV remotes carry, is
    /// <c>play-pause</c>. agent-device serves <c>tv-remote</c> on Android TV and tvOS targets only, so any other device refuses
    /// every button, and an Apple TV refuses the media buttons; either reaches the test as <c>UNSUPPORTED_CAPABILITY</c>.
    /// Upstream's <c>REMOTE_BUTTONS</c>.
    /// </summary>
    private static string Button(RemoteKey key) =>
        key switch
        {
            RemoteKey.Play => "media-play",
            RemoteKey.Pause => "media-pause",
            RemoteKey.PlayPause => "media-play-pause",
            RemoteKey.Stop => "media-stop",
            RemoteKey.Rewind => "media-rewind",
            RemoteKey.FastForward => "media-fast-forward",
            RemoteKey.Next => "media-next",
            RemoteKey.Previous => "media-previous",
            _ => key.WireName(),
        };

    /// <summary>Presses one remote button. A remote reaches the launcher too, so the press names its device. Upstream's <c>pressRemote</c>.</summary>
    public static Task<JsonNode?> PressRemoteAsync(
        IDeviceClient client,
        RemoteKey key,
        DeviceSelection selection,
        CancellationToken signal
    ) =>
        client.CallAsync(
            DeviceMethods.CommandTvRemote,
            selection.ToArgs(("button", JsonValue.Create(Button(key)))),
            signal
        );

    /// <summary>Throws <c>INVALID_ARGUMENT</c> unless <paramref name="key"/> is one of the remote keys. Upstream's <c>requireRemoteKey</c>.</summary>
    public static void RequireRemoteKey(RemoteKey key)
    {
        if (RemoteKeys.Contains(key))
        {
            return;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.pressRemote({(int)key}): not a remote key; press one of {string.Join(", ", RemoteKeys.Select(WireName))}"
        );
    }
}
