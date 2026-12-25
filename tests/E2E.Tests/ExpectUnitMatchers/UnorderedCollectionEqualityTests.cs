// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('unordered collection equality')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Upstream reads
/// one-shot iterators (generators and <c>[...].values()</c>); the .NET test fixture <see cref="OneShotIterator"/>
/// implements <see cref="IEnumerable"/> and <see cref="IEnumerator"/> returning itself from <c>GetEnumerator</c>,
/// which is the same value.
/// </summary>
public sealed class UnorderedCollectionEqualityTests
{
    private sealed class Tags : HashSet<string>;

    private sealed class Inventory : Dictionary<string, int>;

    private class Row(int id)
    {
        public int Id { get; } = id;

        public object Next => throw new InvalidOperationException("unexpected getter");
    }

    private sealed class IterableRow(int id) : Row(id), IEnumerable<int>
    {
        public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)[Id]).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Compares_collection_subclasses_by_entries_except_in_strict_equality()
    {
        var pairs = new (object Actual, object Expected)[]
        {
            (new Tags { "paid" }, new HashSet<string> { "paid" }),
            (new Inventory { ["sku"] = 1 }, new Dictionary<string, int> { ["sku"] = 1 }),
        };
        foreach (var (actual, expected) in pairs)
        {
            Expect.That(actual).ToEqual(expected);
            Expect.That(new { collection = actual }).Not.ToStrictEqual(new { collection = expected });
        }
    }

    [Fact]
    public void Ignores_an_unrequested_next_getter_when_matching_a_Map_value_by_subset()
    {
        var rows = new Dictionary<string, Row> { ["row"] = new Row(1) };
        Expect.That(rows).ToMatchObject(new Dictionary<string, object> { ["row"] = new { Id = 1 } });
        Expect.That(rows).Not.ToMatchObject(new Dictionary<string, object> { ["row"] = new { Id = 2 } });
    }

    /// <summary>Partial: .NET has no <c>Proxy</c>, so the row that compares proxied entries is left out.</summary>
    [Fact]
    public void Partial_ignores_a_prototype_next_getter_when_comparing_Set_entries()
    {
        Expect.That(new HashSet<Row> { new(1) }).ToEqual(new HashSet<Row> { new(1) });
        Expect.That(new HashSet<Row> { new(1) }).Not.ToEqual(new HashSet<Row> { new(2) });
        Expect.That(new HashSet<IterableRow> { new(1) }).ToEqual(new HashSet<IterableRow> { new(1) });
    }

    [Fact]
    public void Requires_distinct_matches_for_structurally_equal_Set_entries_and_Map_keys()
    {
        var a = new { sku = "A" };
        var copy = new { sku = "A" };
        var missing = new { sku = "B" };
        AssertDistinct(IdentitySet(a, copy), IdentitySet(a, missing));
        AssertDistinct(IdentityMap((a, 1), (copy, 1)), IdentityMap((a, 1), (missing, 1)));

        static void AssertDistinct(object left, object right)
        {
            Expect.That(left).Not.ToEqual(right);
            Expect.That(right).Not.ToEqual(left);
            Expect.That(new { lines = left }).Not.ToMatchObject(new { lines = right });
            Expect.That(new { lines = left }).Not.ToStrictEqual(new { lines = right });
            Expect.That(Throwing(new LinesException(left))).Not.ToThrow(Expect.ObjectContaining(new { lines = right }));
        }
    }

    [Fact]
    public void Preserves_shared_iterator_entries_and_reads_an_iterator_the_same_on_every_comparison()
    {
        var shared = OneShotIterator.From(1, 2);
        Expect.That(IdentitySet(shared, new object())).ToEqual(IdentitySet(shared, new object()));
        Expect
            .That(new Dictionary<object, int>(ReferenceEqualityComparer.Instance) { [shared] = 1, [new object()] = 2 })
            .ToEqual(
                new Dictionary<object, int>(ReferenceEqualityComparer.Instance) { [shared] = 1, [new object()] = 2 }
            );
        Expect.That(shared.ToArray()).ToEqual(new object?[] { 1, 2 });

        // A second comparison of the same pair must not see two drained iterators and call them equal.
        var key = new object();
        Expect
            .That(new Dictionary<object, object?> { [key] = OneShotIterator.From(1, 2) })
            .Not.ToEqual(new Dictionary<object, object?> { [key] = OneShotIterator.From(3, 4) });

        // Separate iterators are tried against several candidates, so each must read the same on every try.
        Expect.That(Iterators(1, 2, 3)).ToEqual(Iterators(3, 1, 2));
        Expect.That(Iterators(1, 2)).Not.ToEqual(Iterators(1, 3));
        Expect
            .That(IdentitySet(new { rows = OneShotIterator.From(1) }, new { rows = OneShotIterator.From(2) }))
            .ToEqual(IdentitySet(new { rows = OneShotIterator.From(2) }, new { rows = OneShotIterator.From(1) }));

        static HashSet<object> Iterators(params object?[] items) =>
            new(
                Array.ConvertAll(items, item => (object)OneShotIterator.From(item)),
                ReferenceEqualityComparer.Instance
            );
    }

    [Fact]
    public void Reads_an_iterator_entry_to_its_end_once_own_properties_and_a_self_reference_included_and_refuses_an_endless_one()
    {
        var closed = 0;
        IEnumerable<object?> Rows(object? first)
        {
            try
            {
                yield return first;
                yield return 2;
            }
            finally
            {
                closed += 1;
            }
        }

        Expect.That(IdentitySet(OneShot(Rows(1)))).Not.ToEqual(IdentitySet(OneShot(Rows(9))));
        Assert.Equal(2, closed);

        OneShotIterator Tagged(string tag) => new(Rows(1).GetEnumerator()) { Tag = tag };
        Expect.That(IdentitySet(Tagged("a"))).ToEqual(IdentitySet(Tagged("a")));
        Expect.That(IdentitySet(Tagged("a"))).Not.ToEqual(IdentitySet(Tagged("b")));

        Expect.That(IdentitySet(Looped())).ToEqual(IdentitySet(Looped()));

        var thrown = Fixtures.ThrownBy(() =>
            Expect.That(IdentitySet(OneShot(Endless()))).ToEqual(IdentitySet(OneShot(Endless())))
        );
        Assert.Equal("INVALID_ARGUMENT", thrown.Code);

        static OneShotIterator Looped()
        {
            OneShotIterator? holder = null;
            IEnumerator<object?> YieldsSelf()
            {
                yield return holder;
            }

            holder = new OneShotIterator(YieldsSelf());
            return holder;
        }

        static IEnumerable<object?> Endless()
        {
            while (true)
            {
                yield return 1;
            }
        }
    }

    [Fact]
    public void Can_move_an_earlier_match_to_accommodate_a_more_specific_expectation()
    {
        Expect
            .That(new HashSet<object> { new { id = 1 }, new { id = 2 } })
            .ToEqual(new HashSet<object> { Expect.Any(typeof(object)), new { id = 1 } });
        Expect
            .That(
                new Dictionary<object, string>(ReferenceEqualityComparer.Instance)
                {
                    [new { id = 1 }] = "a",
                    [new { id = 1 }] = "b",
                }
            )
            .ToEqual(
                new Dictionary<object, string>(ReferenceEqualityComparer.Instance)
                {
                    [new { id = 1 }] = "b",
                    [new { id = 1 }] = "a",
                }
            );
    }

    [Fact]
    public void Compares_entries_that_refer_back_to_their_collections()
    {
        var left = new HashSet<object>();
        var right = new HashSet<object>();
        left.Add(new { parent = left });
        right.Add(new { parent = right });
        Expect.That(left).ToEqual(right);
        right.Clear();
        right.Add(new { parent = new HashSet<object>() });
        Expect.That(left).Not.ToEqual(right);
    }

    private static HashSet<object> IdentitySet(params object[] items) => new(items, ReferenceEqualityComparer.Instance);

    private static Dictionary<object, object?> IdentityMap(params (object Key, object? Value)[] entries)
    {
        var map = new Dictionary<object, object?>(ReferenceEqualityComparer.Instance);
        foreach (var (key, value) in entries)
        {
            map[key] = value;
        }

        return map;
    }

    private static OneShotIterator OneShot(IEnumerable<object?> source) => new(source.GetEnumerator());

    private static Action Throwing(Exception error) => () => throw error;

    private sealed class LinesException(object lines) : Exception("rejected")
    {
        public object Lines { get; } = lines;
    }

    /// <summary>An iterator that returns itself from <c>GetEnumerator</c>, so iterating it twice yields nothing the second time.</summary>
    private sealed class OneShotIterator(IEnumerator<object?> inner) : IEnumerable<object?>, IEnumerator<object?>
    {
        private readonly IEnumerator<object?> _inner = inner;

        /// <summary>An own property, as upstream's <c>Object.assign(rows(1), { tag })</c> gives its iterator.</summary>
        public string? Tag { get; init; }

        public static OneShotIterator From(params object?[] items) =>
            new(((IEnumerable<object?>)items).GetEnumerator());

        IEnumerator<object?> IEnumerable<object?>.GetEnumerator() => this;

        IEnumerator IEnumerable.GetEnumerator() => this;

        object? IEnumerator<object?>.Current => _inner.Current;

        object? IEnumerator.Current => _inner.Current;

        bool IEnumerator.MoveNext() => _inner.MoveNext();

        void IEnumerator.Reset() => throw new NotSupportedException();

        void IDisposable.Dispose() => _inner.Dispose();
    }
}
