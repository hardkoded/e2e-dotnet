// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// Reads the device's lock state through agent-device's <c>lock-screen status</c> action. Upstream's <c>lock-state.ts</c>.
/// </summary>
internal static class LockState
{
    /// <summary>
    /// The refusal a daemon older than agent-device 0.21.47 sends for <c>action: 'status'</c>, word for word.
    /// Daemons raise <c>INVALID_ARGS</c> for other faults too (a session selector conflict, a remote connection or plugin
    /// mismatch), so only this message means the status read is missing.
    /// </summary>
    private const string PreStatusRefusal = "lock-screen requires exactly one action: lock, unlock.";

    /// <summary>Reads whether the device's screen is locked without changing anything on it: <c>true</c> when the screen is locked, <c>false</c> otherwise.</summary>
    public static async Task<bool> ReadLockedAsync(
        IDeviceClient client,
        DeviceSelection selection,
        CancellationToken token
    )
    {
        try
        {
            var result = await client
                .CallAsync(
                    DeviceMethods.CommandLockScreen,
                    selection.ToArgs(("action", JsonValue.Create("status"))),
                    token
                )
                .ConfigureAwait(false);
            return ReadLocked(result);
        }
        catch (Exception cause) when (IsPreStatusRefusal(cause))
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"context.isLocked failed: {DeviceErrors.Message(cause)}",
                retryable: false,
                cause
            );
        }
    }

    /// <summary>Reads the <c>state</c> a lock-screen status response reported: <c>locked</c> is locked, <c>unlocked</c> is
    /// not; anything else, or no state at all, is <c>ENGINE_FAILURE</c>.</summary>
    private static bool ReadLocked(JsonNode? result)
    {
        JsonNode? state = null;
        var hasState = false;
        if (result is JsonObject { } response && response.TryGetPropertyValue("state", out var reported))
        {
            hasState = true;
            state = reported;
        }

        if (!hasState)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "context.isLocked failed: agent-device reported no lock state",
                retryable: false
            );
        }

        if (state is JsonValue { } value && value.TryGetValue<string>(out var text))
        {
            return text switch
            {
                "locked" => true,
                "unlocked" => false,
                _ => throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"context.isLocked failed: agent-device reported unexpected lock state {JsonText.Quote(text)}",
                    retryable: false
                ),
            };
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"context.isLocked failed: agent-device reported unexpected lock state {state?.ToJsonString() ?? "null"}",
            retryable: false
        );
    }

    /// <summary>True for the refusal of a daemon that has no <c>lock-screen status</c>.</summary>
    private static bool IsPreStatusRefusal(Exception cause)
    {
        if (cause is not AgentDeviceError error)
        {
            return false;
        }

        var normalized = AgentDeviceErrors.Normalize(error);
        return normalized.Code == "INVALID_ARGS" && normalized.Message.Trim() == PreStatusRefusal;
    }
}
