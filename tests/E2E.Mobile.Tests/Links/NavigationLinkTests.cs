// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile.Tests.Links;

/// <summary>Upstream's <c>describe('navigationLink')</c> (<c>mobile/tests/unit/links.test.ts</c>).</summary>
public sealed class NavigationLinkTests
{
    [Fact]
    public void Joins_a_path_on_the_link_base_and_takes_http_s_or_the_base_scheme()
    {
        Assert.Equal("myapp://orders/42", DeviceLinks.NavigationLink("/orders/42", "myapp://").AbsoluteUri);
        Assert.Equal(
            "myapp://orders/42?tab=items",
            DeviceLinks.NavigationLink(" myapp://orders/42?tab=items ", "myapp://").AbsoluteUri
        );
        Assert.Equal(
            "https://shop.example.com/a",
            DeviceLinks.NavigationLink("https://shop.example.com/a", "myapp://").AbsoluteUri
        );
        Assert.Equal(
            "https://shop.example.com/app/orders/42",
            DeviceLinks.NavigationLink("/orders/42", "https://shop.example.com/app").AbsoluteUri
        );
    }

    [Fact]
    public void Refuses_tel_sms_another_app_and_the_schemes_every_link_refuses_so_a_screen_cannot_have_the_agent_dial_or_run_anything()
    {
        foreach (
            var bad in new[]
            {
                "tel:+15555550100",
                "sms:+15555550100?body=hi",
                "shortcuts://run-shortcut?name=x",
                "otherapp://pay",
                "file:///etc/passwd",
                "javascript:alert(1)",
                "data:text/html,x",
                "view-source:file:///etc/passwd",
            }
        )
        {
            var thrown = Assert.ThrowsAny<ConfigurationException>(() => DeviceLinks.NavigationLink(bad, "myapp://"));
            Assert.Equal("POLICY_DENIED", thrown.Code);
        }
    }

    [Fact]
    public void Without_a_link_base_opens_http_s_alone_and_needs_the_base_for_a_path()
    {
        Assert.Equal(
            "https://shop.example.com/a",
            DeviceLinks.NavigationLink("https://shop.example.com/a", null).AbsoluteUri
        );
        Assert.Equal(
            "POLICY_DENIED",
            Assert.Throws<ConfigurationException>(() => DeviceLinks.NavigationLink("myapp://orders/42", null)).Code
        );
        Assert.Equal(
            "APP_URL_REQUIRED",
            Assert.Throws<ConfigurationException>(() => DeviceLinks.NavigationLink("/orders/42", null)).Code
        );
    }

    [Fact]
    public void Refuses_a_link_with_credentials_without_echoing_them_a_path_joined_to_a_bare_scheme_among_them()
    {
        // `user:pass@host/path` reads as a link on the scheme `user:`, which navigate refuses as it refuses any other app's.
        var scheme = Assert.Throws<ConfigurationException>(() =>
            DeviceLinks.NavigationLink("user:pass@host/path", "myapp://")
        );
        Assert.Equal("POLICY_DENIED", scheme.Code);
        Assert.DoesNotContain("pass", scheme.Message, StringComparison.Ordinal);
        foreach (
            var (input, linkBase) in new (string, string?)[]
            {
                ("/user:pass@host/path", "myapp://"),
                ("user@host/path", "myapp://"),
                ("myapp://user:pass@host/path", "myapp://"),
                ("https://user:pass@shop.example.com/a", null),
            }
        )
        {
            var thrown = Assert.Throws<ConfigurationException>(() => DeviceLinks.NavigationLink(input, linkBase));
            Assert.Equal("POLICY_DENIED", thrown.Code);
            Assert.Equal("navigate refuses a link with credentials", thrown.Message);
        }
    }

    [Fact]
    public void Refuses_a_malformed_link_without_echoing_it()
    {
        var thrown = Assert.Throws<ConfigurationException>(() => DeviceLinks.NavigationLink("https://", null));
        Assert.Equal("POLICY_DENIED", thrown.Code);
        Assert.Equal("navigate needs a well-formed link", thrown.Message);
    }

    [Fact]
    public void Shares_the_refused_list_with_core_by_scheme_in_any_case()
    {
        Assert.True(E2E.Internal.Urls.IsRefusedLinkScheme("JavaScript:"));
        Assert.False(E2E.Internal.Urls.IsRefusedLinkScheme("shopapp:"));
    }
}
