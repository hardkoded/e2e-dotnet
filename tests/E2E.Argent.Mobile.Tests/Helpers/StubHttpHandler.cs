// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile.Tests;

/// <summary>The network of a test: <c>fetch</c> stubbed by <c>vi.stubGlobal</c> upstream. Counts the requests it answers.</summary>
internal sealed class StubHttpHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
{
    private int _requests;

    public int Requests => Volatile.Read(ref _requests);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        Interlocked.Increment(ref _requests);
        return Task.FromResult(respond());
    }
}
