// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;

namespace E2E.Bidi.Tests.StateRestore;

/// <summary>Ported from <c>describe('readState')</c> in upstream's <c>packages/bidi/tests/unit/state-restore.test.ts</c>.</summary>
public sealed class ReadStateTests
{
    private const string Cookie =
        """{"name":"sid","value":{"type":"string","value":"secret-session"},"domain":"localhost"}""";

    private static byte[] Stored(string data) =>
        Encoding.UTF8.GetBytes($$"""{"format":"e2e-bidi-storage","version":1,"data":{{data}}}""");

    [Fact]
    public void Reads_a_cookie_whose_optional_fields_are_left_out()
    {
        var state = E2E.Bidi.State.ReadState(Stored($$"""{"cookies":[{{Cookie}}],"origins":[]}"""));
        Assert.Equal(
            new StoredCookie("sid", new StoredBytes("string", "secret-session"), "localhost"),
            Assert.Single(state.Cookies)
        );
    }

    private static string WithCookie(string field, string value)
    {
        var cookie = JsonNode.Parse(Cookie)!.AsObject();
        cookie[field] = JsonNode.Parse(value);
        return $$"""{"cookies":[{{cookie.ToJsonString()}}],"origins":[]}""";
    }

    [Theory]
    [InlineData("path", "42")] // a cookie path that is not a string
    [InlineData("sameSite", "\"loose\"")] // a cookie sameSite the protocol does not name
    [InlineData("expiry", "-1")] // a cookie expiry that is not a whole number
    [InlineData("origin", "\"http://[\"")] // an origin that is no URL
    [InlineData("origin", "\"http://localhost:3000/app\"")] // an origin with a path
    public void Refuses_the_snapshot_before_any_state_changes_without_echoing_it(string field, string value)
    {
        var data =
            field == "origin"
                ? $$"""{"cookies":[],"origins":[{"origin":{{value}},"localStorage":[]}]}"""
                : WithCookie(field, value);
        var error = Assert.Throws<ConfigurationException>(() => E2E.Bidi.State.ReadState(Stored(data)));
        Assert.Equal("SESSION_INVALID", error.Code);
        Assert.DoesNotContain("secret-session", error.Message, StringComparison.Ordinal);
    }
}
