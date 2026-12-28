// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>The app a host tells a contract-v2 engine of, for a test that starts an <see cref="E2ESession"/> itself.</summary>
internal static class HookApps
{
    public static EngineAppInfo At(string url) => new() { Base = E2E.Internal.Urls.NormalizeBaseUrl(url) };
}
