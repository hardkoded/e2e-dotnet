// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;

namespace E2E.Bidi.Tests.State;

/// <summary>Ported from <c>describe('readState')</c> in upstream's <c>packages/bidi/tests/unit/state.test.ts</c>.</summary>
public sealed class ReadStateTests
{
    /// <summary>The bytes of a snapshot as <c>storage.get</c> hands it over.</summary>
    private static byte[] Stored(string envelope) => Encoding.UTF8.GetBytes(envelope);

    private const string Valid = """
        {"cookies":[{"name":"sid","value":{"type":"string","value":"secret-session"},"domain":"localhost","path":"/","httpOnly":true,"secure":false,"sameSite":"lax"}],"origins":[{"origin":"http://localhost:3000","localStorage":[["token","abc"]]}]}
        """;

    private static string Envelope(string data, string version = "1", string format = "e2e-bidi-storage") =>
        $$"""{"format":"{{format}}","version":{{version}},"data":{{data}}}""";

    [Fact]
    public void Reads_a_snapshot_this_engine_wrote()
    {
        var state = E2E.Bidi.State.ReadState(Stored(Envelope(Valid)));
        Assert.Equal(
            new StoredCookie("sid", new StoredBytes("string", "secret-session"), "localhost", "/", true, false, "lax"),
            Assert.Single(state.Cookies)
        );
        var origin = Assert.Single(state.Origins);
        Assert.Equal("http://localhost:3000", origin.Origin);
        Assert.Equal([new KeyValuePair<string, string>("token", "abc")], origin.LocalStorage);
    }

    [Fact]
    public void Refuses_bytes_that_are_not_a_snapshot()
    {
        Assert.Matches(
            "not a bidi storage snapshot",
            Assert.Throws<ConfigurationException>(() => E2E.Bidi.State.ReadState([0xff, 0xfe])).Message
        );
        Assert.Matches(
            "unsupported state format",
            Assert.Throws<ConfigurationException>(() => E2E.Bidi.State.ReadState(Stored("[1,2]"))).Message
        );
    }

    [Fact]
    public void Refuses_another_format_or_version()
    {
        Assert.Matches(
            "unsupported state format e2e-web-storage@1",
            Assert
                .Throws<ConfigurationException>(() =>
                    E2E.Bidi.State.ReadState(Stored(Envelope(Valid, format: "e2e-web-storage")))
                )
                .Message
        );
        Assert.Equal(
            "SESSION_INVALID",
            Assert.Throws<ConfigurationException>(() => E2E.Bidi.State.ReadState(Stored(Envelope(Valid, "2")))).Code
        );
    }

    [Theory]
    [InlineData("""{"origins":[]}""")] // no cookies list
    [InlineData("""{"cookies":[null],"origins":[]}""")] // a cookie that is null
    [InlineData("""{"cookies":[],"origins":[null]}""")] // an origin that is null
    [InlineData("""{"cookies":[{"name":"a","domain":"x"}],"origins":[]}""")] // a cookie with no value
    [InlineData("""{"cookies":[],"origins":[{"origin":"file:///etc","localStorage":[]}]}""")] // an opaque origin
    [InlineData("""{"cookies":[],"origins":[{"origin":"http://a","localStorage":[["k",1]]}]}""")] // a storage entry that is not a pair of strings
    public void Refuses_the_data_without_echoing_the_snapshot(string data)
    {
        var withMarker = JsonNode.Parse(data)!.AsObject();
        withMarker["marker"] = "secret-session";
        var error = Assert.Throws<ConfigurationException>(() =>
            E2E.Bidi.State.ReadState(Stored(Envelope(withMarker.ToJsonString())))
        );
        Assert.DoesNotContain("secret-session", error.Message, StringComparison.Ordinal);
        Assert.Equal("SESSION_INVALID", error.Code);
    }
}
