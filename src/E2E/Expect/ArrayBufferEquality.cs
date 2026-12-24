// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Upstream's <c>array-buffer-equality.ts</c>: compares raw bytes by content. A <see cref="Memory{T}"/> or <see cref="ReadOnlyMemory{T}"/>
/// of bytes is upstream's <c>ArrayBuffer</c>, and an <see cref="ArraySegment{T}"/> of bytes, a window over an array, is its <c>DataView</c>.
/// Without it they would be compared as the .NET values they are, by the array they point at. A <c>byte[]</c> is an array, compared item by item.
/// </summary>
internal static class ArrayBufferEquality
{
    public static bool IsArrayBuffer(object value) => value is Memory<byte> or ReadOnlyMemory<byte>;

    public static bool IsDataView(object value) => value is ArraySegment<byte>;

    /// <summary>Whether the two hold the same bytes; null when they are not both buffers or both views.</summary>
    public static bool? Compare(object actual, object expected)
    {
        if (IsArrayBuffer(actual) && IsArrayBuffer(expected))
        {
            return Contents(actual).SequenceEqual(Contents(expected));
        }

        if (actual is ArraySegment<byte> left && expected is ArraySegment<byte> right)
        {
            return left.AsSpan().SequenceEqual(right.AsSpan());
        }

        return null;
    }

    private static ReadOnlySpan<byte> Contents(object buffer) =>
        buffer is Memory<byte> memory ? memory.Span : ((ReadOnlyMemory<byte>)buffer).Span;
}
