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
    public void Suppresses_a_first_segment_that_looks_like_userinfo_without_a_base()
    {
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel("123:sample-password@orders/42"));
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel("/demo-token@orders/42"));
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel("/user:secret@example/test"));
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel("/page:user@host"));
    }

    [Fact]
    public void Returns_empty_for_null()
    {
        Assert.Equal(string.Empty, E2E.Internal.Urls.NavigationLabel(null));
    }

    [Fact]
    public void Keeps_relative_paths_as_written_and_cuts_the_query_and_fragment()
    {
        Assert.Equal("/orders/42", E2E.Internal.Urls.NavigationLabel("/orders/42?token=secret"));
        Assert.Equal("/orders/alice@example.com", E2E.Internal.Urls.NavigationLabel("/orders/alice@example.com"));
    }

    [Fact]
    public void Clears_userinfo_of_a_schemeless_authority_and_of_a_custom_scheme_url()
    {
        Assert.Equal("https://host/x", E2E.Internal.Urls.NavigationLabel("https:/user:pass@host/x"));
        Assert.Equal("myapp://example/test", E2E.Internal.Urls.NavigationLabel("myapp://user:secret@example/test"));
    }
}
