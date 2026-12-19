// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Config;

/// <summary>The <c>autoStart</c> cases of <c>describe('services')</c> in upstream's <c>config.test.ts</c> (e2e-inc/e2e#3223).</summary>
public sealed class ServicesConfigTests
{
    [Fact]
    public void Keeps_autoStart_on_a_service()
    {
        var service = Define.DefineService(_ => Once(), null, null, false);
        var config = Parse("{}").WithService("email", service);

        var (name, entry) = Assert.Single(config.ServiceEntries);
        Assert.Equal("email", name);
        Assert.Same(service, entry);
        Assert.False(entry.AutoStart);
        Assert.False(entry.StartsOnItsOwn);
    }

    [Fact(
        Skip = "autoStart is a bool? parameter in C#, so a non-boolean value like \"no\" is a compile-time error (.NET-only)"
    )]
    public void Refuses_an_autoStart_that_is_not_a_boolean()
    {
        throw new NotSupportedException();
    }

    private static E2EConfig Parse(string json) =>
        E2EConfig.Parse(json, Directory.CreateTempSubdirectory("e2e-config-services-").FullName, _ => null);

    private static async IAsyncEnumerable<object> Once()
    {
        await Task.Yield();
        yield return new object();
    }
}
