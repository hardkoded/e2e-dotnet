// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Revyl.Tests.Web.FakeRevyl;

namespace E2E.Revyl.Tests.Web;

/// <summary><c>describe('sweep')</c> of upstream <c>web.test.ts</c>: the sessions a dead worker left open.</summary>
public sealed class RevylBrowsersSweepTests : RevylTestBase
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Stops_the_sessions_of_the_run_a_dead_worker_never_released_and_only_those()
    {
        var provider = Provider();
        var released = await provider.AcquireAsync(Request(), None);
        var left = await provider.AcquireAsync(Request(slot: 1), None);
        await provider.ReleaseAsync(released, Context(), None);
        Revyl.Calls = [];

        Assert.Equal([left.Id], await provider.SweepAsync(Context(), None));
        Assert.Equal([$"POST /api/v1/execution/device/sessions/{left.Id}/stop"], Paths);
        Assert.Empty(await provider.SweepAsync(Context(), None));
        Assert.False(Directory.Exists(Path.Combine(Path.GetTempPath(), "e2e-revyl", RunId)));
    }

    [Fact]
    public async Task Never_touches_another_runs_sessions()
    {
        var provider = Provider();
        await provider.AcquireAsync(Request(), None);
        Revyl.Calls = [];

        Assert.Empty(await provider.SweepAsync(Context($"run-{Guid.NewGuid()}"), None));
        Assert.Empty(Stops);
    }

    [Fact]
    public async Task Stops_every_session_it_found_even_when_one_stop_fails_names_both_and_names_only_the_ones_Revyl_still_had_open()
    {
        var provider = Provider();
        var first = await provider.AcquireAsync(Request(), None);
        var second = await provider.AcquireAsync(Request(slot: 1), None);
        var third = await provider.AcquireAsync(Request(slot: 2), None);
        Revyl[StopRoute] = call =>
            call.Url.Contains(second.Id, StringComparison.Ordinal)
                ? Json(new JsonObject { ["detail"] = "internal" }, 500)
            : call.Url.Contains(third.Id, StringComparison.Ordinal)
                ? Json(new JsonObject { ["detail"] = "Session already ended" }, 409)
            : Json(new JsonObject { ["ok"] = true });

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SweepAsync(Context(), None));

        Assert.Equal(
            $"stopped {first.Id}; could not stop {second.Id} (Revyl /api/v1/execution/device/sessions/:id/stop answered 500: internal), so Revyl ends each after 600 s idle",
            failed.Message
        );
        Assert.Equal([second.Id], Markers);
        Revyl[StopRoute] = _ => Json(new JsonObject { ["ok"] = true });
        Assert.Equal([second.Id], await provider.SweepAsync(Context(), None));
    }
}
