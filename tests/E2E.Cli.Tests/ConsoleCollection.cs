// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests;

/// <summary>
/// Tests that subscribe to the process's run events or capture the console, which no test running side by side may touch
/// (upstream's console collection of <c>E2E.Tests</c>).
/// </summary>
[CollectionDefinition(nameof(ConsoleCollection), DisableParallelization = true)]
public sealed class ConsoleCollection;
