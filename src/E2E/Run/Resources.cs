// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// What a run scheduled for a target and what its prepare allows: the runtime slots it may use and its limit. Upstream's <c>TargetAllocation</c>
/// (<c>run/resources.ts</c>); partial: the resources the prepare returns are not ported yet.
/// </summary>
/// <param name="Workers">The runtime slots the target's scheduled work may use.</param>
/// <param name="Limit">The most runtimes the target runs at once; null when its prepare set none.</param>
internal sealed record TargetAllocation(int Workers, int? Limit);
