// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Subject = E2E.MobileExperimental.Links;

namespace E2E.MobileExperimental.Tests.Links;

/// <summary>.NET-only: <c>System.Uri</c> rewrites what upstream's <c>URL</c> keeps.</summary>
public sealed class HrefTests
{
    [Theory]
    [InlineData("myapp://OpenItem/AbC", "myapp://OpenItem/AbC")]
    [InlineData("MyApp://shop", "myapp://shop")]
    [InlineData("myapp://a/%7e%41?q=a b", "myapp://a/%7e%41?q=a%20b")]
    [InlineData("HTTPS:/Example.com/verify", "https://example.com/verify")]
    public void Keeps_a_custom_links_text_as_written(string input, string href) =>
        Assert.Equal(href, Subject.Href(Subject.LinkTarget(input)));

    [Fact]
    public void Refuses_a_malformed_custom_link_base_as_configuration()
    {
        var refused = Assert.Throws<ConfigurationException>(() => Subject.CheckLinkBase("shopapp://bad host"));
        Assert.Equal("INVALID_CONFIG", refused.Code);
    }
}
