// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Urls;

/// <summary>Upstream: packages/core/src/internal/urls.ts, navigationLabel (used by the surface-lifecycle labels).</summary>
public sealed class NavigationLabelTests
{
    [Fact]
    public void Strips_userinfo_query_and_fragment_from_an_absolute_url()
    {
        Assert.Equal(
            "https://example.test/verify",
            E2E.Internal.Urls.NavigationLabel("https://user:pw@example.test/verify?token=private#test")
        );
    }

    [Fact]
    public void Keeps_a_relative_url_as_written()
    {
        Assert.Equal("/@oskar", E2E.Internal.Urls.NavigationLabel("/@oskar"));
    }

    [Fact]
    public void Strips_query_and_fragment_from_an_absolute_url_without_credentials()
    {
        Assert.Equal(
            "https://example.test/verify",
            E2E.Internal.Urls.NavigationLabel("https://example.test/verify?token=private#test")
        );
    }

    [Fact]
    public void Returns_empty_for_null_or_a_trailing_userinfo_without_a_base()
    {
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel(null));
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel("/page:user@host"));
    }
}
