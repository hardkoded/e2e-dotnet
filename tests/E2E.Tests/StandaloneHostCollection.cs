// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests;

/// <summary>
/// Runs alone, after the parallel collections: the standalone hosts share the toy-device engine and the kiosk target, so every test
/// that opens one joins it.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StandaloneHostCollection
{
    public const string Name = "Standalone host";
}
