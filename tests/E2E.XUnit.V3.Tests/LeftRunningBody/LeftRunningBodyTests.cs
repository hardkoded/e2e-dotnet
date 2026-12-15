// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.XUnit.V3.Tests.EngineContract;

namespace E2E.XUnit.V3.Tests.LeftRunningBody;

/// <summary>
/// The adapter half of upstream's body poll scope (<c>runInPollScope(bodyPolls, mainWork)</c> in
/// <c>execute.ts</c>): the body xUnit runs is in the scope, so work it leaves running is cancelled when the scope
/// closes — in the teardown too — while the teardown itself still drives the app. .NET-only (the in-memory runner's
/// half is upstream's <c>extended-fixtures.test.ts</c>); no upstream <c>it</c> runs under an adapter.
/// </summary>
public sealed class LeftRunningBodyTests : IDisposable
{
    public void Dispose() => LeftRunningResults.Clear();

    [Fact]
    public async Task A_task_the_body_left_running_is_cancelled_in_the_teardown()
    {
        LeftRunningResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(LeftRunningBodyFixture));
        Assert.Equal("Pass", results[nameof(LeftRunningBodyFixture.The_body_leaves_a_task_running)].Result);
        var lines = await File.ReadAllLinesAsync(LeftRunningResults.OutcomePath);
        Assert.Equal(2, lines.Length);
        Assert.False(string.Equals(lines[0], "opened", StringComparison.Ordinal));
        Assert.Equal("True", lines[1]);
    }
}
