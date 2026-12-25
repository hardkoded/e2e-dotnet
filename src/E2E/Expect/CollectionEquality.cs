// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;

namespace E2E;

/// <summary>
/// Upstream's <c>collection-equality.ts</c>: compares a <c>Set</c> or a <c>Map</c> (in .NET a set or a dictionary)
/// entry by entry, each actual entry needing its own expected entry, in any order. An iterator entry is read once
/// into an array so every try of the matching sees the same items; the <see cref="CollectionEquality"/> instance is
/// the state of one collection comparison, which upstream keeps in the <c>collectionEquality</c> closure.
/// </summary>
internal sealed class CollectionEquality
{
    /// <summary>Most items read from one iterator inside a collection: an endless iterator fails the assertion instead of the process.</summary>
    private const int MaxIteratorItems = 1_000_000;

    private readonly Dictionary<object, List<object?>> _drained = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Find a distinct expected entry for each actual entry, even when asymmetric matchers overlap.
    /// <paramref name="exact"/> names the expected entry holding the same key, and <paramref name="equal"/> compares a pair by index.
    /// </summary>
    public static bool MatchEntries(int size, Func<int, int?> exact, Func<int, int, bool> equal)
    {
        var owners = new Dictionary<int, int>();
        var unmatched = new List<int>();
        for (var index = 0; index < size; index += 1)
        {
            var slot = exact(index);
            if (slot is not null && equal(index, slot.Value))
            {
                owners[slot.Value] = index;
            }
            else
            {
                unmatched.Add(index);
            }
        }

        foreach (var start in unmatched)
        {
            var queue = new Queue<int>();
            queue.Enqueue(start);
            var visited = new HashSet<int>();
            var parent = new Dictionary<int, (int Left, int Slot)>();
            var matched = false;
            while (queue.Count > 0 && !matched)
            {
                var left = queue.Dequeue();
                for (var right = 0; right < size; right += 1)
                {
                    if (visited.Contains(right) || !equal(left, right))
                    {
                        continue;
                    }

                    visited.Add(right);
                    if (owners.TryGetValue(right, out var owner))
                    {
                        parent[owner] = (left, right);
                        queue.Enqueue(owner);
                        continue;
                    }

                    // Move earlier matches along this path to leave a free entry for start.
                    var slot = right;
                    var item = left;
                    while (item != start)
                    {
                        owners[slot] = item;
                        var previous = parent[item];
                        slot = previous.Slot;
                        item = previous.Left;
                    }

                    owners[slot] = start;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="value"/> can only match an equal key found by the exact lookup, as JavaScript's
    /// <c>typeof</c> primitives can. A number stays out because an integral and a floating value match across types in .NET;
    /// an object, a custom struct, an exception, a regex or an asymmetric matcher can give two distinct keys a structural match.
    /// </summary>
    public static bool IsPrimitive(object? value)
    {
        if (value is null)
        {
            return true;
        }

        var type = value.GetType();
        if (value is string or char)
        {
            return true;
        }

        // A byte buffer is an object to JavaScript: two distinct ones can match by their bytes.
        if (
            !type.IsValueType
            || ValueEquality.IsNumber(value)
            || ArrayBufferEquality.IsArrayBuffer(value)
            || ArrayBufferEquality.IsDataView(value)
        )
        {
            return false;
        }

        return type.IsPrimitive
            || type.IsEnum
            || (
                type.Namespace is not null
                && type.Namespace.StartsWith("System", StringComparison.Ordinal)
                && !type.Name.StartsWith("ValueTuple", StringComparison.Ordinal)
                && !type.Name.StartsWith("KeyValuePair", StringComparison.Ordinal)
            );
    }

    /// <summary>
    /// An iterator that returns itself from <c>GetEnumerator</c>, so iterating it twice yields nothing the second time.
    /// </summary>
    public static bool IsOneShot(object? value)
    {
        if (value is not IEnumerable enumerable || value is not IEnumerator)
        {
            return false;
        }

        return ReferenceEquals(enumerable.GetEnumerator(), value);
    }

    /// <summary>Everything <paramref name="source"/> yields, read once: running it to its end also lets a generator's <c>finally</c> run.</summary>
    public IReadOnlyList<object?> ItemsOf(object source)
    {
        if (_drained.TryGetValue(source, out var items))
        {
            return items;
        }

        items = [];
        _drained[source] = items;
        foreach (var item in (IEnumerable)source)
        {
            // Leaving the loop by a throw closes the iterator.
            if (items.Count == MaxIteratorItems)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"an iterator inside a Set or a Map yielded more than {MaxIteratorItems} items; compare an array of its items instead"
                );
            }

            items.Add(item);
        }

        return items;
    }

    /// <summary>
    /// Compare two unordered collections with the same nested testers as the surrounding matcher. Entries are
    /// <c>(Key, Value)</c> pairs, a set item being its key with a null value, so one algorithm serves both.
    /// </summary>
    public bool Compare(
        IReadOnlyList<(object? Key, object? Value)> entries,
        IReadOnlyList<(object? Key, object? Value)> candidates,
        Func<object?, object?, bool> sameKey,
        Func<object?, object?, bool> sameValue
    )
    {
        if (entries.Count != candidates.Count)
        {
            return false;
        }

        var size = entries.Count;
        var slotsByReference = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var slotsByValue = new Dictionary<object, int>();
        var nullSlot = -1;
        for (var slot = 0; slot < size; slot += 1)
        {
            var key = candidates[slot].Key;
            if (key is null)
            {
                if (nullSlot < 0)
                {
                    nullSlot = slot;
                }
            }
            else if (IsReferenceKey(key))
            {
                slotsByReference.TryAdd(key, slot);
            }
            else
            {
                slotsByValue.TryAdd(key, slot);
            }
        }

        int? Exact(int index)
        {
            var key = entries[index].Key;
            if (key is null)
            {
                return nullSlot < 0 ? null : nullSlot;
            }

            if (IsReferenceKey(key))
            {
                return slotsByReference.TryGetValue(key, out var slot) ? slot : null;
            }

            return slotsByValue.TryGetValue(key, out var valueSlot) ? valueSlot : null;
        }

        bool EqualPair(int index, int slot)
        {
            var (key, value) = entries[index];
            var (otherKey, otherValue) = candidates[slot];
            // The same reference is the same key, as Dictionary and HashSet see it.
            return (Exact(index) == slot || sameKey(key, otherKey)) && sameValue(value, otherValue);
        }

        var allExact = true;
        for (var index = 0; index < size; index += 1)
        {
            var slot = Exact(index);
            if (slot is null || !EqualPair(index, slot.Value))
            {
                allExact = false;
                break;
            }
        }

        if (allExact)
        {
            return true;
        }

        if (entries.All(entry => IsPrimitive(entry.Key)) && candidates.All(candidate => IsPrimitive(candidate.Key)))
        {
            return false;
        }

        return MatchEntries(size, Exact, EqualPair);
    }

    /// <summary>An object key is looked up by reference, as JavaScript's <c>Map</c> looks up an object; a string, value or enum by value.</summary>
    private static bool IsReferenceKey(object key) => key is not string && !key.GetType().IsValueType;
}
