// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Explore;

/// <summary>Runs alone, one test after another: an exploration reserves the process, so every class that explores joins it (upstream's <c>explore.test.ts</c> gets a process of its own).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ExploreCollection
{
    public const string Name = "Explore";
}
