// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Tests.ContextOptionChecks;

/// <summary>
/// .NET-only direct tests of <c>checkSignal</c> (<c>run/context-options.ts</c>): its refusal of a signal that is not an
/// <c>AbortSignal</c> cannot be reached through the typed <see cref="E2E.ContextOptions"/> record, so the upstream-ported
/// <c>context-create.test.ts</c> (<c>ContextCreateInsideATestTests</c>) cannot cover it. The name refusals are covered there.
/// </summary>
public sealed class ContextOptionChecksTests
{
    [Fact]
    public void AcceptsNoSignalAndACancellationTokenSignal()
    {
        E2E.ContextOptionChecks.CheckSignal("context.create()", null);
        using var cancelled = new CancellationTokenSource();
        E2E.ContextOptionChecks.CheckSignal("context.create()", cancelled.Token);
        E2E.ContextOptionChecks.CheckSignal("context.create()", (CancellationToken?)cancelled.Token);
        E2E.ContextOptionChecks.CheckSignal("context.create()", (CancellationToken?)null);
    }

    [Theory]
    [InlineData("context.create()")]
    [InlineData("launch")]
    public void RefusesASignalThatIsNotACancellationToken(string api)
    {
        var refused = Assert.Throws<TestException>(() => E2E.ContextOptionChecks.CheckSignal(api, "not a signal"));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal($"{api} signal must be an AbortSignal", refused.Message);
    }

    /// <summary>.NET-only: checks of <c>checkOverrides</c> (<c>run/context-options.ts</c>) its typed <see cref="ContextOptions"/> reaches only through the public C# API.</summary>
    [Fact]
    public void RefusesOverridesThatAreNotObjectsOrContainASecretAndAcceptsPlainJsonSettings()
    {
        var refused = Assert.Throws<TestException>(() => E2E.ContextOptionChecks.CheckOverrides("launch", 42));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal("launch overrides must be an object", refused.Message);

        var array = Assert.Throws<TestException>(() =>
            E2E.ContextOptionChecks.CheckOverrides("launch", new object[] { "device" })
        );
        Assert.Equal("INVALID_ARGUMENT", array.Code);
        Assert.Equal("launch overrides must be an object", array.Message);

        var secret = Secret.Create("token", "123456");
        var denied = Assert.Throws<ConfigurationException>(() =>
            E2E.ContextOptionChecks.CheckOverrides("launch", new Dictionary<string, object?> { ["token"] = secret })
        );
        Assert.Equal("POLICY_DENIED", denied.Code);
        Assert.Equal("launch overrides must not contain a Secret", denied.Message);

        var plain = new Dictionary<string, object?> { ["device"] = "iPhone 17" };
        var taken = Assert.IsType<Dictionary<string, object?>>(E2E.ContextOptionChecks.CheckOverrides("launch", plain));
        plain["device"] = "iPhone 18";
        Assert.Equal("iPhone 17", taken["device"]);
    }

    /// <summary>.NET-only: a typed overrides object can hold what upstream's plain object cannot.</summary>
    [Fact]
    public void RefusesAFrameworkValueAndASecretInAPublicFieldOfTypedOverrides()
    {
        var date = Assert.Throws<TestException>(() =>
            E2E.ContextOptionChecks.CheckOverrides("launch", new { Since = DateTime.UnixEpoch })
        );
        Assert.Equal("INVALID_ARGUMENT", date.Code);
        Assert.Equal("launch overrides must be JSON-safe, found DateTime", date.Message);

        var denied = Assert.Throws<ConfigurationException>(() =>
            E2E.ContextOptionChecks.CheckOverrides("launch", new FieldOverrides())
        );
        Assert.Equal("POLICY_DENIED", denied.Code);
    }

    private sealed class FieldOverrides
    {
        public readonly Secret Token = Secret.Create("token", "123456");
    }

    /// <summary>.NET-only: an evaluate returns a <see cref="JsonElement"/>, which <c>checkOverrides</c> takes as the JSON it holds.</summary>
    [Theory]
    [InlineData("[\"device\"]")]
    [InlineData("\"device\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("null")]
    public void RefusesAJsonElementThatIsNotAnObject(string json)
    {
        var refused = Assert.Throws<TestException>(() =>
            E2E.ContextOptionChecks.CheckOverrides("launch", JsonElement.Parse(json))
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal("launch overrides must be an object", refused.Message);
    }

    /// <summary>.NET-only: the object form of the same.</summary>
    [Fact]
    public void AcceptsAJsonElementObject()
    {
        var element = JsonElement.Parse("{\"device\":\"iPhone 17\"}");
        var checkedElement = Assert.IsType<JsonElement>(E2E.ContextOptionChecks.CheckOverrides("launch", element));
        Assert.Equal("iPhone 17", checkedElement.GetProperty("device").GetString());
    }
}
