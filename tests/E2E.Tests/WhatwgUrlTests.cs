// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests;

/// <summary>.NET-only: <c>WhatwgUrl</c> stands in for the <c>URL</c> upstream gets from Node, so no upstream <c>it</c> covers it.</summary>
public sealed class WhatwgUrlTests
{
    [Fact]
    public void Refuses_an_IPv6_host_with_a_zone_ID() => Assert.False(WhatwgUrl.CanParse("http://[fe80::1%12]/"));
}
