// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.TUnit.Tests.EngineContract;

namespace E2E.TUnit.Tests.LeftRunningBody;

/// <summary>
/// The adapter half of upstream's body poll scope (<c>runInPollScope(bodyPolls, mainWork)</c> in
/// <c>execute.ts</c>): the body the TUnit executor runs is in the scope, so work it leaves running is cancelled
/// when the scope closes — in the teardown too — while the teardown itself still drives the app. .NET-only (the
/// in-memory runner's half is upstream's <c>extended-fixtures.test.ts</c>); no upstream <c>it</c> runs under an adapter.
/// </summary>
public sealed class LeftRunningBodyTests
{
    [After(Class)]
    public static void RemoveResults() => LeftRunningResults.Clear();

    [Test]
    public async Task A_task_the_body_left_running_is_cancelled_in_the_teardown()
    {
        LeftRunningResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(LeftRunningBodyFixture));
        await Assert
            .That(results[nameof(LeftRunningBodyFixture.The_body_leaves_a_task_running)].Result)
            .IsEqualTo("Passed");
        var lines = await File.ReadAllLinesAsync(LeftRunningResults.OutcomePath);
        await Assert.That(lines.Length).IsEqualTo(2);
        await Assert.That(string.Equals(lines[0], "opened", StringComparison.Ordinal)).IsFalse();
        await Assert.That(lines[1]).IsEqualTo("True");
    }
}
