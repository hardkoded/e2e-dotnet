// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.IO.Pipes;
using E2E.Electron.Cdp;
using CdpConnection = E2E.Electron.Cdp.Connection;

namespace E2E.Electron.Tests.Connection;

/// <summary>Ported from <c>describe('a broken stream')</c> in upstream's <c>packages/electron/tests/unit/connection.test.ts</c>.</summary>
public sealed class ABrokenStreamTests
{
    [Fact]
    public async Task Closes_the_connection_on_a_frame_that_is_not_JSON_failing_what_is_pending()
    {
        using var fromBrowser = new AnonymousPipeServerStream(PipeDirection.Out);
        using var fromBrowserReader = new AnonymousPipeClientStream(PipeDirection.In, fromBrowser.ClientSafePipeHandle);
        var connection = new CdpConnection(Transports.PipeTransport(Stream.Null, fromBrowserReader));
        var pending = connection.Root.SendAsync("Browser.getVersion");
        var frame = System.Text.Encoding.UTF8.GetBytes("{\"id\":1,\"result\"\0");
        fromBrowser.Write(frame, 0, frame.Length);
        fromBrowser.Flush();
        var failure = await Assert.ThrowsAsync<ProtocolError>(() => pending).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Matches("connection closed", failure.Message);
        var later = await Assert.ThrowsAsync<ProtocolError>(() => connection.Root.SendAsync("Browser.getVersion"));
        Assert.Matches("connection closed", later.Message);
    }

    // Partial: upstream sends the command, then destroys the writer while the reply is pending. A .NET stream reports a broken writer only
    // when it is written to, so this test breaks the writer before the send; the failure after a successful send has no .NET counterpart.
    [Fact]
    public async Task Partial_Closes_the_connection_when_the_browser_can_no_longer_be_written_to()
    {
        var write = new BrokenWriteStream();
        using var fromBrowser = new AnonymousPipeServerStream(PipeDirection.Out);
        using var fromBrowserReader = new AnonymousPipeClientStream(PipeDirection.In, fromBrowser.ClientSafePipeHandle);
        var connection = new CdpConnection(Transports.PipeTransport(write, fromBrowserReader));
        var pending = connection.Root.SendAsync("Browser.getVersion");
        var failure = await Assert.ThrowsAsync<ProtocolError>(() => pending).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Matches("connection closed", failure.Message);
    }

    /// <summary>A write end whose reader is gone: upstream's <c>write.destroy(new Error('write EPIPE'))</c>.</summary>
    private sealed class BrokenWriteStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("write EPIPE");
    }
}
