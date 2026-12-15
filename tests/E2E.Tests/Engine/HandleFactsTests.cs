// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Helpers;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.Engine;

/// <summary>Upstream's <c>describe("a handle's facts")</c> (<c>engine.test.ts</c>): what a handle's <c>info</c> reports reaches the session's environment.</summary>
public sealed class HandleFactsTests
{
    private static EngineSessionOptions Over(Func<EngineCall, Task<IReadOnlyDictionary<string, string>>> info) =>
        new()
        {
            Engine = new EngineSessionHandle
            {
                Observe = (_, _) => Task.FromResult(Snapshot.Of([Snapshot.Node("n1", "Save")])),
                Info = info,
                Dispose = _ => Task.CompletedTask,
            },
            TargetName = "toy-target",
        };

    private static IReadOnlyDictionary<string, string>? Read(ITargetSession session) =>
        session.Environment.Read(text => text);

    [Fact]
    public async Task Give_up_on_a_handle_whose_info_ignores_its_budget_and_the_open_still_succeeds()
    {
        var clock = new FakeTimeProvider();
        var asked = new TaskCompletionSource();
        var opening = EngineSessionFactory.OpenEngineSessionAsync(
            Over(_ =>
            {
                asked.SetResult();
                return new TaskCompletionSource<IReadOnlyDictionary<string, string>>().Task;
            }),
            clock,
            CancellationToken.None
        );
        await asked.Task;

        clock.Advance(EngineSessionFactory.InfoBudget);
        var session = await opening;

        Assert.Null(Read(session));
        await session.CloseAsync(Snapshot.Operation);
    }

    [Fact]
    public async Task Are_read_again_as_the_attempt_settles_so_what_exists_only_once_the_page_opened_reaches_the_trace()
    {
        var page = false;
        var session = await EngineSessionFactory.OpenEngineSessionAsync(
            Over(_ =>
                Task.FromResult<IReadOnlyDictionary<string, string>>(
                    page
                        ? new Dictionary<string, string>
                        {
                            ["browser"] = "chromium 159",
                            ["user agent"] = "Mozilla/5.0",
                        }
                        : new Dictionary<string, string> { ["browser"] = "chromium 159" }
                )
            ),
            TimeProvider.System,
            CancellationToken.None
        );
        Assert.Equal(new Dictionary<string, string> { ["browser"] = "chromium 159" }, Read(session));

        page = true;
        await session.SettleAsync(Snapshot.Operation);

        Assert.Equal(
            new Dictionary<string, string> { ["browser"] = "chromium 159", ["user agent"] = "Mozilla/5.0" },
            Read(session)
        );
        await session.CloseAsync(Snapshot.Operation);
    }
}
