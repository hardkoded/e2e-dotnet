// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreClient = E2E.MobileExperimental.Core.IosXctest.Client;
using CoreProtocol = E2E.MobileExperimental.Core.IosXctest.Protocol;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Client;

/// <summary>Upstream's <c>ios_xctest/client.rs</c> tests.</summary>
public sealed class ClientTests
{
    /// <summary>A runner that sends and takes one byte at a time, so no read or write ever waits. The engine cancels at byte <paramref name="at"/>.</summary>
    private sealed class Trickle(byte[] reply, int at, CancelToken token) : IWire
    {
        private int _moved;
        private int _read;

        public int? Read(byte[] buffer)
        {
            Assert.False(token.IsCancelled, "a cancelled call reads no more");
            buffer[0] = reply[_read++];
            Step();
            return 1;
        }

        public int? Write(byte[] bytes, int offset, int count)
        {
            Assert.False(token.IsCancelled, "a cancelled call writes no more");
            Step();
            return 1;
        }

        public void Dispose() { }

        private void Step()
        {
            if (++_moved == at)
            {
                token.Cancel();
            }
        }
    }

    [Fact]
    public void A_cancel_ends_an_exchange_whose_every_read_and_write_makes_progress()
    {
        var sent = CoreProtocol.RequestFrame(new JsonObject { ["op"] = "tap", ["token"] = "secret" }).Length;
        var reply = Fakes.ReplyFrame(true, "null");

        bool CancelledAt(int at, Effect effect)
        {
            var token = new CancelToken();
            var call = new CoreCall("tap", TimeSpan.FromSeconds(60), token);
            var link = new Link(new Route.Tcp("127.0.0.1", 1), "secret");
            using var client = new CoreClient(link, new Trickle(reply, at, token));
            var failure = Fakes.Fails(() => client.Send(effect, new JsonObject { ["op"] = "tap" }, call));
            Assert.Equal(DriverErrorCode.Cancelled, failure.Code);
            return failure.Delivered;
        }

        Assert.False(CancelledAt(3, Effect.Act), "a part of a request is none");
        Assert.True(CancelledAt(sent, Effect.Act), "the runner has all of it");
        Assert.True(CancelledAt(sent + 3, Effect.Act));
        Assert.True(CancelledAt(sent + reply.Length, Effect.Act), "the answer came too late");
        Assert.False(CancelledAt(sent + reply.Length, Effect.Read));
    }
}
