// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.OperationTimeoutSignal;

/// <summary>
/// .NET-only (no upstream <c>it</c>; upstream reads the abort reason of the call's signal): the boundary every Mobile command crosses reads
/// <see cref="OperationContext.TimeoutSignal"/> as upstream's <c>callAborted</c> does (#3495).
/// </summary>
public sealed class RunCommandTimeoutSignalTests
{
    private static Task<int> Hung(CancellationToken token) =>
        Task.Delay(Timeout.InfiniteTimeSpan, token).ContinueWith(_ => 0, TaskScheduler.Default);

    [Fact]
    public async Task A_command_the_operations_budget_cancelled_is_OPERATION_TIMEOUT()
    {
        using var timeout = new CancellationTokenSource();
        using var signal = new CancellationTokenSource();
        var run = DeviceErrors.RunCommandAsync("keyboard.dismiss", Hung, signal.Token, null, timeout.Token);
        await timeout.CancelAsync();
        await signal.CancelAsync();
        var error = await Assert.ThrowsAsync<EngineException>(() => run);
        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
    }

    [Fact]
    public async Task A_command_whose_input_went_out_when_the_budget_cancelled_it_may_have_committed()
    {
        using var timeout = new CancellationTokenSource();
        using var signal = new CancellationTokenSource();
        var run = DeviceErrors.RunCommandAsync("keyboard.dismiss", Hung, signal.Token, null, timeout.Token, () => true);
        await timeout.CancelAsync();
        await signal.CancelAsync();
        var error = await Assert.ThrowsAsync<EngineException>(() => run);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
    }

    [Fact]
    public async Task A_command_the_caller_cancelled_stays_CANCELLED()
    {
        using var signal = new CancellationTokenSource();
        var run = DeviceErrors.RunCommandAsync("keyboard.dismiss", Hung, signal.Token);
        await signal.CancelAsync();
        var error = await Assert.ThrowsAsync<EngineException>(() => run);
        Assert.Equal(EngineErrorCodes.Cancelled, error.Code);
    }
}
