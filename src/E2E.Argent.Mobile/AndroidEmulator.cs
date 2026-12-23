// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Argent.Mobile;

/// <summary>An Android emulator leased from Argent Cloud (upstream's <c>Emulator</c>).</summary>
/// <param name="Serial">The emulator's adb serial.</param>
/// <param name="Label">The emulator's name, with its API level when Argent Cloud reports one.</param>
internal sealed record AndroidEmulatorInfo(string Serial, string Label);

/// <summary>
/// Acquires an Android emulator through the <c>argent-cloud</c> client: <c>acquire --platform android --no-adb</c>, with the
/// device preset and API level when the options name them (upstream's <c>acquireEmulator</c>).
/// </summary>
internal static class AndroidEmulator
{
    /// <summary>Runs the acquire and parses its JSON lease; the serial is required, the label is not.</summary>
    public static async Task<AndroidEmulatorInfo> AcquireAsync(
        CloudSession session,
        string? device,
        int? apiLevel,
        int timeoutSeconds,
        CancellationToken cancellationToken
    )
    {
        var args = new List<string>
        {
            "acquire",
            "--platform",
            "android",
            "--no-adb",
            "--timeout",
            timeoutSeconds.ToString(CultureInfo.InvariantCulture),
            "--json",
        };
        if (device is not null)
        {
            args.Add("--device");
            args.Add(device);
        }

        if (apiLevel is not null)
        {
            args.Add("--api-level");
            args.Add(apiLevel.Value.ToString(CultureInfo.InvariantCulture));
        }

        var output = await ArgentCloudClient
            .CallAsync(session, args, cancellationToken, TimeSpan.FromSeconds(timeoutSeconds + 60))
            .ConfigureAwait(false);
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(output);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("argent-cloud acquire did not print a JSON lease for the emulator");
        }

        if (
            node is not JsonObject { } root
            || root["adb_serial"] is not JsonValue { } serialValue
            || !serialValue.TryGetValue<string>(out var serial)
            || serial.Length == 0
        )
        {
            throw new InvalidOperationException("argent-cloud acquire named no adb serial for the emulator");
        }

        var config = root["config"] is JsonObject { } configNode ? configNode : new JsonObject();
        var label = "Android emulator";
        if (
            config["label"] is JsonValue { } labelValue
            && labelValue.TryGetValue<string>(out var labelText)
            && labelText.Length > 0
        )
        {
            label = labelText;
        }

        if (
            config["api_level"] is JsonValue { } apiLevelValue
            && apiLevelValue.TryGetValue<int>(out var apiLevelNumber)
        )
        {
            label = $"{label}, API {apiLevelNumber}";
        }

        return new AndroidEmulatorInfo(serial, label);
    }
}
