// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('a wait whose page call waits for the library')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class AWaitWhosePageCallWaitsForTheLibraryTests
{
    /// <summary>A tab whose page library install is answered only once <paramref name="release"/> runs; each library call after it is recorded by its op. Upstream's <c>heldInstall</c>.</summary>
    private static async Task<(FakeBrowser Browser, E2E.Bidi.Tab Tab, List<string> Calls)> HeldInstall(Task release)
    {
        var calls = new List<string>();
        var browser = await FakeBrowser.StartAsync(async command =>
        {
            var arguments = command.Params.TryGetProperty("arguments", out var found) ? found : default;
            if (arguments.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                await release;
                return FakeAnswer.Success(
                    """{"type":"success","realm":"r","result":{"type":"object","handle":"library"}}"""
                );
            }

            var json = System.Text.Json.JsonDocument.Parse(arguments[1].GetProperty("value").GetString()!).RootElement;
            lock (calls)
            {
                calls.Add(json[1].GetString()!);
            }

            return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"string","value":"true"}}""");
        });
        return (browser, new E2E.Bidi.Tab(browser.Driver, "top"), calls);
    }

    /// <summary>Runs <c>scrollIntoView</c> on a node of <paramref name="tab"/> within <paramref name="timeout"/>. Upstream's <c>scrollIntoViewOn</c>.</summary>
    private static Task ScrollIntoViewOn(E2E.Bidi.Tab tab, TimeSpan timeout)
    {
        var budget = new global::E2E.Bidi.Budget(
            new OperationContext(OperationOrigin.Test) { Timeout = timeout },
            "locator.scrollIntoView"
        );
        var home = new NodeHome(tab, "top", "n1");
        return budget.RunAsync(() =>
            E2E.Bidi.Actions.PerformOnNodeAsync(
                new ActionContext(".", _ => home),
                home,
                new LocatorAction.ScrollIntoView(),
                budget
            )
        );
    }

    /// <summary>
    /// .NET-only: runs one whole scroll that the install does not hold up, so the code the timed scrolls below run is compiled before their
    /// clocks start. Upstream's scrolls run on a warm runtime; a cold one spends more than the 25 ms the second test leaves between the end of
    /// the wait and the end of the operation.
    /// </summary>
    private static async Task WarmUp()
    {
        var (browser, tab, _) = await HeldInstall(Task.CompletedTask);
        await using var disposable = browser;
        await ScrollIntoViewOn(tab, TimeSpan.FromSeconds(10));
    }

    // The first call into a document waits for the page library's install; a reply after the wait ended must send no scroll.
    [Fact]
    public async Task Sends_no_scroll_of_scrollIntoView_once_its_operation_ended_during_the_install()
    {
        await WarmUp();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (browser, tab, calls) = await HeldInstall(held.Task);
        await using var disposable = browser;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            ScrollIntoViewOn(tab, TimeSpan.FromMilliseconds(50))
        );
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
        held.SetResult();
        await Task.Delay(20);
        lock (calls)
        {
            Assert.Empty(calls);
        }
    }

    // A wait gives up a little before its operation does: an install answered in between ends the wait as its own timeout, not as an engine failure.
    [Fact]
    public async Task Ends_the_wait_as_its_own_timeout_when_the_install_comes_after_the_wait_gave_up_but_before_the_operation_did()
    {
        await WarmUp();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (browser, tab, calls) = await HeldInstall(held.Task);
        await using var disposable = browser;

        // 400 ms: the wait gives up 40 ms before the operation.
        var scrolled = ScrollIntoViewOn(tab, TimeSpan.FromMilliseconds(400));
        _ = Task.Delay(375).ContinueWith(_ => held.SetResult(), TaskScheduler.Default);
        var failure = await Assert.ThrowsAsync<EngineException>(() => scrolled);
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        lock (calls)
        {
            Assert.Empty(calls);
        }
    }
}
