// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>What <see cref="App.OpenAsync"/> opens the app with (upstream's <c>AppOpenOptions</c>).</summary>
public sealed record AppOpenOptions
{
    /// <summary>Opens the app again even when it runs, keeping cookies and storage (upstream's <c>restart</c>).</summary>
    public bool Restart { get; init; }
}
