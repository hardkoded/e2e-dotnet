// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScreenPinning;

/// <summary>
/// An attempt on a fake engine (upstream's <c>attemptFixtures</c>, <c>tests/helpers/attempt-fixtures.ts</c>): the session whose <c>App</c>, <c>Screen</c>,
/// and <c>Context</c> a test reads back.
/// </summary>
internal static class ScreenPinningSession
{
    /// <summary>The app URL the fake serves (upstream's <c>FAKE_APP_URL</c>).</summary>
    public const string FakeAppUrl = "http://127.0.0.1:4599";

    /// <summary>The name of the target the attempt runs on.</summary>
    public const string Target = "fake";

    /// <summary>Starts an attempt on <paramref name="engine"/>, with a judge when a test asks the agent.</summary>
    public static Task<E2ESession> StartAsync(
        EngineHandle engine,
        IAgentModel? judge = null,
        TimeSpan? timeout = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine,
                BaseUrl = FakeAppUrl,
                TargetName = Target,
                TestTitle = "screens",
                CacheEnabled = false,
                Model = judge,
                Judge = judge,
                AssertionTimeout = timeout ?? TimeSpan.FromSeconds(2),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );

    /// <summary>The context of the session as the engine with screens gives it.</summary>
    public static WindowContext Windows(this E2ESession session) => (WindowContext)session.Context.Context!;

    /// <summary>What a call threw: some refusals are thrown before a task exists.</summary>
    public static async Task<Exception?> FailureAsync(Func<Task> act)
    {
        try
        {
            await act();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }
}
