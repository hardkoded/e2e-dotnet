// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli;

/// <summary>
/// Whether the CLI runs from a source checkout of the repository rather than from an installed package (upstream's
/// <c>telemetry/checkout.ts</c>). Work on e2e itself is not usage, so a checkout sends no telemetry.
/// </summary>
internal static class Checkout
{
    /// <summary>
    /// True when the CLI's project file, <c>src/E2E.Cli/E2E.Cli.csproj</c>, sits in a directory above <paramref name="assemblyDirectory"/>:
    /// the repository root, whose build output (or a test project's) is below it. No install ships the project file, wherever the tool is
    /// unpacked, so the marker is positive (upstream looks for <c>src/cli/index.ts</c> beside <c>dist</c>). A directory that does not exist
    /// counts as installed.
    /// </summary>
    public static bool RunsFromCheckout(string assemblyDirectory)
    {
        try
        {
            for (var current = new DirectoryInfo(assemblyDirectory); current is not null; current = current.Parent)
            {
                if (File.Exists(Path.Combine(current.FullName, "src", "E2E.Cli", "E2E.Cli.csproj")))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}
