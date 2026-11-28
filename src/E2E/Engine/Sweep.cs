// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>A lease whose release failed in <see cref="Sweep.ReleaseEachAsync"/>, with its error's message (upstream <c>SweepOutcome.failed</c>).</summary>
public sealed record SweepFailure(string Id, string Reason);

/// <summary>What <see cref="Sweep.ReleaseEachAsync"/> did with the leases a provider's sweep found (upstream <c>SweepOutcome</c>).</summary>
public sealed record SweepOutcome
{
    /// <summary>The leases the service still had open and released, in the order found.</summary>
    public required IReadOnlyList<string> Released { get; init; }

    /// <summary>The leases whose release failed, in the order found, each with its error's message.</summary>
    public required IReadOnlyList<SweepFailure> Failed { get; init; }
}

/// <summary>The release step every provider's <see cref="IBrowserProvider.SweepAsync"/> shares, whatever its service calls a lease (upstream <c>sweep.ts</c>).</summary>
public static class Sweep
{
    /// <summary>
    /// Releases every lease a provider's sweep found at once, so a failed release never skips its siblings, and sorts them
    /// by outcome. <paramref name="release"/> resolves to whether the service still had the lease open: one already gone
    /// is neither released nor failed. The provider decides what a failure means, typically an error naming both lists and
    /// the service timeout that ends what it could not release (upstream <c>releaseEach</c>). A call that times out is a failed
    /// release; only a cancel of <paramref name="cancellationToken"/> is rethrown.
    /// </summary>
    public static async Task<SweepOutcome> ReleaseEachAsync(
        IReadOnlyList<string> ids,
        Func<string, Task<bool>> release,
        CancellationToken cancellationToken = default
    )
    {
        var settled = await Task.WhenAll(
                ids.Select(async id =>
                {
                    // `async` so a release that throws before its first await is a failure like any other.
                    try
                    {
                        return (Id: id, Open: await release(id).ConfigureAwait(false), Error: (string?)null);
                    }
                    catch (Exception cause) when (!cancellationToken.IsCancellationRequested)
                    {
                        return (Id: id, Open: false, Error: cause.Message);
                    }
                })
            )
            .ConfigureAwait(false);
        return new SweepOutcome
        {
            Released = [.. settled.Where(result => result.Error is null && result.Open).Select(result => result.Id)],
            Failed =
            [
                .. settled
                    .Where(result => result.Error is not null)
                    .Select(result => new SweepFailure(result.Id, result.Error!)),
            ],
        };
    }
}
