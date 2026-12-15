// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using Xunit.v3;

namespace E2E.XUnit.V3;

/// <summary>
/// Runs right after the test method, so the app is looked at the moment the body fails, as upstream does. The test
/// class is disposed after this, and a derived <c>DisposeAsync</c> is the teardown that could navigate away first.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class LooksBeforeTeardownAttribute : BeforeAfterTestAttribute
{
    // xUnit calls Before and After separately, with no call that wraps the body: Before names the body's poll scope in
    // this flow, as the in-memory runner's `runInPollScope(bodyPolls, mainWork)` does, so work the body leaves running
    // keeps it in its flow and reads an ended budget once the scope closes, whichever phase runs then. After clears it
    // again, so the dispose that follows — the teardown — runs out of the body's scope.
    public override void Before(MethodInfo methodUnderTest, IXunitTest test) =>
        PollScopes.SetCurrentPollScope(E2ETest.PollsOf(test));

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        PollScopes.SetCurrentPollScope(null);
        E2ETest.LookAtFailure(test);
    }
}
