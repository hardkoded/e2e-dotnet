// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// The shared replay and session setup of <c>agent-change-wait.test.ts</c> (upstream's <c>replayAndSave</c> and
/// <c>attemptFixtures</c>).
/// </summary>
internal static class ChangeWaitFixture
{
    private static readonly RecordedAction SaveTap = new()
    {
        Kind = "tap",
        Summary = "tap button \"Save\"",
        Role = "button",
        Name = "Save",
    };

    /// <summary>Replays <paramref name="actions"/> followed by <paramref name="save"/> and verifies the Done anchor.</summary>
    public static async Task ReplayAndSaveAsync(
        IEngine engine,
        IReadOnlyList<RecordedAction> actions,
        RecordedAction? save = null
    )
    {
        var entry = new CacheEntry
        {
            Route = LateRenderingEngine.EditorRoute,
            EndRoute = LateRenderingEngine.EditorRoute,
            Actions = [.. actions, save ?? SaveTap],
            Appeared = [new RecordedTarget { Role = "status", Text = "Done" }],
            Summary = "done",
            RecordedBy = "test",
        };
        var executor = new TestExecutor("test", (_, _) =>
            throw new InvalidOperationException("expected cached replay to finish without invoking the live executor")
        );
        await using var session = await StartAsync(engine, executor, new ServedTraceCache(entry), CacheMode.ReadOnly);
        await session.Context.Agent.ActAsync("edit the document");
    }

    /// <summary>Starts a session on the editor route (upstream's <c>attemptFixtures</c>).</summary>
    public static async Task<E2ESession> StartAsync(
        IEngine engine,
        IStepExecutor executor,
        IStepCache? cache,
        CacheMode mode
    )
    {
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(engine),
                AgentExecutor = executor,
                BaseUrl = "https://fixture.test",
                Cache = cache,
                CacheMode = mode,
                CacheEnabled = cache is not null,
                TestTitle = "the change wait after an agent action",
            }
        );
        try
        {
            await session.Context.Screen.NavigateAsync(LateRenderingEngine.EditorRoute);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }
}
