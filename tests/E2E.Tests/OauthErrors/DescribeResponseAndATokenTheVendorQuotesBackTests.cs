// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json;
using E2E.OAuth;
using E2E.Tests.ProviderCredentials;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.OauthErrors;

/// <summary>The <c>describe('describeResponse and a token the vendor quotes back')</c> of upstream's <c>oauth/errors.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class DescribeResponseAndATokenTheVendorQuotesBackTests : ProviderEnvironment
{
    private const string Token = "oauth-access-token-5f2c9a71d3e84b60";

    // The token starts 10 characters before the 200-character cut, so a cut made first would leave its head.
    private static readonly string Padding = new('x', 190);

    [Fact]
    public async Task Redacts_the_token_before_cutting_a_body_that_is_not_JSON()
    {
        ProviderKeys.RegisterProviderKey("vendor.access-token", Token);
        var described = await DescribeAsync($"{Padding}{Token} trailing");
        Assert.Equal($"400: {Padding}<secret:ve", described);
        Assert.DoesNotContain("oauth-acce", described, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_the_token_before_cutting_a_JSON_body_that_names_no_failure()
    {
        ProviderKeys.RegisterProviderKey("vendor.access-token", Token);
        var body = JsonSerializer.Serialize(new { note = $"{new string('y', 180)}{Token}" });
        var described = await DescribeAsync(body);
        Assert.Equal(
            $"400: {body.Replace(Token, "<secret:vendor.access-token>", StringComparison.Ordinal)[..200]}",
            described
        );
        Assert.DoesNotContain("oauth-acce", described, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_the_token_in_the_failure_a_JSON_body_names()
    {
        ProviderKeys.RegisterProviderKey("vendor.access-token", Token);
        Assert.Equal(
            "400: invalid token <secret:vendor.access-token>",
            await DescribeAsync(JsonSerializer.Serialize(new { error = new { message = $"invalid token {Token}" } }))
        );
        Assert.Equal(
            "400: revoked <secret:vendor.access-token>",
            await DescribeAsync(
                JsonSerializer.Serialize(new { error = "invalid_grant", error_description = $"revoked {Token}" })
            )
        );
    }

    private static async Task<string> DescribeAsync(string body)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        return await TokenEndpoint.DescribeAsync(response, CancellationToken.None);
    }
}
