// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>Upstream's <c>BUILT_IN_AGENT</c> (<c>agent/agent-brand.ts</c>): the name and version every built-in agent reports.</summary>
internal static class BuiltInAgent
{
    public const string Name = "e2e-default-agent";

    public const string Version = "2";

    /// <summary>Upstream's <c>BUILT_IN_CAPABILITIES.vision</c>: the built-in agent honors <see cref="AssertOptions.Vision"/>.</summary>
    public const bool Vision = true;

    /// <summary>Upstream's <c>BUILT_IN_CAPABILITIES.tools</c>: the built-in agent honors <see cref="ActOptions.Tools"/>.</summary>
    public const bool Tools = true;
}
