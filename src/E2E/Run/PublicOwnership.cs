// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// Who owns the process: the public run going. Upstream's <c>run/public-ownership.ts</c>. The port's one public run is an exploration
/// (<see cref="Explore.ExploreAsync"/>): a test framework runs a suite, so there is no <c>run()</c>.
/// </summary>
internal static class PublicOwnership
{
    private static readonly Lock Gate = new();
    private static object? _suite;

    /// <summary>
    /// Reserves the process for one public run, or refuses with <c>RUNNER_BUSY</c>. Upstream's <c>reserveSuiteRun</c>; the release is safe to
    /// call twice. The attempt and the suite hook refused are those of the calling async flow (<see cref="Attempts"/>), since a .NET test
    /// framework runs tests side by side.
    /// </summary>
    public static Action ReserveSuiteRun()
    {
        lock (Gate)
        {
            if (_suite is not null)
            {
                throw Busy("a public run is already in progress; await it before starting another");
            }

            if (Attempts.CurrentAttempt() is not null)
            {
                throw Busy("an attempt is still running; await it before starting a suite");
            }

            if (TestTimeout.CurrentSuiteHook() is not null)
            {
                throw Busy("a suite hook is still running; await it before starting a suite");
            }

            var owner = new object();
            _suite = owner;
            return () =>
            {
                lock (Gate)
                {
                    if (ReferenceEquals(_suite, owner))
                    {
                        _suite = null;
                    }
                }
            };
        }
    }

    private static ConfigurationException Busy(string message) => new("RUNNER_BUSY", message);
}
