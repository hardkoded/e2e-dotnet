// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>What the <c>electron</c> fixture and each screen's members check of a test's arguments alike. Port of upstream's <c>fixture-arguments.ts</c>.</summary>
internal static class FixtureArguments
{
    /// <summary>A locator for a CSS selector, in the window the context's operations go to. Upstream's <c>selectorLocator</c>.</summary>
    public static Locator SelectorLocator(EngineFixtureContext? context, string selector, string api)
    {
        if (string.IsNullOrWhiteSpace(selector))
        {
            throw new TestException("INVALID_ARGUMENT", $"{api} takes a CSS selector string");
        }

        if (context is null)
        {
            throw new InvalidOperationException($"{api} reads the attempt's screen: it has no harness here.");
        }

        return context.Locator(new LocatorExpression { Kind = "selector", Selector = selector });
    }

    /// <summary>Whether a value is a secret handle or holds one in a list or a dictionary, at any depth. Upstream's <c>holdsSecret</c>.</summary>
    public static bool HoldsSecret(object? value, HashSet<object>? seen = null)
    {
        if (value is Secret)
        {
            return true;
        }

        if (value is null or string || value.GetType().IsPrimitive)
        {
            return false;
        }

        seen ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (!seen.Add(value))
        {
            return false;
        }

        return value switch
        {
            IDictionary dictionary => dictionary.Values.Cast<object?>().Any(item => HoldsSecret(item, seen)),
            IEnumerable list => list.Cast<object?>().Any(item => HoldsSecret(item, seen)),
            _ => false,
        };
    }
}
