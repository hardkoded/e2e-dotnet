// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('toContainEqual')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. <c>stops at the first match, and refuses an iterator that is not
/// callable</c> is ported in part (<c>Partial_</c>): a .NET value has no <c>Symbol.iterator</c> to be a number or a getter, so only the first-match half
/// and the non-collection refusal remain.
/// </summary>
public sealed class ToContainEqualTests
{
    [Fact]
    public void Finds_an_item_by_toEqual_rules_in_an_array_or_a_Set()
    {
        Expect.That(new[] { new { sku = "a" }, new { sku = "b" } }).ToContainEqual(new { sku = "b" });
        Expect.That(new HashSet<object> { new { sku = "a" } }).ToContainEqual(new { sku = "a" });
        Expect.That(new[] { new { sku = "a", qty = 2 } }).ToContainEqual(Expect.ObjectContaining(new { sku = "a" }));
        Expect.That(new[] { new { sku = "a" } }).Not.ToContainEqual(new { sku = "c" });
        ReadOnlyMemory<byte> buffer = new byte[] { 1, 2 };
        ReadOnlyMemory<byte> other = new byte[] { 1, 3 };
        Expect
            .That(new object[] { buffer, new { sku = "b" } })
            .ToContainEqual((ReadOnlyMemory<byte>)new byte[] { 1, 2 });
        Expect.That(new HashSet<object> { buffer }).Not.ToContainEqual(other);
        Expect.That(new[] { new ArraySegment<byte>([1, 2]) }).ToContainEqual(new ArraySegment<byte>([1, 2]));
        Expect.That(new[] { new ArraySegment<byte>([1, 2]) }).Not.ToContainEqual(new ArraySegment<byte>([1, 3]));
        Expect.That(new[] { buffer }).ToContain((ReadOnlyMemory<byte>)new byte[] { 1, 2 });
        Expect.That(new[] { buffer }).Not.ToContain(other);
        Fixtures.FailsWith(
            () => Expect.That(new[] { buffer }).ToContainEqual(other),
            "expected [{}] to contain an item equal to {}"
        );
    }

    [Fact]
    public void Fails_with_the_collection_and_the_item()
    {
        Fixtures.FailsWith(
            () => Expect.That(new[] { new { sku = "a" } }).ToContainEqual(new { sku = "c" }),
            "expected [{\"sku\":\"a\"}] to contain an item equal to {\"sku\":\"c\"}"
        );
        Fixtures.FailsWith(
            () => Expect.That(new[] { new { sku = "a" } }).Not.ToContainEqual(new { sku = "a" }),
            "expected [{\"sku\":\"a\"}] not to contain an item equal to {\"sku\":\"a\"}"
        );
    }

    [Fact]
    public void Partial_stops_at_the_first_match()
    {
        static IEnumerable<object> Forever()
        {
            yield return new { sku = "a" };
            while (true)
            {
                yield return new { sku = "b" };
            }
        }

        Expect.That(Forever()).ToContainEqual(new { sku = "a" });
        Expect.That(Forever()).ToContain(new { sku = "a" });
    }

    [Fact]
    public void Refuses_a_value_that_is_not_a_collection_negated_too()
    {
        Fixtures.FailsWith(
            () => Expect.That("abc").ToContainEqual("a"),
            "toContainEqual requires a collection, got \"abc\""
        );
        Fixtures.FailsWith(() => Expect.That(1).Not.ToContainEqual(1), "toContainEqual requires a collection, got 1");
    }
}
