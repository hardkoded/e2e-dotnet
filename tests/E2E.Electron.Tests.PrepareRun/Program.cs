// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

// One run's prepare step as its own process: makes sure the project at args[0] has its Electron binary, the way `e2e run` does before its
// first test. Exits 0 once the binary is there. Port of upstream's `tests/unit/helpers/prepare-run.ts`.
using System.Collections;
using E2E.Electron;

var env = new Dictionary<string, string?>();
foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
{
    env[(string)variable.Key] = (string?)variable.Value;
}

await ElectronExecutable.EnsureElectronBinaryAsync(args[0], null, env, Console.WriteLine, CancellationToken.None);
