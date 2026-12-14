// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession operations')</c> (#3010's <c>guard</c>). Both tests are
/// partial: a C# <see cref="EngineSessionHandle"/> member is a delegate set once, so a getter that answers a different method on a second read, or a
/// class receiver, cannot be written. These check what holds in C#: the delegate that was set is the one called, once, and a member the handle lacks
/// is refused as <c>UNSUPPORTED_CAPABILITY</c>.
/// </summary>
public sealed class HandleSessionOperationsTests
{
    private static ITargetSession Open(EngineSessionHandle handle) =>
        EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = handle,
                EngineName = "toy",
                TargetName = "toy",
            }
        );

    [Fact]
    public async Task Partial_calls_the_navigation_method_it_checked_even_when_a_second_read_would_lose_it()
    {
        var sent = 0;
        var session = Open(
            new EngineSessionHandle
            {
                Dispose = _ => Task.CompletedTask,
                Navigate = (_, _) =>
                {
                    Interlocked.Increment(ref sent);
                    return Task.CompletedTask;
                },
            }
        );

        await session.App.OpenAsync("/example", Snapshot.Operation);

        Assert.Equal(1, sent);
        var bare = Open(new EngineSessionHandle { Dispose = _ => Task.CompletedTask });
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            bare.App.OpenAsync("/again", Snapshot.Operation)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }

    [Fact]
    public async Task Partial_reads_a_grouped_operation_once_and_keeps_its_class_receiver()
    {
        var keyboard = new CountingKeyboard();
        var session = Open(
            new EngineSessionHandle
            {
                Dispose = _ => Task.CompletedTask,
                Keyboard = new EngineKeyboard
                {
                    Type = (_, _) => Task.CompletedTask,
                    Press = (_, _) => Task.CompletedTask,
                    Dismiss = keyboard.Hide,
                },
            }
        );

        await session.Keyboard.DismissAsync(Snapshot.Operation);

        Assert.Equal(1, keyboard.Calls);
    }

    private sealed class CountingKeyboard
    {
        private int _calls;

        public int Calls => _calls;

        public Task Hide(EngineCall call)
        {
            Interlocked.Increment(ref _calls);
            return Task.CompletedTask;
        }
    }
}
