// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ContextOptionChecks;

/// <summary>
/// .NET-only direct tests of the extracted checks: upstream's <c>checkContextName</c> and <c>checkSignal</c>
/// (<c>run/context-options.ts</c>), which upstream covers only through <c>context.create()</c>
/// (<c>context-create.test.ts</c>, ported as <c>ContextCreateInsideATestTests</c>).
/// </summary>
public sealed class ContextOptionChecksTests
{
    [Theory]
    [InlineData("buyer")]
    [InlineData("guest-2")]
    [InlineData("context-1")]
    [InlineData("a_b.c-d")]
    public void AcceptsANameInTheFilenameAlphabet(string name)
    {
        Assert.Equal(name, E2E.ContextOptionChecks.CheckContextName(name));
    }

    [Fact]
    public void AcceptsANameOf64Characters()
    {
        var name = new string('a', 64);
        Assert.Equal(name, E2E.ContextOptionChecks.CheckContextName(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../up")]
    [InlineData("...")]
    [InlineData("has space")]
    [InlineData("has/slash")]
    public void RefusesANameOutsideTheFilenameAlphabet(string? name)
    {
        var refused = Assert.Throws<TestException>(() => E2E.ContextOptionChecks.CheckContextName(name));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Matches(@"^context\.create\(\) needs a name of 1 through 64", refused.Message);
    }

    [Fact]
    public void RefusesANameOf65Characters()
    {
        var refused = Assert.Throws<TestException>(() => E2E.ContextOptionChecks.CheckContextName(new string('a', 65)));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Matches("needs a name of 1 through 64", refused.Message);
    }

    [Theory]
    [InlineData("default", "that is the test's own")]
    [InlineData("Default", "that is the test's own")]
    [InlineData("launch-1", "a session opened with launch() is called that in the report")]
    [InlineData("Launch-2", "a session opened with launch() is called that in the report")]
    [InlineData("video", "the test's own video is called that")]
    [InlineData("Video", "the test's own video is called that")]
    public void RefusesANameTheReportAlreadyUses(string name, string why)
    {
        var refused = Assert.Throws<TestException>(() => E2E.ContextOptionChecks.CheckContextName(name));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal($"context.create() cannot name a context \"{name}\": {why}", refused.Message);
    }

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
