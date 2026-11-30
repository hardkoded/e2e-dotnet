// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli;

/// <summary><c>e2e telemetry</c>: whether anonymous usage telemetry is on, and the switch (upstream's <c>cli/telemetry.ts</c>).</summary>
internal static class TelemetryCommand
{
    private static readonly string[] Actions = ["status", "enable", "disable"];

    /// <summary>Why telemetry is off, as the status line says it (upstream's <c>REASONS</c>).</summary>
    private static string Reason(TelemetryDisabledBy reason) =>
        reason switch
        {
            TelemetryDisabledBy.E2ETelemetryDisabled => "E2E_TELEMETRY_DISABLED is set",
            TelemetryDisabledBy.DoNotTrack => "DO_NOT_TRACK is set",
            TelemetryDisabledBy.Checkout => "running from a source checkout of e2e",
            TelemetryDisabledBy.Preference => "switched off with e2e telemetry disable",
            _ => "the preferences directory is not writable",
        };

    /// <summary>
    /// Applies <c>enable</c> or <c>disable</c>, then prints the status either way, so the user sees the result of the switch together with
    /// anything that still overrides it, such as a variable set in the shell. Exit 2 only when a choice could not be saved, or the action is
    /// not one of <c>status</c>, <c>enable</c>, and <c>disable</c>.
    /// </summary>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        TextWriter stdout,
        TextWriter stderr,
        Telemetry instance
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(instance);
        if (args.Contains("--help") || args.Contains("-h"))
        {
            await stdout
                .WriteLineAsync(
                    "Usage: e2e telemetry [status|enable|disable]\n\nPrint whether anonymous usage telemetry is on, and why not when it is off, or switch it. enable and disable save the choice to the preferences file; E2E_TELEMETRY_DISABLED=1 or DO_NOT_TRACK=1 in the environment overrides it, and E2E_TELEMETRY_DEBUG=1 prints every event to stderr instead of sending it.\n\nExamples:\n  e2e telemetry\n  e2e telemetry disable\n  E2E_TELEMETRY_DEBUG=1 e2e explore\n\nDocs: "
                        + DocsUrl.Root
                        + "/docs/telemetry"
                )
                .ConfigureAwait(false);
            return 0;
        }

        var action = args.Count == 0 ? "status" : args[0];
        if (args.Count > 1 || !Actions.Contains(action))
        {
            instance.FailSession(Events.UsageErrorCode);
            await stderr
                .WriteLineAsync(
                    "error: command-argument value '"
                        + action
                        + "' is invalid for argument 'action'. Allowed choices are status, enable, disable."
                )
                .ConfigureAwait(false);
            return 2;
        }

        if (action != "status")
        {
            var enable = action == "enable";
            var saved = instance.SetEnabled(enable);
            if (saved is null)
            {
                await stderr
                    .WriteLineAsync("the choice could not be saved: " + instance.PreferencesPath + " is not writable")
                    .ConfigureAwait(false);
                return 2;
            }

            await stdout
                .WriteLineAsync("telemetry " + (enable ? "enabled" : "disabled") + "; saved to " + saved)
                .ConfigureAwait(false);
        }

        if (instance.DisabledBy is { } disabledBy)
        {
            await stdout.WriteLineAsync("Status: disabled (" + Reason(disabledBy) + ")").ConfigureAwait(false);
            await stdout.WriteLineAsync("No usage data is sent from this machine.").ConfigureAwait(false);
        }
        else
        {
            await stdout.WriteLineAsync("Status: enabled").ConfigureAwait(false);
            await stdout
                .WriteLineAsync(
                    "Anonymous usage data is sent: the command, the versions, the OS, and summaries of runs and MCP sessions. Never test names, app data, or credentials."
                )
                .ConfigureAwait(false);
        }

        await stdout.WriteLineAsync("Details: " + DocsUrl.Root + "/docs/telemetry").ConfigureAwait(false);
        return 0;
    }
}
