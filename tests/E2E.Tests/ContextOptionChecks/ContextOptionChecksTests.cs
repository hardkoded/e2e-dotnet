// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ContextOptionChecks;

/// <summary>
/// .NET-only direct tests of <c>checkSignal</c> (<c>run/context-options.ts</c>): its refusal of a signal that is not an
/// <c>AbortSignal</c> cannot be reached through the typed <see cref="E2E.ContextOptions"/> record, so the upstream-ported
/// <c>context-create.test.ts</c> (<c>ContextCreateInsideATestTests</c>) cannot cover it. The name refusals are covered there.
/// </summary>
public sealed class ContextOptionChecksTests
{
    [Fact]
    public void AcceptsNoSignalAndACancellationTokenSignal()
    {
        E2E.ContextOptionChecks.CheckSignal("context.create()", null);
        using var cancelled = new CancellationTokenSource();
        E2E.ContextOptionChecks.CheckSignal("context.create()", cancelled.Token);
        E2E.ContextOptionChecks.CheckSignal("context.create()", (CancellationToken?)cancelled.Token);
        E2E.ContextOptionChecks.CheckSignal("context.create()", (CancellationToken?)null);
    }

    [Theory]
    [InlineData("context.create()")]
    [InlineData("launch")]
    public void RefusesASignalThatIsNotACancellationToken(string api)
    {
        var refused = Assert.Throws<TestException>(() => E2E.ContextOptionChecks.CheckSignal(api, "not a signal"));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal($"{api} signal must be an AbortSignal", refused.Message);
    }
}
