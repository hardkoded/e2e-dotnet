// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using CdpConnection = E2E.Electron.Cdp.Connection;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.HistoryCommitting;

/// <summary>
/// Ported from <c>describe('Electron history and reload during RenderDocument commit')</c> in upstream's
/// <c>packages/electron/tests/unit/history-committing.test.ts</c>: retrying top-level <c>Page.*</c> commands across Chromium's brief
/// RenderDocument commit gap (<c>-32000: Not attached to an active page</c>), while still failing immediately on other protocol errors or
/// when the call's budget expires.
/// </summary>
public sealed class ElectronHistoryAndReloadDuringRenderDocumentCommitTests
{
    private static readonly string CommittingError = Error(-32000, "Not attached to an active page");

    private static string Error(int code, string message) =>
        $"{{\"error\":{{\"code\":{code},\"message\":{JsonSerializer.Serialize(message)}}}}}";

    private static string Result(string json = "{}") => $"{{\"result\":{json}}}";

    private static string History(int currentIndex, params int[] ids) =>
        Result(
            JsonSerializer.Serialize(
                new
                {
                    currentIndex,
                    entries = ids.Select(id => new
                    {
                        id,
                        url = $"http://127.0.0.1/{(char)('a' + id - 1)}",
                        userTypedURL = $"http://127.0.0.1/{(char)('a' + id - 1)}",
                        title = ((char)('A' + id - 1)).ToString(),
                        transitionType = id == 1 ? "typed" : "link",
                    }),
                }
            )
        );

    /// <summary>A fake DevTools session whose handler answers each command with a result or a protocol error; counts every method.</summary>
    private sealed class ScriptedSession
    {
        private readonly ConcurrentDictionary<string, int> _counts = new();
        private Action<string> _receive = _ => { };

        public ScriptedSession(Func<string, int, JsonNode?, string> reply)
        {
            Connection = new CdpConnection(new Transport(this, reply));
            Session = Connection.Root;
        }

        public CdpConnection Connection { get; }

        public Session Session { get; }

        public int Count(string method) => _counts.GetValueOrDefault(method);

        private sealed class Transport(ScriptedSession owner, Func<string, int, JsonNode?, string> reply) : ITransport
        {
            public void Send(string message)
            {
                var sent = JsonNode.Parse(message)!.AsObject();
                var id = sent["id"]!.GetValue<long>();
                var method = sent["method"]!.GetValue<string>();
                var count = owner._counts.AddOrUpdate(method, 1, (_, seen) => seen + 1);
                var response = reply(method, count, sent["params"]);
                _ = Task.Run(() => owner._receive($"{{\"id\":{id},{response.TrimStart('{')}"));
            }

            public void OnMessage(Action<string> handler) => owner._receive = handler;

            public void OnClose(Action handler) { }

            public void Close() { }
        }
    }

    private static ElectronSurface RunningSurface(out WindowRegistry windows)
    {
        var options = ElectronOptionsResolver.Resolve(null);
        windows = new WindowRegistry();
        var dialogs = new DialogRouter(_ => { });
        var app = new AppProcess(options, windows, dialogs) { RunningOverride = true };
        return new ElectronSurface(options, app, windows, dialogs);
    }

    private static OperationContext Call(int timeoutMs) =>
        new(OperationOrigin.Test)
        {
            Signal = CancellationToken.None,
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
        };

    private static void Committed(PageTarget page) =>
        _ = Task.Run(() =>
        {
            page.DocumentChanged();
            page.MarkLoaded();
        });

    [Fact]
    public async Task Retries_Page_getNavigationHistory_on_32000_Not_attached_to_an_active_page_and_completes_back()
    {
        var surface = RunningSurface(out var windows);
        PageTarget? page = null;
        var scripted = new ScriptedSession(
            (method, count, parameters) =>
            {
                switch (method)
                {
                    case "Page.getNavigationHistory":
                        return count == 1 ? CommittingError : History(1, 1, 2);
                    case "Page.navigateToHistoryEntry":
                        Committed(page!);
                        return Result();
                    default:
                        return Result();
                }
            }
        );
        page = new PageTarget("1", scripted.Session, "http://127.0.0.1/b");
        windows.Add(page);

        await surface.BackAsync(Call(1_000));
        Assert.Equal(2, scripted.Count("Page.getNavigationHistory"));
        Assert.Equal(1, scripted.Count("Page.navigateToHistoryEntry"));
    }

    [Fact]
    public async Task Retries_Page_navigateToHistoryEntry_on_32000_and_withdraws_the_commit_mark_if_budget_expires()
    {
        var surface = RunningSurface(out var windows);
        var scripted = new ScriptedSession(
            (method, _, _) =>
                method switch
                {
                    "Page.getNavigationHistory" => History(1, 1, 2),
                    "Page.navigateToHistoryEntry" => CommittingError,
                    _ => Result(),
                }
        );
        windows.Add(new PageTarget("1", scripted.Session, "http://127.0.0.1/b"));

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => surface.BackAsync(Call(150)));
        Assert.Equal(EngineErrorCodes.OperationTimeout, failure.Code);
        Assert.True(scripted.Count("Page.navigateToHistoryEntry") >= 2);
    }

    [Fact]
    public async Task Does_not_retry_unrelated_protocol_errors_during_back()
    {
        var surface = RunningSurface(out var windows);
        var scripted = new ScriptedSession(
            (method, _, _) => method == "Page.getNavigationHistory" ? Error(-32000, "Internal error") : Result()
        );
        windows.Add(new PageTarget("1", scripted.Session, "http://127.0.0.1/b"));

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => surface.BackAsync(Call(500)));
        Assert.Equal(EngineErrorCodes.EngineFailure, failure.Code);
        Assert.Equal(1, scripted.Count("Page.getNavigationHistory"));
    }

    [Fact]
    public async Task Retries_Page_reload_on_32000_Not_attached_to_an_active_page_and_waits_for_load()
    {
        var surface = RunningSurface(out var windows);
        PageTarget? page = null;
        var scripted = new ScriptedSession(
            (method, count, parameters) =>
            {
                if (method == "Page.reload")
                {
                    if (count == 1)
                    {
                        return CommittingError;
                    }

                    Committed(page!);
                }

                return Result();
            }
        );
        page = new PageTarget("1", scripted.Session, "http://127.0.0.1/a");
        var window = windows.Add(page)!;

        await surface.ReloadWindowAsync(window, Call(1_000));
        Assert.Equal(2, scripted.Count("Page.reload"));
    }

    [Fact]
    public async Task Does_not_let_a_pre_retry_navigation_finishing_during_the_retry_wait_satisfy_reload()
    {
        var surface = RunningSurface(out var windows);
        PageTarget? page = null;
        var reloadedDocumentCommitted = false;
        var scripted = new ScriptedSession(
            (method, count, parameters) =>
            {
                if (method == "Page.reload")
                {
                    if (count == 1)
                    {
                        // Simulate the earlier navigation committing and loading during the 10ms retry wait.
                        Committed(page!);
                        return CommittingError;
                    }

                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(20);
                        Volatile.Write(ref reloadedDocumentCommitted, true);
                        page!.DocumentChanged();
                        page.MarkLoaded();
                    });
                }

                return Result();
            }
        );
        page = new PageTarget("1", scripted.Session, "http://127.0.0.1/a");
        var window = windows.Add(page)!;

        await surface.ReloadWindowAsync(window, Call(1_000));
        Assert.True(Volatile.Read(ref reloadedDocumentCommitted));
    }

    [Fact]
    public async Task Re_reads_history_when_Page_navigateToHistoryEntry_is_refused_after_a_new_entry_committed()
    {
        var surface = RunningSurface(out var windows);
        PageTarget? page = null;
        var requestedEntryIds = new ConcurrentQueue<int>();
        var scripted = new ScriptedSession(
            (method, count, parameters) =>
            {
                switch (method)
                {
                    case "Page.getNavigationHistory":
                        return count == 1 ? History(1, 1, 2) : History(2, 1, 2, 3);
                    case "Page.navigateToHistoryEntry":
                        requestedEntryIds.Enqueue(parameters!["entryId"]!.GetValue<int>());
                        if (count == 1)
                        {
                            return CommittingError;
                        }

                        Committed(page!);
                        return Result();
                    default:
                        return Result();
                }
            }
        );
        page = new PageTarget("1", scripted.Session, "http://127.0.0.1/b");
        windows.Add(page);

        await surface.BackAsync(Call(1_000));
        Assert.Equal(2, scripted.Count("Page.getNavigationHistory"));
        Assert.Equal([1, 2], requestedEntryIds.ToArray());
    }
}
