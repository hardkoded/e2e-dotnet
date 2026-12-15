// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Bidi.Tests.Actions;

/// <summary>
/// Ported from <c>describe('wheel swipe')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>. The port's swipe moves the
/// pointer and wheels in two <c>input.performActions</c> calls where upstream's <c>wheelAt</c> sends one, so the order the first test
/// expects reads <c>input:pointer</c>, <c>input:wheel</c> where upstream's reads <c>input:pointer,wheel</c>.
/// </summary>
public sealed class WheelSwipeTests
{
    private const string MetricsAnswer =
        """{"type":"success","realm":"r","result":{"type":"string","value":"{\"width\":800,\"height\":600}"}}""";

    private const string NullAnswer = """{"type":"success","realm":"r","result":{"type":"string","value":"null"}}""";

    private static Task<ScriptedTab> StartAsync(bool syncFrameBeforeWheel, List<string> events) =>
        ScriptedTab.StartRawAsync(command => Task.FromResult(Answer(command, events)), syncFrameBeforeWheel);

    private static FakeAnswer Answer(FakeCommand command, List<string> events)
    {
        if (command.Method == "input.performActions")
        {
            var types = command
                .Params.GetProperty("actions")
                .EnumerateArray()
                .Select(source => source.GetProperty("type").GetString());
            events.Add($"input:{string.Join(",", types)}");
            return FakeAnswer.Success("{}");
        }

        if (command.Method != "script.callFunction")
        {
            return FakeAnswer.Success("{}");
        }

        if (command.Params.GetProperty("target").TryGetProperty("sandbox", out var sandbox))
        {
            events.Add($"sandbox:{sandbox.GetString()}");
            return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"undefined"}}""");
        }

        var arguments = command.Params.TryGetProperty("arguments", out var found) ? found : default;
        if (arguments.ValueKind != JsonValueKind.Array || arguments.GetArrayLength() != 2)
        {
            return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"null"}}""");
        }

        var name = arguments[0].GetProperty("value").GetString()!;
        events.Add($"page:{name}");
        return FakeAnswer.Success(name == "metrics" ? MetricsAnswer : NullAnswer);
    }

    private static Task SwipeDownAsync(E2E.Bidi.Tab tab, global::E2E.Bidi.Budget budget) =>
        budget.RunAsync(() =>
            E2E.Bidi.Actions.PerformAtPointAsync(
                tab,
                new Point(100, 120),
                new PointerAction.Swipe(ScrollDirection.Down),
                budget
            )
        );

    [Fact]
    public async Task Partial_Skips_pre_wheel_frame_sync_on_Chromium_and_runs_sandboxed_frame_sync_before_wheel_on_Firefox()
    {
        var chromium = new List<string>();
        await using (var page = await StartAsync(false, chromium))
        {
            using var budget = ActionsFixtures.BudgetFor("swipe");
            await SwipeDownAsync(page.Tab, budget);
        }

        var firefox = new List<string>();
        await using (var page = await StartAsync(true, firefox))
        {
            using var budget = ActionsFixtures.BudgetFor("swipe");
            await SwipeDownAsync(page.Tab, budget);
        }

        Assert.Equal(["page:metrics", "input:pointer", "input:wheel", "page:nextFrame"], chromium);
        Assert.Equal(["page:metrics", "sandbox:e2e-frame", "input:pointer", "input:wheel", "page:nextFrame"], firefox);
    }

    // .NET-only figure: upstream uses a 120 ms budget, which a loaded runner spends on installing the page library alone. At 600 ms the cap
    // (200 ms) is still below the budget. The assertions are upstream's unchanged.
    [Fact]
    public async Task Caps_a_stalled_pre_wheel_frame_sync_below_the_call_budget_so_wheel_still_dispatches()
    {
        var wheels = 0;
        var stalled = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var page = await ScriptedTab.StartRawAsync(
            command =>
            {
                if (command.Method == "input.performActions")
                {
                    if (
                        command
                            .Params.GetProperty("actions")
                            .EnumerateArray()
                            .Any(source => source.GetProperty("type").GetString() == "wheel")
                    )
                    {
                        Interlocked.Increment(ref wheels);
                    }

                    return Task.FromResult(FakeAnswer.Success("{}"));
                }

                if (
                    command.Params.TryGetProperty("target", out var target)
                    && target.TryGetProperty("sandbox", out var sandbox)
                    && sandbox.GetString() == "e2e-frame"
                )
                {
                    return stalled.Task;
                }

                var arguments = command.Params.TryGetProperty("arguments", out var found) ? found : default;
                var metrics =
                    arguments.ValueKind == JsonValueKind.Array
                    && arguments.GetArrayLength() == 2
                    && arguments[0].GetProperty("value").GetString() == "metrics";
                return Task.FromResult(FakeAnswer.Success(metrics ? MetricsAnswer : NullAnswer));
            },
            syncFrameBeforeWheel: true
        );
        using var budget = new global::E2E.Bidi.Budget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(600) },
            "swipe"
        );
        await SwipeDownAsync(page.Tab, budget);
        Assert.Equal(1, Volatile.Read(ref wheels));
        stalled.TrySetResult(FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"undefined"}}"""));
    }
}
