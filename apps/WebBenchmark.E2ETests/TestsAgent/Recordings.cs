// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace WebBenchmark.E2ETests.TestsAgent;

/// <summary>
/// Ported from upstream's <c>apps/web-benchmark/tests-agent/recordings.ts</c>. Upstream's <c>UNRECORDED</c> skip reason is not ported: the
/// port's agentic tests are real-model tests that run unskipped (see the README).
/// </summary>
internal static class Recordings
{
    /// <summary>
    /// The category (upstream's tag) of a test whose <c>Agent.ActAsync</c> cannot replay whole: it types a value it read off the page,
    /// which records as a gap, or the check after it fails on purpose, so nothing confirms a recording. <c>--strict-cache</c> fails such
    /// a step, so a strict pass leaves these tests out (<c>--exclude-tag live</c>) and a second pass runs them alone with the model
    /// (<c>--tag live</c>).
    /// </summary>
    public const string Live = "live";
}
