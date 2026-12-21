// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.LeftRunningBody;

/// <summary>
/// The adapter half of upstream's body poll scope (<c>runInPollScope(bodyPolls, mainWork)</c> in
/// <c>execute.ts</c>): the body the NUnit wrapper runs is in the scope, so work it leaves running is cancelled
/// when the scope closes — in the teardown too — while the teardown itself still drives the app. .NET-only (the
/// in-memory runner's half is upstream's <c>extended-fixtures.test.ts</c>); no upstream <c>it</c> runs under an adapter.
/// </summary>
public sealed class LeftRunningBodyTests
{
    [Test]
    public void A_task_the_body_left_running_is_cancelled_in_the_teardown()
    {
        LeftRunningBodyFixture.Reset();
        var result = NestedRun.Run(nameof(LeftRunningBodyFixture.The_body_leaves_a_task_running));
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Passed), result.Message);
        Assert.That(LeftRunningBodyFixture.TeardownDroveApp, Is.True);
        Assert.That(LeftRunningBodyFixture.LateOutcome, Is.Not.Null.And.Not.EqualTo("opened"));
    }
}
