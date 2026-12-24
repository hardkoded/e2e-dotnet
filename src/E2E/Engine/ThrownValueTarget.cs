// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// One target the app log reads console calls and uncaught errors from: a page, or a dedicated worker or frame in another process under it. Upstream's CDP
/// engine attaches to each of these itself (<c>childAttached</c> in <c>web/src/chromium/page.ts</c>). A frame gets a session of its own from
/// Playwright, which opens none on a worker, so a worker is attached to through the page's session and reached with the protocol's
/// unflattened <c>Target</c> messages. Nothing is auto-attached: a page session that auto-attaches can leave Playwright unable to read a
/// popup's other-process frame.
/// </summary>
internal sealed class ThrownValueTarget
{
    // How long a command waits for its answer: a target stuck in a script answers none, and a closed page tells of no detach.
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(5);

    private readonly Func<string, Dictionary<string, object>, Task<JsonElement?>> _send;
    private readonly Func<ThrownValueTarget, JsonElement, Task<Action>> _thrown;
    private readonly Action<JsonElement> _console;
    private readonly Func<bool> _offline;
    private readonly Queue _queue;

    // The page's workers by their session, and its other-process frames; empty under a worker or a frame.
    private readonly ConcurrentDictionary<string, ThrownValueTarget> _workers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<IFrame, (ICDPSession Session, ThrownValueTarget Target)> _frames = new();
    private readonly ConcurrentDictionary<string, bool> _attached = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Task, bool> _attaching = new();
    private readonly System.Threading.SemaphoreSlim _attachingWorkers = new(1, 1);
    private readonly Dictionary<IFrame, Task> _frameWork = [];
    private readonly object _gate = new();
    private Task? _nextSweep;

    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement?>> _pending = new();
    private int _commands;
    private volatile bool _hasWorkers;
    private string? _targetId;

    private ThrownValueTarget(
        Func<string, Dictionary<string, object>, Task<JsonElement?>> send,
        Func<ThrownValueTarget, JsonElement, Task<Action>> thrown,
        Action<JsonElement> console,
        Func<bool> offline,
        Queue queue
    )
    {
        _send = send;
        _thrown = thrown;
        _console = console;
        _offline = offline;
        _queue = queue;
    }

    /// <summary>
    /// The target of <paramref name="session"/>, a page's. <paramref name="thrown"/> reads the <c>Runtime.ExceptionDetails</c> of each exception
    /// the page or a target under it reports, <paramref name="console"/> each <c>Runtime.consoleAPICalled</c>, in the order they came among
    /// them, and <paramref name="offline"/> says whether the context is offline.
    /// </summary>
    public static ThrownValueTarget Page(
        ICDPSession session,
        Func<ThrownValueTarget, JsonElement, Task<Action>> thrown,
        Action<JsonElement> console,
        Func<bool> offline
    ) => Listen(session, thrown, console, offline, new Queue());

    /// <summary>Takes in the dedicated workers and the other-process frames of <paramref name="page"/>, the ones it has and those to come.</summary>
    public void Follow(IPage page)
    {
        page.Worker += (_, _) =>
        {
            _hasWorkers = true;
            Attaching(AttachWorkersAsync());
        };
        page.FrameNavigated += (_, frame) =>
        {
            if (!ReferenceEquals(frame, page.MainFrame))
            {
                Attaching(InTurn(frame, () => AttachFrameAsync(page.Context, frame)));
            }
        };
        page.FrameDetached += (_, frame) => Attaching(InTurn(frame, () => DetachFrameAsync(frame)));
        foreach (var frame in page.Frames)
        {
            if (!ReferenceEquals(frame, page.MainFrame))
            {
                Attaching(InTurn(frame, () => AttachFrameAsync(page.Context, frame)));
            }
        }

        if (page.Workers.Count > 0)
        {
            _hasWorkers = true;
            Attaching(AttachWorkersAsync());
        }
    }

    /// <summary>Sends <paramref name="method"/> to this target. One that is gone or does not answer in time answers null.</summary>
    public async Task<JsonElement?> SendAsync(string method, Dictionary<string, object>? parameters = null)
    {
        var sent = _send(method, parameters ?? []);
        return await Task.WhenAny(sent, Task.Delay(AnswerWait)).ConfigureAwait(false) == sent
            ? await sent.ConfigureAwait(false)
            : null;
    }

    /// <summary>
    /// Completes once this target and every target under it answered a command, and so told what it threw before it, and all they told is
    /// handled.
    /// </summary>
    public async Task AnswerAsync()
    {
        await SendAsync("Runtime.getIsolateId").ConfigureAwait(false);
        // What began to attach by the time it answered is waited for, and a worker of a worker, which Playwright may not tell of, is found.
        await Task.WhenAll(_attaching.Keys).ConfigureAwait(false);
        if (_hasWorkers)
        {
            await AttachWorkersAsync().ConfigureAwait(false);
        }

        await Task.WhenAll(Below().Select(target => target.SendAsync("Runtime.getIsolateId"))).ConfigureAwait(false);
        await _queue.Tail.ConfigureAwait(false);
    }

    /// <summary>
    /// Cuts or restores the network of this target and every target under it. It waits for this target's own answer and fails with it; one
    /// under it is told as far as it is there and has a network of its own to cut.
    /// </summary>
    public Task EmulateNetworkAsync(bool offline) =>
        Task.WhenAll(
            Below()
                .Select(target => target.EmulateBelowAsync(offline))
                .Prepend(_send("Network.emulateNetworkConditions", NetworkConditions(offline)))
        );

    [SlopwatchSuppress("SW003", "The frame or worker is gone, so it has no network left to cut")]
    private async Task EmulateBelowAsync(bool offline)
    {
        try
        {
            await SendAsync("Network.emulateNetworkConditions", NetworkConditions(offline)).ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // Gone while it was told.
        }
    }

    private static Dictionary<string, object> NetworkConditions(bool offline) =>
        new()
        {
            ["offline"] = offline,
            ["latency"] = 0,
            ["downloadThroughput"] = -1,
            ["uploadThroughput"] = -1,
        };

    /// <summary>
    /// <paramref name="details"/> of a thrown object with a preview of it, which <c>Runtime.enable</c> leaves out of one thrown before it and its
    /// name is read from; as they came when the target no longer has it, or does not answer within <paramref name="wait"/>.
    /// </summary>
    public async Task<JsonElement> WithPreviewAsync(JsonElement details, TimeSpan wait)
    {
        if (
            !details.TryGetProperty("exception", out var exception)
            || !exception.TryGetProperty("objectId", out var objectId)
        )
        {
            return details;
        }

        var call = SendAsync(
            "Runtime.callFunctionOn",
            new Dictionary<string, object>
            {
                ["objectId"] = objectId.GetString()!,
                ["functionDeclaration"] = "function () { return this; }",
                ["generatePreview"] = true,
            }
        );
        if (
            await Task.WhenAny(call, Task.Delay(wait)).ConfigureAwait(false) != call
            || call.Status != TaskStatus.RanToCompletion
            || await call.ConfigureAwait(false) is not { } answer
            || !answer.TryGetProperty("result", out var result)
            || !result.TryGetProperty("preview", out var preview)
        )
        {
            return details;
        }

        var copy = JsonNode.Parse(details.GetRawText())!;
        copy["exception"]!["preview"] = JsonNode.Parse(preview.GetRawText());
        return JsonSerializer.SerializeToElement(copy);
    }

    /// <summary>Ends every wait on this target and those under it, which are gone.</summary>
    public void Detached()
    {
        foreach (var waiting in _pending.Values)
        {
            waiting.TrySetResult(null);
        }

        _pending.Clear();
        foreach (var target in Below())
        {
            target.Detached();
        }

        _workers.Clear();
        _frames.Clear();
    }

    private static ThrownValueTarget Listen(
        ICDPSession session,
        Func<ThrownValueTarget, JsonElement, Task<Action>> thrown,
        Action<JsonElement> console,
        Func<bool> offline,
        Queue queue
    )
    {
        var target = new ThrownValueTarget(
            (method, parameters) => session.SendAsync(method, parameters),
            thrown,
            console,
            offline,
            queue
        );
        foreach (
            var name in new[]
            {
                "Runtime.consoleAPICalled",
                "Runtime.exceptionThrown",
                "Target.receivedMessageFromTarget",
                "Target.detachedFromTarget",
            }
        )
        {
            session.Event(name)!.OnEvent += (_, parameters) =>
            {
                if (parameters is { } json)
                {
                    target.Receive(name, json);
                }
            };
        }

        return target;
    }

    // The frame sessions and the workers under this target.
    private IEnumerable<ThrownValueTarget> Below() =>
        _workers.Values.Concat(_frames.Values.Select(frame => frame.Target));

    // Keeps `attach` where an answer waits for it, so the target it is attaching is asked too.
    private void Attaching(Task attach)
    {
        _attaching[attach] = true;
        _ = attach.ContinueWith(
            done => _attaching.TryRemove(done, out _),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    // Attaches to each worker under the page or one of its other-process frames, and to each of theirs, that it is not attached to yet. Calls
    // made while one look waits for the one before share it.
    private Task AttachWorkersAsync()
    {
        lock (_gate)
        {
            return _nextSweep ??= Task.Run(SweepWorkersAsync);
        }
    }

    [SlopwatchSuppress("SW003", "The errors of a worker not attached to are still reported, as Playwright gives them")]
    private async Task SweepWorkersAsync()
    {
        await _attachingWorkers.WaitAsync().ConfigureAwait(false);
        try
        {
            lock (_gate)
            {
                _nextSweep = null;
            }

            _targetId ??= await TargetIdAsync().ConfigureAwait(false);
            if (await SendAsync("Target.getTargets").ConfigureAwait(false) is not { } answer)
            {
                return;
            }

            var under = new HashSet<string?>(_attached.Keys, StringComparer.Ordinal) { _targetId };
            foreach (var frame in _frames.Values)
            {
                under.Add(frame.Target._targetId);
            }

            var workers = answer
                .GetProperty("targetInfos")
                .EnumerateArray()
                .Where(info => info.GetProperty("type").GetString() == "worker")
                .Select(info =>
                    (
                        Id: info.GetProperty("targetId").GetString()!,
                        Parent: info.TryGetProperty("parentId", out var parent) ? parent.GetString() : null
                    )
                )
                .ToList();

            // A worker's own workers are under it, in whatever order they are listed.
            while (
                workers.FindIndex(worker => worker.Parent is not null && under.Contains(worker.Parent))
                    is var next
                        and >= 0
            )
            {
                var id = workers[next].Id;
                workers.RemoveAt(next);
                under.Add(id);
                if (_attached.TryAdd(id, true))
                {
                    await AttachWorkerAsync(id).ConfigureAwait(false);
                }
            }
        }
        catch (PlaywrightException)
        {
            // Refused, or the page is gone.
        }
        finally
        {
            _attachingWorkers.Release();
        }
    }

    // Waits for the attach alone, which the browser answers: what the worker is told next it takes in that order, so one busy in a script holds
    // back no other.
    [SlopwatchSuppress("SW003", "The errors of a worker not attached to are still reported, as Playwright gives them")]
    private async Task AttachWorkerAsync(string targetId)
    {
        JsonElement? answer = null;
        try
        {
            answer = await SendAsync(
                    "Target.attachToTarget",
                    new Dictionary<string, object> { ["targetId"] = targetId, ["flatten"] = false }
                )
                .ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // Gone since it was listed.
        }

        if (answer is not { } attached)
        {
            _attached.TryRemove(targetId, out _);
            return;
        }

        var sessionId = attached.GetProperty("sessionId").GetString()!;
        var worker = new ThrownValueTarget(
            (method, parameters) => SendToWorkerAsync(sessionId, method, parameters),
            _thrown,
            _console,
            _offline,
            _queue
        );
        _workers[sessionId] = worker;
        worker.Send("Runtime.enable");
        // Upstream pauses each worker until it listens (waitForDebuggerOnStart), so a worker that throws or closes right away is still
        // attached to in time and its error is read from its own session.
        worker.Send(
            "Target.setAutoAttach",
            new Dictionary<string, object>
            {
                ["autoAttach"] = true,
                ["waitForDebuggerOnStart"] = true,
                ["flatten"] = true,
            }
        );
        worker.Send("Runtime.runIfWaitingForDebugger");
        if (_offline())
        {
            worker.Send("Network.emulateNetworkConditions", NetworkConditions(true));
        }
    }

    private async Task<string?> TargetIdAsync() =>
        await SendAsync("Target.getTargetInfo").ConfigureAwait(false) is { } answer
            ? answer.GetProperty("targetInfo").GetProperty("targetId").GetString()
            : null;

    // Runs `work` on `frame` after what was asked of it before, so one session opens and closes at a time.
    private Task InTurn(IFrame frame, Func<Task> work)
    {
        lock (_gate)
        {
            var before = _frameWork.GetValueOrDefault(frame) ?? Task.CompletedTask;
            return _frameWork[frame] = before
                .ContinueWith(_ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
                .Unwrap();
        }
    }

    // Only a frame in another process has a session of its own; the page's session reads the others. A session that still answers stays; one
    // whose frame moved to another process is replaced, and the new one is told again what the document threw before.
    [SlopwatchSuppress("SW003", "A frame in the page's process, or one already gone, has no session to open")]
    private async Task AttachFrameAsync(IBrowserContext context, IFrame frame)
    {
        try
        {
            if (_frames.TryGetValue(frame, out var open))
            {
                if (await open.Target.AnswersAsync().ConfigureAwait(false))
                {
                    return;
                }

                await DetachFrameAsync(frame).ConfigureAwait(false);
            }

            var session = await context.NewCDPSessionAsync(frame).ConfigureAwait(false);
            var target = Listen(session, _thrown, _console, _offline, _queue);
            _frames[frame] = (session, target);
            await target.SendAsync("Runtime.enable").ConfigureAwait(false);
            target._targetId = await target.TargetIdAsync().ConfigureAwait(false);
            if (_offline())
            {
                await target.EmulateBelowAsync(true).ConfigureAwait(false);
            }
        }
        catch (PlaywrightException)
        {
            // Its errors are reported as Playwright gives them.
        }
    }

    private async Task<bool> AnswersAsync()
    {
        try
        {
            return await SendAsync("Runtime.getIsolateId").ConfigureAwait(false) is not null;
        }
        catch (PlaywrightException)
        {
            return false;
        }
    }

    [SlopwatchSuppress("SW003", "A session whose frame is gone is detached already")]
    private async Task DetachFrameAsync(IFrame frame)
    {
        if (!_frames.TryRemove(frame, out var gone))
        {
            return;
        }

        gone.Target.Detached();
        try
        {
            await gone.Session.DetachAsync().ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // Closed with its frame.
        }
    }

    private void Receive(string method, JsonElement parameters)
    {
        switch (method)
        {
            case "Runtime.exceptionThrown" when parameters.TryGetProperty("exceptionDetails", out var details):
                _queue.Add(_thrown(this, details));
                break;
            case "Runtime.consoleAPICalled" when parameters.TryGetProperty("args", out var args):
                var call = parameters;
                _queue.Add(Task.FromResult<Action>(() => _console(call)));
                // The arguments are read from what the event carries; the objects this session was handed are let go.
                foreach (var arg in args.EnumerateArray())
                {
                    if (arg.TryGetProperty("objectId", out var objectId))
                    {
                        Send(
                            "Runtime.releaseObject",
                            new Dictionary<string, object> { ["objectId"] = objectId.GetString()! }
                        );
                    }
                }

                break;
            case "Target.receivedMessageFromTarget"
                when parameters.TryGetProperty("sessionId", out var from)
                    && _workers.TryGetValue(from.GetString()!, out var sender):
                using (var message = JsonDocument.Parse(parameters.GetProperty("message").GetString()!))
                {
                    sender.Answered(message.RootElement.Clone());
                }

                break;
            case "Target.detachedFromTarget"
                when parameters.TryGetProperty("sessionId", out var gone)
                    && _workers.TryRemove(gone.GetString()!, out var worker):
                worker.Detached();
                break;
        }
    }

    private void Answered(JsonElement message)
    {
        if (message.TryGetProperty("id", out var id))
        {
            if (_pending.TryRemove(id.GetInt32(), out var waiting))
            {
                waiting.TrySetResult(message.TryGetProperty("result", out var result) ? result : null);
            }
        }
        else if (
            message.TryGetProperty("method", out var method) && message.TryGetProperty("params", out var parameters)
        )
        {
            Receive(method.GetString()!, parameters);
        }
    }

    private async Task<JsonElement?> SendToWorkerAsync(
        string sessionId,
        string method,
        Dictionary<string, object> parameters
    )
    {
        if (!_workers.TryGetValue(sessionId, out var worker))
        {
            return null;
        }

        var id = Interlocked.Increment(ref worker._commands);
        var answer = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        worker._pending[id] = answer;
        try
        {
            await SendAsync(
                    "Target.sendMessageToTarget",
                    new Dictionary<string, object>
                    {
                        ["sessionId"] = sessionId,
                        ["message"] = JsonSerializer.Serialize(
                            new
                            {
                                id,
                                method,
                                @params = parameters,
                            }
                        ),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // The worker is gone.
            answer.TrySetResult(null);
        }

        // Gone while the command was on its way, so no answer comes.
        if (!_workers.ContainsKey(sessionId))
        {
            answer.TrySetResult(null);
        }

        if (await Task.WhenAny(answer.Task, Task.Delay(AnswerWait)).ConfigureAwait(false) != answer.Task)
        {
            worker._pending.TryRemove(id, out _);
            return null;
        }

        return await answer.Task.ConfigureAwait(false);
    }

    // Sends without waiting, for a target that may be gone by the time it would answer.
    private void Send(string method, Dictionary<string, object>? parameters = null) =>
        _ = SendAsync(method, parameters)
            .ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );

    // The console calls and exceptions a page and the targets under it tell of, each read at once and handled one at a time in the order they came.
    private sealed class Queue
    {
        private readonly object _gate = new();

        public Task Tail { get; private set; } = Task.CompletedTask;

        public void Add(Task<Action> read)
        {
            lock (_gate)
            {
                Tail = Tail.ContinueWith(
                        _ =>
                            read.ContinueWith(
                                static done => done.GetAwaiter().GetResult()(),
                                CancellationToken.None,
                                TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default
                            ),
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    )
                    .Unwrap();
            }
        }
    }
}
