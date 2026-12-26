// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// A test whose <c>platforms</c> or <c>targets</c> keep it off the target of its fixture, found before its session starts (.NET-only:
/// upstream's runner never schedules such a pair; a test framework runs every test, so the adapter skips it).
/// </summary>
internal sealed class OffTargetException(SkipInfo skip, string targetName, string platform) : Exception(skip.Reason)
{
    /// <summary>The <c>platform-unavailable</c> or <c>target-unavailable</c> skip.</summary>
    public SkipInfo Skip => skip;

    /// <summary>The target the test is kept off.</summary>
    public string TargetName => targetName;

    /// <summary>The platform of the engine the fixture runs the test on.</summary>
    public string Platform => platform;
}
