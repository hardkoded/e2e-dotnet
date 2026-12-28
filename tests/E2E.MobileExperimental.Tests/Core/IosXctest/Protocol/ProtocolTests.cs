// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreProtocol = E2E.MobileExperimental.Core.IosXctest.Protocol;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Protocol;

/// <summary>Upstream's <c>ios_xctest/protocol.rs</c> tests.</summary>
public sealed class ProtocolTests
{
    private static Reply Parse(byte[] frame)
    {
        var head = ReplyHead.Parse(frame.AsSpan(0, CoreProtocol.ReplyHeadSize));
        Assert.NotNull(head);
        return head.Value.Reply(frame.AsSpan(CoreProtocol.ReplyHeadSize));
    }

    [Fact]
    public void A_request_is_its_length_and_its_json()
    {
        var frame = CoreProtocol.RequestFrame(new JsonObject { ["op"] = "ping" });
        Assert.Equal("\0\0\0\r{\"op\":\"ping\"}", Encoding.UTF8.GetString(frame));
        var tooLong = new JsonObject { ["text"] = new string('x', CoreProtocol.LargestRequest) };
        var refused = Fakes.Fails(() => CoreProtocol.RequestFrame(tooLong));
        Assert.Equal(DriverErrorCode.InvalidArgument, refused.Code);
    }

    [Fact]
    public void The_proof_is_the_hmac_that_cryptokit_makes()
    {
        static string Hmac(byte[] key, string message) =>
            Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(message)));
        // RFC 4231, cases 2 and 6.
        Assert.Equal(
            "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843",
            Hmac("Jefe"u8.ToArray(), "what do ya want for nothing?")
        );
        var longKey = Hmac(
            Enumerable.Repeat((byte)0xaa, 131).ToArray(),
            "Test Using Larger Than Block-Size Key - Hash Key First"
        );
        Assert.Equal("60e431591ee0b67f0d8a26aacbf5b77f8e0bc6213728c5140546040f0ee37f54", longKey);
        // The proof is that HMAC over the nonce, as `Server.swift` makes it.
        Assert.Equal(Hmac("token"u8.ToArray(), "e2e runner abc"), CoreProtocol.Prove("token", "abc"));
        Assert.NotEqual(CoreProtocol.Nonce(), CoreProtocol.Nonce());
    }

    [Fact]
    public void A_reply_splits_into_json_and_the_bytes_after_it()
    {
        byte[] blob = [0xff, 0xd8, (byte)'r', (byte)'a', (byte)'w'];
        var reply = Parse(Fakes.ReplyFrame(true, "[1,2]", blob));
        Assert.Equal([1u, 2u], reply.Read<uint[]>());
        Assert.Equal(blob, reply.Blob);
        Assert.Null(reply.Refusal());
    }

    [Fact]
    public void A_refusal_keeps_its_code_and_whether_input_went_out()
    {
        static DriverFailure Refused(string json) =>
            Parse(Fakes.ReplyFrame(false, json)).Refusal()!.IntoFailure("pressButton");
        var unsupported = Refused("""{"code":"UNSUPPORTED_CAPABILITY","message":"no such button","delivered":false}""");
        Assert.Equal((DriverErrorCode.UnsupportedCapability, false), (unsupported.Code, unsupported.Delivered));
        Assert.Equal("pressButton: no such button", unsupported.Message);
        Assert.True(Refused("""{"code":"ENGINE_FAILURE","message":"lost","delivered":true}""").Delivered);
        // One that cannot be read says nothing about the input, so it must not be sent again.
        Assert.True(Refused("not json").Delivered);
    }

    [Fact]
    public void Bytes_from_something_else_on_the_port_are_no_reply()
    {
        Assert.Null(ReplyHead.Parse("HTTP/1.1 400 "u8));
        Assert.Null(ReplyHead.Parse("\0\0\0\u0001\0\0\0\0\u0002\0\0\0\0"u8));
    }
}
