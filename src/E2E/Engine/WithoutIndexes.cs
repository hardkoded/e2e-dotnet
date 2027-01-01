// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>Upstream's <c>without-indexes.ts</c> in <c>packages/dom</c>. .NET-only holder name: C# has no free functions.</summary>
internal static class LocatorExpressions
{
    /// <summary>
    /// Returns <paramref name="expression"/> without its <c>nth</c>, <c>first</c>, and <c>last</c> parts, so it matches every element its
    /// positions chose from. The same instance when it has none. Upstream's <c>withoutIndexes</c>.
    /// </summary>
    public static LocatorExpression WithoutIndexes(LocatorExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (expression.Kind == "index")
        {
            return WithoutIndexes(expression.Source!);
        }

        var source = expression.Source is null ? null : WithoutIndexes(expression.Source);
        var parent = expression.Parent is null ? null : WithoutIndexes(expression.Parent);
        var left = expression.Left is null ? null : WithoutIndexes(expression.Left);
        var right = expression.Right is null ? null : WithoutIndexes(expression.Right);
        return
            ReferenceEquals(source, expression.Source)
            && ReferenceEquals(parent, expression.Parent)
            && ReferenceEquals(left, expression.Left)
            && ReferenceEquals(right, expression.Right)
            ? expression
            : expression with
            {
                Source = source,
                Parent = parent,
                Left = left,
                Right = right,
            };
    }
}
