// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Bidi.Tests.PageLib;

/// <summary>
/// Ported from <c>describe('the library kept in each document')</c> in upstream's <c>packages/bidi/tests/unit/page-lib.test.ts</c>. Upstream
/// runs the sent source in <c>node:vm</c>; here it runs in <see cref="JsPage"/>.
/// </summary>
public sealed class TheLibraryKeptInEachDocumentTests
{
    private static Task<T?> ReadyState<T>(BrowserWithDocuments browser, string context) =>
        E2E.Bidi.PageLib.PageCallAsync<T>(browser.Driver, context, "readyState", []);

    private static string[] Shape(BrowserWithDocuments browser) =>
        browser.Commands.Select(command => command.Handle ?? (command.Args.Count == 0 ? "install" : "whole")).ToArray();

    private static string[] Kinds(BrowserWithDocuments browser) =>
        browser
            .Commands.Select(command =>
                command.Args.Count == 0 ? "install"
                : command.Declaration == E2E.Bidi.PageLib.LibraryCall ? "whole"
                : "by handle"
            )
            .ToArray();

    private static string[] Sent(BrowserWithDocuments browser) =>
        browser.Commands.Select(command => command.Args.Count == 0 ? "install" : command.Args[0]).ToArray();

    private static global::E2E.Bidi.Budget BudgetOf(int milliseconds, TimeProvider? clock = null) =>
        new(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(milliseconds) },
            "locator.dragTo",
            clock
        );

    private static Task<string?> Drag(BrowserWithDocuments browser) =>
        E2E.Bidi.PageLib.PageCallAsync<string>(browser.Driver, "top", "htmlDrag", [0, 0, 10, 10]);

    [Fact]
    public async Task Sends_the_library_once_per_document_and_calls_it_by_its_handle_after_that()
    {
        await using var browser = BrowserWithDocuments.Start();
        Assert.Equal("top#0", await ReadyState<string>(browser, "top"));
        Assert.Equal("top#0", await ReadyState<string>(browser, "top"));
        Assert.Equal("frame#0", await ReadyState<string>(browser, "frame"));
        var installs = browser.Commands.Where(command => command.Args.Count == 0);
        Assert.Equal(["top", "frame"], installs.Select(command => command.Context));
        var calls = browser.Commands.Where(command => command.Args.Count > 0);
        Assert.Equal(["library@top#0", "library@top#0", "library@frame#0"], calls.Select(command => command.Handle));

        // The library's source goes out with the installs only.
        foreach (var call in calls)
        {
            Assert.True(
                call.Declaration.Length < 200,
                $"a by-handle call sent {call.Declaration.Length} chars of declaration"
            );
        }

        Assert.True(installs.First().Declaration.Length > 10_000);
    }

    [Fact]
    public async Task Installs_again_in_the_document_a_navigation_put_in_place_of_the_one_it_kept_and_answers_from_it()
    {
        await using var browser = BrowserWithDocuments.Start();
        await ReadyState<string>(browser, "top");
        browser.Navigate("top");
        Assert.Equal("top#1", await ReadyState<string>(browser, "top"));
        Assert.Equal(["install", "library@top#0", "library@top#0", "install", "library@top#1"], Shape(browser));
    }

    [Fact]
    public async Task Two_calls_into_a_document_with_no_library_yet_share_one_install()
    {
        await using var browser = BrowserWithDocuments.Start();
        await Task.WhenAll(
            ReadyState<string>(browser, "top"),
            E2E.Bidi.PageLib.PageCallAsync<string>(browser.Driver, "top", "metrics", [])
        );
        Assert.Single(browser.Commands, command => command.Args.Count == 0);
    }

    [Fact]
    public async Task Sends_the_whole_library_with_the_call_when_the_browser_answers_an_install_with_no_handle()
    {
        await using var browser = BrowserWithDocuments.Start(_ => """{"type":"object"}""");
        Assert.Equal("top#0", await ReadyState<string>(browser, "top"));
        await ReadyState<string>(browser, "top");
        Assert.Equal(["install", "whole", "install", "whole"], Kinds(browser));
    }

    [Fact]
    public async Task Sends_the_whole_library_when_the_document_changes_under_the_call_twice()
    {
        BrowserWithDocuments? holder = null;
        await using var browser = BrowserWithDocuments.Start(context =>
        {
            // Each install lands in a document a navigation replaces before the call that follows it.
            var handle = $"library@{context}#stale";
            holder!.Navigate(context);
            return $$"""{"type":"object","handle":"{{handle}}"}""";
        });
        holder = browser;
        Assert.Equal("top#2", await ReadyState<string>(browser, "top"));
        Assert.Equal(["install", "by handle", "install", "by handle", "whole"], Kinds(browser));
    }

    [Fact]
    public async Task Installs_again_once_the_browser_destroyed_the_context()
    {
        await using var browser = BrowserWithDocuments.Start();
        await ReadyState<string>(browser, "top");
        await browser.DestroyAsync("top");
        await ReadyState<string>(browser, "top");
        Assert.Equal(2, browser.Commands.Count(command => command.Args.Count == 0));
    }

    [Fact]
    public async Task Drops_the_cached_handle_on_browsingContext_navigationStarted_and_keeps_a_handle_installed_before_load()
    {
        await using var browser = BrowserWithDocuments.Start();
        Assert.Equal("top#0", await ReadyState<string>(browser, "top"));
        await browser.StartNavigationAsync("top");

        // Installed between DOMContentLoaded and load: must survive the load event for the same document.
        Assert.Equal("top#1", await ReadyState<string>(browser, "top"));
        await browser.LoadAsync("top");
        Assert.Equal("top#1", await ReadyState<string>(browser, "top"));
        Assert.Equal(["install", "library@top#0", "install", "library@top#1", "library@top#1"], Shape(browser));
    }

    // The dispatcher is a function the call runs directly: nothing a page can replace takes it, and nothing set on it changes what it runs.
    [Fact]
    public async Task Installs_a_function_the_calls_after_it_run_directly()
    {
        await using var browser = BrowserWithDocuments.Start();
        await ReadyState<string>(browser, "top");
        using var page = new JsPage();
        page.Run("globalThis.document = { readyState: 'complete' };");
        page.Run($"globalThis.dispatcher = ({browser.Commands[0].Declaration})();");
        Assert.Equal("\"function\"", page.Json("typeof dispatcher"));
        Assert.Equal("\"\\\"complete\\\"\"", page.Settle("dispatcher('readyState', '[]')"));
        page.Run(
            "Function.prototype.call = Function.prototype.apply = () => 'forged'; Object.freeze = () => 'forged';"
        );
        page.Run($"globalThis.byHandle = ({browser.Commands[1].Declaration});");
        Assert.Equal("\"\\\"complete\\\"\"", page.Settle("Reflect.apply(byHandle, dispatcher, ['readyState', '[]'])"));
    }

    // On main the whole library went out with the input itself, before its timeout: an install the input waits for must not move it past that.
    [Fact]
    public async Task Sends_no_input_that_waited_for_an_install_past_the_end_of_its_operation()
    {
        var release = new TaskCompletionSource();
        await using var browser = BrowserWithDocuments.Start(holdInstall: release.Task);
        var budget = BudgetOf(20);
        var drag = budget.RunAsync(() => budget.SendAsync(() => Drag(browser)));

        // Nothing reached the page: the step is a plain timeout, which the harness may retry.
        var error = await Assert.ThrowsAsync<EngineException>(() => drag);
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        release.SetResult();
        await Task.Delay(50);
        Assert.Equal(["install"], Sent(browser));
    }

    [Fact]
    public async Task Sends_an_input_that_waited_for_an_install_while_its_operation_still_runs()
    {
        await using var browser = BrowserWithDocuments.Start();
        var budget = BudgetOf(5_000);
        Assert.Equal("top#0", await budget.RunAsync(() => budget.SendAsync(() => Drag(browser))));
        Assert.Equal(["install", "htmlDrag"], Sent(browser));
    }

    [Fact]
    public async Task Counts_an_input_whose_call_went_out_as_one_that_may_have_reached_the_page()
    {
        var held = new TaskCompletionSource();
        await using var browser = BrowserWithDocuments.Start(holdCall: held.Task);

        // .NET-only: a budget of 500 ms where upstream's is 20 ms. The first call of a process compiles the call path, and a test run in
        // parallel with others is slower still, so 20 ms can pass before the call goes out; the call is held, so it ends the budget all the same.
        var budget = BudgetOf(500);
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            budget.RunAsync(() => budget.SendAsync(() => Drag(browser)))
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
    }

    [Fact]
    public async Task Keeps_an_earlier_input_of_the_operation_counted_when_a_later_one_waits_for_an_install()
    {
        var release = new TaskCompletionSource();
        await using var browser = BrowserWithDocuments.Start(holdInstall: release.Task);
        // A fake clock: the budget's 20 ms must not lapse before the first input goes out, which a busy machine can let happen.
        var clock = new FakeTimeProvider();
        var budget = BudgetOf(20, clock);
        var drag = budget.RunAsync(async () =>
        {
            await budget.SendAsync(() => Task.FromResult<string?>(null));
            return await budget.SendAsync(() => Drag(browser));
        });
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!drag.IsCompleted && DateTime.UtcNow < deadline)
        {
            clock.Advance(TimeSpan.FromMilliseconds(25));
            await Task.Delay(10);
        }

        var error = await Assert.ThrowsAsync<EngineException>(() => drag.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        release.SetResult();
    }
}
