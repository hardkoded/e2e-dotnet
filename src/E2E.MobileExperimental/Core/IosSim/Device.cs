// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.IosSim;

// Upstream's `ios_sim/device.rs`. The simulators themselves are not ported yet: only what the tree takes from it is here.

/// <summary>The texts of one language for the question whether to open a link, in which <c>%@</c> is the name of an app.</summary>
internal sealed record LinkPrompt(string Title, string TitleWithSource, string Open)
{
    public static LinkPrompt English() => new("Open in “%@”?", "“%@” wants to open “%@”", "Open");
}
