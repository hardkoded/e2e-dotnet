// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>What <see cref="App.OpenAsync"/> opens the app with (upstream's <c>AppOpenOptions</c>).</summary>
public record AppOpenOptions
{
    /// <summary>Opens the app again even when it runs, keeping cookies and storage (upstream's <c>restart</c>).</summary>
    public bool Restart { get; init; }

    /// <summary>Deadline of the open; defaults to the lifecycle timeout (upstream's <c>timeout</c>). Zero is no limit of the open's own.</summary>
    public TimeSpan? Timeout { get; init; }
}
