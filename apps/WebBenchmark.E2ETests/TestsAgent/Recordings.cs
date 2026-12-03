// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace WebBenchmark.E2ETests.TestsAgent;

/// <summary>
/// Upstream's <c>apps/web-benchmark/tests-agent/recordings.ts</c>: the reason an agentic test added without a keyed run stays skipped. CI
/// replays committed recordings read-only and calls the model for a step with none, so an unrecorded hard scenario would call the model
/// live on every pull request. To enable one: remove its skip, pass it in a keyed run, and commit the recordings of its <c>act</c> steps,
/// if it has any. Only <c>act</c> steps are recorded: a test of locator steps and judgments (<c>assert</c>) writes none, and its judgments
/// call the model on every run.
/// </summary>
public static class Recordings
{
    /// <summary>Upstream's <c>UNRECORDED</c>.</summary>
    public const string Unrecorded =
        "not run with a model yet: remove this skip, pass it in a keyed run, and commit the recordings of its act steps, if it has any";
}
