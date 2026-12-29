// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.NUnit.Tests.EngineContract;

namespace E2E.NUnit.Tests.SetupDependencies;

/// <summary>A setup test and the test that restores its session, in separate fixtures so NUnit's own order cannot run the setup first.</summary>
[Explicit("Run by SetupDependenciesTests")]
public sealed class DependencySetupFixture : SessionFixtureBase
{
    public static int Runs;

    [E2ESetup("save the dependency session", Saves = ["dependency"])]
    public async Task SaveDependencySession()
    {
        Interlocked.Increment(ref Runs);
        await SignInAsync("dependent");
        await SaveSessionAsync("dependency");
    }
}

/// <summary>The consumer of <see cref="DependencySetupFixture"/>. Its class comes first by name, so NUnit would run it before the setup.</summary>
[Explicit("Run by SetupDependenciesTests")]
public sealed class AConsumerFixture : SessionFixtureBase
{
    public static string? Seen;

    [Test]
    [E2ESession("dependency")]
    public async Task Consumes_the_dependency_session() => Seen = await SignedInAsync();

    [Test]
    [E2ESession("dependency")]
    public async Task Consumes_the_dependency_session_again() => Seen = await SignedInAsync();
}

/// <summary>A setup that fails before it saves, and a consumer of its session.</summary>
[Explicit("Run by SetupDependenciesTests")]
public sealed class BrokenSetupFixture : SessionFixtureBase
{
    public static int Runs;

    [E2ESetup("fail before saving", Saves = ["broken"])]
    public Task FailBeforeSaving()
    {
        Interlocked.Increment(ref Runs);
        throw new InvalidOperationException("sign-in is down");
    }

    [Test]
    [E2ESession("broken")]
    public Task Consumes_the_broken_session() => Task.CompletedTask;

    [Test]
    [E2ESession("broken")]
    public Task Consumes_the_broken_session_again() => Task.CompletedTask;
}

/// <summary>A setup that saves its session but whose dispose throws, and a consumer of its session.</summary>
[Explicit("Run by SetupDependenciesTests")]
public sealed class ThrowingDisposeSetupFixture : SessionFixtureBase, IDisposable
{
    public static int Runs;

    [E2ESetup("save then fail to dispose", Saves = ["throwing-dispose"])]
    public async Task SaveThenFailToDispose()
    {
        Interlocked.Increment(ref Runs);
        await SignInAsync("dependent");
        await SaveSessionAsync("throwing-dispose");
    }

    [Test]
    [E2ESession("throwing-dispose")]
    public Task Consumes_the_throwing_dispose_session() => Task.CompletedTask;

    public void Dispose() => throw new InvalidOperationException("dispose is down");
}

/// <summary>A setup test in a generic class, which discovery by reflection finds open.</summary>
[Explicit("Run by SetupDependenciesTests")]
[TestFixture(typeof(int))]
public sealed class GenericSetupFixture<T> : SessionFixtureBase
{
    [E2ESetup("save the generic session", Saves = ["generic"])]
    public async Task SaveGenericSession()
    {
        await SignInAsync(typeof(T).Name);
        await SaveSessionAsync("generic");
    }
}

/// <summary>A setup test in a class closed with two types, so neither says which one saves the session.</summary>
[Explicit("Run by SetupDependenciesTests")]
[TestFixture(typeof(int))]
[TestFixture(typeof(string))]
public sealed class TwiceClosedSetupFixture<T> : SessionFixtureBase
{
    [E2ESetup("save the twice closed session", Saves = ["twice-closed"])]
    public Task SaveTwiceClosedSession() => SaveSessionAsync("twice-closed");
}

/// <summary>The consumer of <see cref="TwiceClosedSetupFixture{T}"/>.</summary>
[Explicit("Run by SetupDependenciesTests")]
public sealed class TwiceClosedConsumerFixture : SessionFixtureBase
{
    [Test]
    [E2ESession("twice-closed")]
    public Task Consumes_the_twice_closed_session() => Task.CompletedTask;
}

/// <summary>The consumer of <see cref="GenericSetupFixture{T}"/>.</summary>
[Explicit("Run by SetupDependenciesTests")]
public sealed class GenericConsumerFixture : SessionFixtureBase
{
    public static string? Seen;

    [Test]
    [E2ESession("generic")]
    public async Task Consumes_the_generic_session() => Seen = await SignedInAsync();
}
