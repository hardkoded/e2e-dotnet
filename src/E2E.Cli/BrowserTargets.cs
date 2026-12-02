// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Kernel;
using E2E.Revyl;
using E2E.TestMu;

namespace E2E.Cli;

/// <summary>
/// The web engine of a session in <c>e2e mcp</c> whose <c>open_session</c> names a hosted browser in <c>engine.options.browser</c>
/// (<c>kernel</c>, <c>testmu</c> or <c>revyl</c>). There is no upstream counterpart: upstream loads the provider's package, and the port knows only the
/// providers it ships. Credentials come from the provider's own environment variables.
/// </summary>
internal static class BrowserTargets
{
    /// <summary>Builds the web engine of <paramref name="target"/> on the hosted browser <paramref name="provider"/> names. A browser is leased when the session opens, not here.</summary>
    public static IEngine Create(TargetConfig target, ProviderCall provider, bool headless) =>
        TargetEngines.Create(
            target,
            headless,
            null,
            browser: provider.Name switch
            {
                "kernel" => new KernelProvider(provider.KernelOptions()),
                "testmu" => new TestMuBrowsers(provider.TestMuOptions()),
                "revyl" => new RevylBrowsers(provider.RevylOptions()),
                _ => throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"the browser provider must be kernel, testmu or revyl, not {provider.Name}"
                ),
            }
        );
}
