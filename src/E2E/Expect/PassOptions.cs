// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>How <see cref="ValueExpectation{T}.ToPassAsync(PassOptions?, CancellationToken)"/> retries a block. Upstream's <c>PassOptions</c>.</summary>
public sealed class PassOptions
{
    /// <summary>
    /// Timeout. In the config's <c>toPass</c> default (<c>expect.toPass</c>, or its older spelling <c>toPass</c>) it defaults to 0: only the test, hook, or session deadline applies. On a call it defaults to the
    /// configured value when a test, suite hook, or hosted session supplies it, else 0. With none of them active, 0 is <c>INVALID_CONFIG</c>
    /// (a cancellation token that can end also bounds it). A negative value is <c>INVALID_CONFIG</c>.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Pauses between tries. The last pause repeats. In the config's <c>toPass</c> default they default to 100, 250, 500 and 1000 milliseconds. On a
    /// call they default to the configured value when a test, suite hook, or hosted session supplies it, else 100, 250, 500 and 1000. Each is a
    /// positive whole number of milliseconds, and the list is not empty (<c>INVALID_CONFIG</c> otherwise).
    /// </summary>
    public IReadOnlyList<TimeSpan>? Intervals { get; init; }

    internal TimeProvider Clock { get; init; } = TimeProvider.System;
}
