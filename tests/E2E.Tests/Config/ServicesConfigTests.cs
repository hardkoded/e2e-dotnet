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

    [Fact]
    public void Refuses_an_autoStart_that_is_not_a_boolean()
    {
        // C# refuses a non-boolean autoStart at compile time: DefineService takes bool?, so only null, true, and false compile.
        var method = Assert.Single(typeof(Define).GetMethods(), method => method.Name == nameof(Define.DefineService));
        var autoStart = Assert.Single(method.GetParameters(), parameter => parameter.Name == "autoStart");
        Assert.Equal(typeof(bool?), autoStart.ParameterType);
    }

    private static E2EConfig Parse(string json) =>
        E2EConfig.Parse(json, Directory.CreateTempSubdirectory("e2e-config-services-").FullName, _ => null);

    private static async IAsyncEnumerable<object> Once()
    {
        await Task.Yield();
        yield return new object();
    }
}
