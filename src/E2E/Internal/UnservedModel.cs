// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Internal;

/// <summary>
/// Upstream's <c>internal/unserved-model.ts</c>: a model constructor's mark on a provider failure meaning the account cannot use the
/// model, with the explanation a user reads. Upstream marks the error with a well-known symbol; the port keys <see cref="Exception.Data"/>.
/// </summary>
internal static class UnservedModel
{
    private const string Key = "e2e.unserved-model.v1";

    /// <summary>Upstream's <c>markUnservedModel</c>: marks <paramref name="failure"/> as a model the account cannot use, with the explanation a user reads, and returns it.</summary>
    public static TFailure MarkUnservedModel<TFailure>(TFailure failure, string explanation)
        where TFailure : Exception
    {
        ArgumentNullException.ThrowIfNull(failure);
        failure.Data[Key] = explanation;
        return failure;
    }

    /// <summary>Upstream's <c>unservedModelExplanation</c>: the explanation <paramref name="failure"/>, or the last attempt of its spent retry chain, was marked with.</summary>
    public static string? UnservedModelExplanation(object? failure) =>
        LastAttempt(failure) is Exception attempt
        && attempt.Data.Contains(Key)
        && attempt.Data[Key] is string explanation
            ? explanation
            : null;

    /// <summary>
    /// The last attempt of a spent retry chain, else <paramref name="failure"/> itself; a chain the deadline cut short stays whole. The port's
    /// <c>ModelHttp</c> carries its <see cref="RetryError"/> as the inner exception of the <see cref="AgentException"/> it throws.
    /// </summary>
    private static object? LastAttempt(object? failure) =>
        failure switch
        {
            AgentException { InnerException: RetryError chain } => LastAttempt(chain),
            RetryError { Reason: not "abort", LastError: { } last } => last,
            _ => failure,
        };
}
