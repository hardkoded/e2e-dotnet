// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.NavigateOptions;

/// <summary>.NET-only: the typed options object carries the engine keys upstream's `screen.navigate` forwards after it strips `timeout`.</summary>
public sealed class NavigateOptionsTests
{
    private sealed class AppOptions : ActionOptions
    {
        public string? App { get; init; }
    }

    [Fact]
    public void Forwards_the_engine_members_without_the_timeout()
    {
        var given = new AppOptions { App = "com.example", Timeout = TimeSpan.FromSeconds(5) };
        var forwarded = Assert.IsType<AppOptions>(E2E.Internal.Options.WithoutTimeout(given));
        Assert.Equal("com.example", forwarded.App);
        Assert.Null(forwarded.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(5), given.Timeout);
    }

    [Fact]
    public void Forwards_nothing_when_only_the_timeout_is_set()
    {
        Assert.Null(E2E.Internal.Options.WithoutTimeout(new ActionOptions { Timeout = TimeSpan.FromSeconds(5) }));
        Assert.Null(E2E.Internal.Options.WithoutTimeout(new AppOptions { Timeout = TimeSpan.FromSeconds(5) }));
    }
}
