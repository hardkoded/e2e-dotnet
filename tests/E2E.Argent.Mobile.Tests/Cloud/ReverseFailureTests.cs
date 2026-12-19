// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile.Tests.Cloud;

/// <summary>Ports <c>describe('reverseFailure')</c> of <c>packages/argent-cloud/tests/unit/cloud.test.ts</c>.</summary>
public sealed class ReverseFailureTests
{
    [Fact]
    public void RetriesThePortForwardersGatewayTimeoutAndTakesATunnelALateSuccessOpenedAsDone()
    {
        Assert.Equal(
            ReverseVerdict.Retry,
            ArgentCloudClient.ReverseFailure(
                "argent-cloud reverse failed: error: port forwarder: POST /rules answered HTTP 504 Gateway Timeout"
            )
        );
        Assert.Equal(
            ReverseVerdict.Done,
            ArgentCloudClient.ReverseFailure(
                "argent-cloud reverse failed: error: tunnel already active for ABC port 8081"
            )
        );
        Assert.Equal(
            ReverseVerdict.Fatal,
            ArgentCloudClient.ReverseFailure("argent-cloud reverse failed: error: not logged in")
        );
    }
}
