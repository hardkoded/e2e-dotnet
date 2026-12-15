// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using E2E.Bidi.Install;
using E2E.Bidi.Launch;
using E2E.Engine;
using WebDriverBiDi;
using WebDriverBiDi.Protocol;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi.Tests;

/// <summary>A command the fake browser received. Upstream's <c>Sent</c> in <c>support/fake-browser.ts</c>.</summary>
/// <param name="Method">The command's method.</param>
/// <param name="Params">The command's parameters.</param>
internal sealed record Sent(string Method, JsonElement Params);

/// <summary>What a handle reported: its events, and apart from them its failures no step awaited. Upstream's <c>Heard</c>.</summary>
internal sealed class Heard
{
    /// <summary>The events the handle reported.</summary>
    public ConcurrentQueue<EngineEvent> Events { get; } = new();

    /// <summary>The failures no step awaited.</summary>
    public ConcurrentQueue<Exception> Errors { get; } = new();
}

/// <summary>
/// A browser the surface drives over a connection nothing real is behind: each test answers the commands it cares about. One tab is in front
/// of its window, as in a browser: the last one created in front, or the last one whose <c>browsingContext.activate</c> was answered, since a
/// browser has not moved a tab forward until it says so. <see cref="Front"/> names it, <see cref="BringToFront"/> is the browser putting one
/// there itself (a popup), and <see cref="Landed"/> is the tab each pointer or key input reached: the one in front as it arrived, as on Firefox,
/// whichever tab the command named. Upstream's <c>fakeBrowser()</c> in <c>tests/unit/support/fake-browser.ts</c>, with its other helpers.
/// </summary>
internal sealed class FakeBrowserSession
{
    private readonly ConcurrentQueue<Sent> _sent = new();
    private readonly ConcurrentQueue<string?> _landed = new();
    private readonly FakeConnection _connection;
    private int _next;
    private volatile string? _front;
    private int _closed;

    private FakeBrowserSession(BrowserName name)
    {
        _connection = new FakeConnection(HandleAsync);
        Driver = new BiDiDriver(TimeSpan.FromSeconds(5), new Transport(_connection));
        Browser = new LaunchedBrowser(
            name,
            "1",
            Driver,
            CdpEvents.Attach(Driver),
            Process.GetCurrentProcess(),
            () => "",
            () => null,
            () =>
            {
                Interlocked.Increment(ref _closed);
                return Task.CompletedTask;
            }
        );
    }

    /// <summary>The protocol session over the fake connection.</summary>
    public BiDiDriver Driver { get; }

    /// <summary>The launched browser the worker is given. Upstream's <c>browser</c>.</summary>
    public LaunchedBrowser Browser { get; }

    /// <summary>What a test answers a command of a method with, instead of the fallback. Upstream's <c>answers</c>.</summary>
    public ConcurrentDictionary<string, Func<JsonElement, Task<FakeAnswer>>> Answers { get; } = new();

    /// <summary>How many times the browser was asked to close.</summary>
    public int Closed => Volatile.Read(ref _closed);

    /// <summary>The tab in front of the window. Upstream's <c>front()</c>.</summary>
    public string? Front => _front;

    /// <summary>The tab each pointer or key input reached. Upstream's <c>landed</c>.</summary>
    public IReadOnlyList<string?> Landed => [.. _landed];

    /// <summary>Every command received, in order. Upstream's <c>sent</c>.</summary>
    public IReadOnlyList<Sent> AllSent => [.. _sent];

    /// <summary>.NET-only: the method of each response written, in the order written.</summary>
    public IReadOnlyList<string> AllResponses => [.. _connection.Responses];

    /// <summary>Starts a fake browser. Upstream's <c>fakeBrowser(name)</c>.</summary>
    public static async Task<FakeBrowserSession> StartAsync(BrowserName name = BrowserName.Chromium)
    {
        var fake = new FakeBrowserSession(name);
        await fake.Driver.StartAsync("ws://fake").ConfigureAwait(false);
        return fake;
    }

    /// <summary>The commands of one method received. Upstream's <c>calls(method)</c>.</summary>
    public IReadOnlyList<Sent> Calls(string method) => [.. _sent.Where(each => each.Method == method)];

    /// <summary>Answers each command of <paramref name="method"/> with <paramref name="answer"/>. Upstream's <c>answers.set</c>.</summary>
    public void Answer(string method, Func<JsonElement, FakeAnswer> answer) =>
        Answers[method] = parameters => Task.FromResult(answer(parameters));

    /// <summary>Answers each command of <paramref name="method"/> with a fixed answer.</summary>
    public void Answer(string method, FakeAnswer answer) => Answers[method] = _ => Task.FromResult(answer);

    /// <summary>Answers each command of <paramref name="method"/> when <paramref name="pending"/> settles. Upstream's <c>answers.set(method, () =&gt; deferred.promise)</c>.</summary>
    public void Stall(string method, TaskCompletionSource<FakeAnswer> pending) => Answers[method] = _ => pending.Task;

    /// <summary>Goes back to the fallback for <paramref name="method"/>. Upstream's <c>answers.delete</c>.</summary>
    public void Unanswer(string method) => Answers.TryRemove(method, out _);

    /// <summary>Sends an event. Upstream's <c>emit</c>.</summary>
    public void Emit(string method, string paramsJson) => _connection.Emit(method, paramsJson);

    /// <summary>Chromium's DevTools telling the mapper an execution context of <paramref name="frame"/> was created in <paramref name="session"/>. Upstream's <c>createdIn</c>.</summary>
    public void CreatedIn(string session, int id, string frame) =>
        Emit(
            "goog:cdp.Runtime.executionContextCreated",
            $$$$"""{"event":"Runtime.executionContextCreated","session":"{{{{session}}}}","params":{"context":{"id":{{{{id}}}},"origin":"http://app","name":"","uniqueId":"{{{{session}}}}.{{{{id}}}}","auxData":{"isDefault":true,"type":"default","frameId":"{{{{frame}}}}"""
                + "\"}}}}"
        );

    /// <summary>A console call with one string argument in execution context <paramref name="id"/> of <paramref name="session"/>, as the mapper forwards it from Chromium's DevTools. Upstream's <c>logIn</c>.</summary>
    public void LogIn(string session, int id, string type, string text) =>
        Emit(
            "goog:cdp.Runtime.consoleAPICalled",
            $$$"""{"event":"Runtime.consoleAPICalled","session":"{{{session}}}","params":{"type":"{{{type}}}","args":[{"type":"string","value":"{{{text}}}"}],"executionContextId":{{{id}}},"timestamp":0}}"""
        );

    /// <summary>A worker of <paramref name="type"/> attached under <paramref name="parent"/> with the DevTools session <paramref name="session"/>, started by <paramref name="frame"/> when it is a dedicated worker. Upstream's <c>attachedIn</c>.</summary>
    public void AttachedIn(string parent, string session, string type, string? frame = null) =>
        Emit(
            "goog:cdp.Target.attachedToTarget",
            $$$$"""{"event":"Target.attachedToTarget","session":"{{{{parent}}}}","params":{"sessionId":"{{{{session}}}}","waitingForDebugger":false,"targetInfo":{"targetId":"{{{{session}}}}-target","type":"{{{{type}}}}","title":"","url":"http://app/worker.js","attached":true,"canAccessOpener":false{{{{(frame is null ? "" : $",\"parentFrameId\":\"{frame}\"")}}}}}}}"""
        );

    /// <summary>An error nothing caught in execution context <paramref name="id"/> of <paramref name="session"/>, with <paramref name="stack"/> as its description. Upstream's <c>throwIn</c>.</summary>
    public void ThrowIn(string session, int id, string stack) =>
        Emit(
            "goog:cdp.Runtime.exceptionThrown",
            "{\"event\":\"Runtime.exceptionThrown\",\"session\":"
                + JsonSerializer.Serialize(session)
                + ",\"params\":{\"timestamp\":0,\"exceptionDetails\":{\"exceptionId\":1,\"text\":\"Uncaught\",\"lineNumber\":0,\"columnNumber\":0,\"executionContextId\":"
                + id.ToString(CultureInfo.InvariantCulture)
                + ",\"exception\":{\"type\":\"object\",\"subtype\":\"error\",\"className\":\"Error\",\"description\":"
                + JsonSerializer.Serialize(stack)
                + "}}}}"
        );

    /// <summary>The browser putting a tab in front itself (a popup). Upstream's <c>bringToFront</c>.</summary>
    public void BringToFront(string context) => _front = context;

    /// <summary>The connection closing under the browser, as a crash does. Upstream's <c>connection.shutDown(reason)</c>.</summary>
    public Task ShutDownAsync() => _connection.LoseAsync();

    /// <summary>The browser's own end, as a crash leaves it: its session no longer answers. Upstream's <c>browser.running = false</c>.</summary>
    public Task StopAsync() => Driver.StopAsync();

    /// <summary>A top-level context the browser reports created or destroyed. Upstream's <c>topLevel</c>.</summary>
    public static string TopLevel(string context, string userContext, string url = "about:blank") =>
        $$"""{"context":"{{context}}","parent":null,"url":"{{url}}","userContext":"{{userContext}}","children":null,"clientWindow":"w","originalOpener":null}""";

    private async Task<FakeAnswer> HandleAsync(FakeCommand command)
    {
        _sent.Enqueue(new Sent(command.Method, command.Params));
        if (command.Method == "input.performActions")
        {
            _landed.Enqueue(_front);
        }

        var answer = Answers.TryGetValue(command.Method, out var chosen)
            ? await chosen(command.Params).ConfigureAwait(false)
            : Fallback(command.Method, command.Params);
        if (command.Method == "browsingContext.activate" && answer is not FakeAnswer.Failed)
        {
            _front = command.Params.GetProperty("context").GetString();
        }

        return answer;
    }

    private FakeAnswer Fallback(string method, JsonElement parameters)
    {
        switch (method)
        {
            case "browser.createUserContext":
                return FakeAnswer.Success(
                    $$"""{"userContext":"uc{{Interlocked.Increment(ref _next).ToString(CultureInfo.InvariantCulture)}}"}"""
                );
            case "browsingContext.create":
                var context = $"tab{Interlocked.Increment(ref _next).ToString(CultureInfo.InvariantCulture)}";
                if (
                    !(
                        parameters.TryGetProperty("background", out var background)
                        && background.ValueKind == JsonValueKind.True
                    )
                )
                {
                    _front = context;
                }

                return FakeAnswer.Success($$"""{"context":"{{context}}"}""");
            case "script.addPreloadScript":
                return FakeAnswer.Success("""{"script":"preload"}""");
            case "script.callFunction" or "script.evaluate":
                return FakeAnswer.Success("""{"type":"success","result":{"type":"undefined"},"realm":"r"}""");
            case "session.subscribe":
                return FakeAnswer.Success("""{"subscription":"subscription"}""");
            default:
                return FakeAnswer.Success("{}");
        }
    }

    /// <summary>The options of an engine started on the fake: the executable is this process, which exists.</summary>
    public static ResolvedBidiOptions Resolve(BidiOptions? options = null) =>
        BidiOptionsResolver.ResolveOptions(
            (options ?? new BidiOptions()) with
            {
                ExecutablePath = Environment.ProcessPath,
            }
        );

    /// <summary>A worker started on the fake. Upstream's <c>startedWorker</c>, whose test files mock <c>launchBrowser</c>.</summary>
    public async Task<BidiWorker> StartedWorkerAsync(BidiOptions? options = null, bool headed = false) =>
        await BidiWorker
            .StartAsync(Resolve(options), StartOptions(headed, CancellationToken.None), (_, _) =>
                Task.FromResult(Browser)
            )
            .ConfigureAwait(false);

    /// <summary>A handle open on a worker started on the fake, with what it reports kept in <paramref name="heard"/>. Upstream's <c>started</c>.</summary>
    public async Task<BidiSurface> StartedAsync(BidiOptions? options = null, Heard? heard = null)
    {
        var worker = await StartedWorkerAsync(options).ConfigureAwait(false);
        return await worker.OpenSurfaceAsync(Listening(heard)).ConfigureAwait(false);
    }

    /// <summary>The options a worker starts with. Upstream's <c>startOptions</c>.</summary>
    public static EngineStartOptions<object?> StartOptions(bool headed, CancellationToken signal) =>
        new()
        {
            ProjectRoot = Directory.GetCurrentDirectory(),
            Headed = headed,
            Signal = signal,
            OnNotice = _ => { },
        };

    /// <summary>Open options that keep what the handle reports in <paramref name="heard"/>. Upstream's <c>listening</c>.</summary>
    public static SurfaceOpenOptions Listening(Heard? heard = null, CancellationToken signal = default)
    {
        heard ??= new Heard();
        return new SurfaceOpenOptions(signal, engineEvent =>
        {
            if (engineEvent is EngineEvent.Failure failure)
            {
                heard.Errors.Enqueue(failure.Cause);
            }
            else
            {
                heard.Events.Enqueue(engineEvent);
            }
        });
    }

    /// <summary>The call a test's step makes. Upstream's <c>operation</c>.</summary>
    public static OperationContext Operation(int timeoutMs = 5_000, string? screen = null) =>
        OperationContext.Test with
        {
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            Screen = screen,
        };

    /// <summary>What a cleanup is given. Upstream's <c>cleanup</c>.</summary>
    public static EngineDisposeOptions Cleanup => new() { Signal = CancellationToken.None };

    /// <summary>Waits until <paramref name="condition"/> holds. Upstream's <c>vi.waitFor</c>.</summary>
    public static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("the condition did not hold");
            }

            await Task.Delay(10).ConfigureAwait(false);
        }
    }
}
