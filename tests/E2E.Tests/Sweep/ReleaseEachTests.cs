// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Sweep;

/// <summary><c>describe('releaseEach')</c> of upstream <c>sweep.test.ts</c>: every lease released at once, sorted into released, already gone, and failed.</summary>
public sealed class ReleaseEachTests
{
    [Fact]
    public async Task Releases_every_lease_even_when_one_fails_and_leaves_out_the_ones_the_service_no_longer_had_PARTIAL_a_C_sharp_throw_is_always_an_exception_so_there_is_no_non_Error_reason()
    {
        var asked = new List<string>();

        var outcome = await E2E.Engine.Sweep.ReleaseEachAsync(["a", "b", "c", "d"], id =>
        {
            lock (asked)
            {
                asked.Add(id);
            }

            return id switch
            {
                "b" => throw new InvalidOperationException("internal"),
                "c" => throw new InvalidOperationException("not an error"),
                _ => Task.FromResult(id != "d"),
            };
        });

        Assert.Equal(["a", "b", "c", "d"], asked);
        Assert.Equal(["a"], outcome.Released);
        Assert.Equal([new SweepFailure("b", "internal"), new SweepFailure("c", "not an error")], outcome.Failed);
    }

    [Fact]
    public async Task Counts_a_release_that_throws_before_it_awaits_as_a_failure_not_an_escape()
    {
        var outcome = await E2E.Engine.Sweep.ReleaseEachAsync(["a", "b"], id =>
            id == "a" ? throw new InvalidOperationException("sync") : Task.FromResult(true)
        );

        Assert.Equal(["b"], outcome.Released);
        Assert.Equal([new SweepFailure("a", "sync")], outcome.Failed);
    }

    [Fact]
    public async Task Resolves_to_empty_lists_for_no_leases()
    {
        var outcome = await E2E.Engine.Sweep.ReleaseEachAsync([], _ => Task.FromResult(true));

        Assert.Empty(outcome.Released);
        Assert.Empty(outcome.Failed);
    }
}
