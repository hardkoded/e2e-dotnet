// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// .NET-only: an engine whose prepare leases a resource per attempt (the mobile parallel-fixture device pool) gives it back when the
/// attempt cannot start, instead of holding it until the run's end. A host calls it after a failed start of an engine it built for one attempt.
/// </summary>
internal interface IUnstartedAttemptRelease
{
    /// <summary>
    /// Gives back what a prepare bound for an attempt that never started a session. Never throws: cleanup must not replace the start
    /// failure.
    /// </summary>
    Task ReleaseUnstartedAttemptAsync();
}
