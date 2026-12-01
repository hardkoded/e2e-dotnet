// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>Fixtures built as <see cref="SemanticNode"/> that a test hands to code reading <see cref="EngineNode"/>.</summary>
internal static class NodeExtensions
{
    public static EngineNode ToEngine(this SemanticNode node) => EngineHandleAdapter.ToNode(node, n => n.Ref);
}
