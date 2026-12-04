// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E;

/// <summary>What <c>ToThrow</c> compares: a thrown value or a rejection against the caller's expectation (upstream's <c>thrown.ts</c>).</summary>
internal static class Thrown
{
    /// <summary>A thrown value's message as Jest reads it: the <c>Message</c> of an exception, else the value as text.</summary>
    private static string MessageOf(object? value) =>
        value switch
        {
            Exception error => error.Message,
            string text => text,
            null => "null",
            _ when ValueEquality.HasMembers(value) => ValueFormat.Of(value),
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        };

    /// <summary>Whether two exceptions have the same message and the same <c>InnerException</c> chain. A chain that came back to a pair already compared is the same loop.</summary>
    private static bool SameError(Exception wanted, Exception got)
    {
        // Pairs are compared by reference: an exception class may override Equals.
        var compared = new List<(Exception, Exception)>();
        Exception? left = wanted;
        Exception? right = got;
        while (true)
        {
            if (left!.Message != right!.Message)
            {
                return false;
            }

            if (left.InnerException is null || right.InnerException is null)
            {
                return left.InnerException is null && right.InnerException is null;
            }

            if (
                compared.Any(pair =>
                    ReferenceEquals(pair.Item1, left.InnerException)
                    && ReferenceEquals(pair.Item2, right.InnerException)
                )
            )
            {
                return true;
            }

            compared.Add((left.InnerException, right.InnerException));

            left = left.InnerException;
            right = right.InnerException;
        }
    }

    /// <summary>
    /// How the expectation reads after "to throw" in a failure; empty when any thrown value passes. Read before the call, so an expectation of
    /// no known kind is refused whether the function throws or not.
    /// </summary>
    public static string DescribeExpected(object? expected)
    {
        switch (expected)
        {
            case null:
                return string.Empty;
            case string text:
                return " an error with a message containing " + ValueFormat.Of(text);
            case Regex pattern:
                return " an error with a message matching " + ValueFormat.Of(pattern);
            case Type type:
                return " an instance of " + type.Name;
            case AsymmetricMatcher matcher:
                return " a value matching " + ValueFormat.Of(matcher);
            case Exception error:
                var cause = error.InnerException is null
                    ? ""
                    : " and the cause " + ValueFormat.Of(error.InnerException);
                return " an error with the message " + ValueFormat.Of(error.Message) + cause;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            "toThrow takes a string, a Regex, an exception class, an exception, or an asymmetric matcher, got "
                + ValueFormat.Of(expected)
        );
    }

    /// <summary>
    /// Jest's rules: a string is a substring of the message, a <see cref="Regex"/> tests it, a class is an <c>is</c> check, and an exception must have the
    /// same message and the same cause chain. A thrown value that is not an exception is read by its text.
    /// </summary>
    public static bool MatchesThrown(object? thrown, object? expected) =>
        expected switch
        {
            null => true,
            string text => MessageOf(thrown).Contains(text, StringComparison.Ordinal),
            Regex pattern => pattern.IsMatch(MessageOf(thrown)),
            Type type => type.IsInstanceOfType(thrown),
            AsymmetricMatcher matcher => matcher.AsymmetricMatch(thrown),
            Exception error => SameError(error, thrown as Exception ?? new Exception(MessageOf(thrown))),
            _ => false,
        };
}
