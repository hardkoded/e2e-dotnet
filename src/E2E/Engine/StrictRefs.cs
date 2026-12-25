// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// The locator that matched each located node alone, by the node's ref id, the way upstream keeps a single match on the strict Playwright
/// locator. .NET-only: upstream's <c>dragTo.target</c> is a <c>NodeRef</c>, so the strict locator is found by id, not by node identity. Pruned
/// oldest-first past the bound of the located refs it shadows.
/// </summary>
internal sealed class StrictRefs
{
    private const int MaxStoredRefs = 2048;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, (LocatorExpression Expression, bool OffPage)> _expressions = new(
        StringComparer.Ordinal
    );
    private readonly Queue<string> _order = new();

    // offPage is whether the locate matched in Playwright's utility world, where the twin count then runs too.
    public void Set(string id, LocatorExpression expression, bool offPage)
    {
        lock (_gate)
        {
            if (_expressions.TryAdd(id, (expression, offPage)))
            {
                _order.Enqueue(id);
                while (_expressions.Count > MaxStoredRefs)
                {
                    _expressions.Remove(_order.Dequeue());
                }
            }
            else
            {
                _expressions[id] = (expression, offPage);
            }
        }
    }

    public bool TryGetValue(string id, out LocatorExpression expression, out bool offPage)
    {
        lock (_gate)
        {
            var found = _expressions.TryGetValue(id, out var stored);
            (expression, offPage) = stored;
            return found;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _expressions.Clear();
            _order.Clear();
        }
    }
}
