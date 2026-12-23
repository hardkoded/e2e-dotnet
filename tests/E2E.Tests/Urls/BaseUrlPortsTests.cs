// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Urls;

public sealed class BaseUrlPortsTests
{
    [Fact]
    public void Reads_explicit_and_scheme_default_ports()
    {
        Assert.Equal(443, E2E.Internal.Urls.PortOf(E2E.Internal.Urls.NormalizeBaseUrl("https://app.test")));
        Assert.Equal(3000, E2E.Internal.Urls.PortOf(E2E.Internal.Urls.NormalizeBaseUrl("http://localhost:3000")));
    }
}
