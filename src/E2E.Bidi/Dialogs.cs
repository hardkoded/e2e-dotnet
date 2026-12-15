// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DialogType = E2E.Engine.DialogType;

namespace E2E.Bidi;

/// <summary>A native dialog as a test's handler sees it. Upstream's <c>Dialog</c> in <c>dialogs.ts</c>.</summary>
public sealed class Dialog
{
    private readonly Func<string?, Task> _accept;
    private readonly Func<Task> _dismiss;

    internal Dialog(
        DialogType type,
        string message,
        string defaultValue,
        Func<string?, Task> accept,
        Func<Task> dismiss
    )
    {
        Type = type;
        Message = message;
        DefaultValue = defaultValue;
        _accept = accept;
        _dismiss = dismiss;
    }

    /// <summary>The native dialog kind, independent of its message.</summary>
    public DialogType Type { get; }

    /// <summary>The dialog's text.</summary>
    public string Message { get; }

    /// <summary>The text a prompt shows in its field before anyone types; empty for the other kinds.</summary>
    public string DefaultValue { get; }

    /// <summary>Accepts the dialog once, with <paramref name="text"/> in a prompt's field.</summary>
    public Task AcceptAsync(string? text = null) => _accept(text);

    /// <summary>Dismisses the dialog once.</summary>
    public Task DismissAsync() => _dismiss();
}

/// <summary>What answers dialogs: always accept, always dismiss, or a function that decides. Upstream's <c>DialogHandler</c>.</summary>
public sealed class DialogHandler
{
    private DialogHandler(bool? accept, Func<Dialog, Task>? function)
    {
        AcceptsAll = accept;
        Function = function;
    }

    /// <summary>Accepts every dialog.</summary>
    public static DialogHandler Accept { get; } = new(true, null);

    /// <summary>Dismisses every dialog.</summary>
    public static DialogHandler Dismiss { get; } = new(false, null);

    internal bool? AcceptsAll { get; }

    internal Func<Dialog, Task>? Function { get; }

    /// <summary>A handler that runs <paramref name="handler"/> for each dialog.</summary>
    public static implicit operator DialogHandler(Func<Dialog, Task> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return new DialogHandler(null, handler);
    }
}

/// <summary>One dialog the browser opened, and how to answer it. Upstream's <c>OpenedDialog</c>; <c>answer</c> is <paramref name="Answer"/>.</summary>
/// <param name="Type">The dialog kind.</param>
/// <param name="Message">The dialog's text.</param>
/// <param name="DefaultValue">The text a prompt shows in its field.</param>
/// <param name="Answer">Answers the dialog: accepts or dismisses it, with the text of a prompt.</param>
internal sealed record OpenedDialog(
    DialogType Type,
    string Message,
    string DefaultValue,
    Func<bool, string?, Task> Answer
);

/// <summary>
/// Native dialogs of one handle (alert, confirm, prompt, beforeunload), as the web engine routes them: the newest handler a test registered
/// answers each one, and a dialog with none is dismissed, so a page never hangs on one a test did not expect. Its failure goes to
/// <c>EngineOpenOptions.onEvent</c> as an <c>error</c> event at once, which core throws from the next step. Port of upstream's
/// <c>DialogRouter</c> in <c>packages/bidi/src/dialogs.ts</c>.
/// </summary>
internal sealed class DialogRouter
{
    private readonly Lock _gate = new();
    private readonly List<Task> _running = [];
    private readonly Action<Exception> _onError;
    private List<Registration> _handlers = [];

    /// <summary>Set once the handle closed: a handler still running reports nothing more.</summary>
    private bool _closed;

    /// <summary><paramref name="onError"/> takes the failure a dialog left: one nothing answered, or whose handler failed.</summary>
    public DialogRouter(Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);
        _onError = onError;
    }

    /// <summary>Registers a handler (the newest wins) and returns its unsubscribe.</summary>
    public Action Add(DialogHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var registration = new Registration(handler);
        lock (_gate)
        {
            _handlers = [.. _handlers, registration];
        }

        return () =>
        {
            lock (_gate)
            {
                _handlers = [.. _handlers.Where(entry => entry != registration)];
            }
        };
    }

    /// <summary>Resolves once every handler running now has returned.</summary>
    public async Task SettledAsync()
    {
        while (true)
        {
            Task[] running;
            lock (_gate)
            {
                running = [.. _running];
            }

            if (running.Length == 0)
            {
                return;
            }

            await Task.WhenAll(running.Select(Settled)).ConfigureAwait(false);
        }
    }

    /// <summary>Forgets every handler: the handle closed, and nothing it still runs reports.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _handlers = [];
            _closed = true;
        }
    }

    /// <summary>Routes one dialog to the newest handler. Upstream's <c>dispatch</c>.</summary>
    public void Dispatch(OpenedDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        // Registered before the handler starts: RouteAsync runs it synchronously, and a flush that looks between the handler's first
        // line and the registration would see nothing running.
        var registered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _running.Add(registered.Task);
        }

        var work = RouteAsync(dialog);
        _ = work.ContinueWith(
            finished =>
            {
                lock (_gate)
                {
                    _running.Remove(registered.Task);
                }

                registered.SetResult();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>A task that completes when <paramref name="work"/> does, however it ends. Upstream's <c>Promise.allSettled</c>.</summary>
    private static async Task Settled(Task work)
    {
        try
        {
            await work.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // allSettled: the outcome is the router's to read, not the waiter's.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }

    private static async Task<bool> AnsweredAsync(Task answer)
    {
        try
        {
            await answer.ConfigureAwait(false);
            return true;
        }
#pragma warning disable CA1031 // The answer's failure is reported where it is awaited; here only whether the browser took it matters.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    private async Task RouteAsync(OpenedDialog dialog)
    {
        DialogHandler? handler;
        lock (_gate)
        {
            handler = _handlers.Count == 0 ? null : _handlers[^1].Handler;
        }

        if (handler is null)
        {
            Fail(
                new EngineException(
                    EngineErrorCodes.InvalidState,
                    $"unhandled {TypeName(dialog.Type)} dialog: {dialog.Message}",
                    retryable: false
                )
            );
            await AnsweredAsync(Begin(dialog, false, null)).ConfigureAwait(false);
            return;
        }

        // The handler's one answer once it gave it, still in flight or settled.
        var answer = new Answer();
        var shown = new Dialog(
            dialog.Type,
            dialog.Message,
            dialog.DefaultValue,
            text => Call(dialog, answer, true, text),
            () => Call(dialog, answer, false, null)
        );
        try
        {
            if (handler.AcceptsAll is true)
            {
                await dialog.Answer(true, null).ConfigureAwait(false);
            }
            else if (handler.AcceptsAll is false)
            {
                await dialog.Answer(false, null).ConfigureAwait(false);
            }
            else
            {
                await handler.Function!(shown).ConfigureAwait(false);

                // A handler can return before the answer it started settles: the dialog is answered only once that answer is.
                if (answer.Given is { } given)
                {
                    await given.ConfigureAwait(false);
                }
                else
                {
                    // The router's dismissal is the dialog's one answer: a callback the handler kept and calls later is refused and never
                    // reaches the browser, where it could answer a newer prompt.
                    await AnsweredAsync(answer.Claim(() => Begin(dialog, false, null))).ConfigureAwait(false);
                    Fail(
                        new EngineException(
                            EngineErrorCodes.InvalidState,
                            $"dialog handler returned without calling accept or dismiss for {TypeName(dialog.Type)} dialog: {dialog.Message}",
                            retryable: false
                        ),
                        answer
                    );
                }
            }
        }
#pragma warning disable CA1031 // Whatever the handler throws is the failure the next step reports.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            Fail(
                cause is E2EException
                    ? cause
                    : new EngineException(
                        EngineErrorCodes.EngineFailure,
                        $"dialog handler failed: {cause.Message}",
                        retryable: false,
                        cause
                    ),
                answer
            );

            // A handler that failed while its answer was in flight (a second call beside the first) has answered: dismiss only when the
            // browser took none.
            var took = answer.Given is { } given && await AnsweredAsync(given).ConfigureAwait(false);
            if (!took)
            {
                await AnsweredAsync(answer.Claim(() => Begin(dialog, false, null))).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// The handler's call. A second call fails, as the web engine's does, and never reaches the browser; the router also reports that
    /// refusal, so a handler that does not await it (<c>_ = dialog.AcceptAsync()</c>) loses nothing. The first answer's failure is
    /// reported once the handler returns.
    /// </summary>
    private Task Call(OpenedDialog dialog, Answer answer, bool accept, string? text)
    {
        var started = answer.TryClaim(() => Begin(dialog, accept, text));
        if (started is not null)
        {
            return started;
        }

        var refused = new EngineException(
            EngineErrorCodes.InvalidState,
            $"the {TypeName(dialog.Type)} dialog was already answered",
            retryable: false
        );
        Fail(refused, answer);
        var failed = Task.FromException(refused);

        // The router reports this refusal itself, so a handler that drops the task (_ = dialog.AcceptAsync()) must not also raise it as an
        // unobserved task exception, where upstream's void promise rejection is not one either.
        _ = failed.Exception;
        return failed;
    }

    /// <summary>Sends the answer to the browser. A failure that is thrown before the first await is the answer's, not the caller's.</summary>
    private static Task Begin(OpenedDialog dialog, bool accept, string? text)
    {
        try
        {
            return dialog.Answer(accept, text);
        }
#pragma warning disable CA1031 // A throw from the answer is the answer's failure, which the caller reads where it awaits.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            return Task.FromException(cause);
        }
    }

    /// <summary>
    /// Hands <c>onError</c> a failure at once. A refused second answer reaches both the handler's call and, through a handler that awaited
    /// it, the catch in <see cref="RouteAsync"/>: it is reported once.
    /// </summary>
    private void Fail(Exception error, Answer? answer = null)
    {
        lock (_gate)
        {
            if (_closed || (answer is not null && !answer.Report(error)))
            {
                return;
            }
        }

        _onError(error);
    }

    private static string TypeName(DialogType type) =>
        type switch
        {
            DialogType.Alert => "alert",
            DialogType.Confirm => "confirm",
            DialogType.Prompt => "prompt",
            _ => "beforeunload",
        };

    private sealed record Registration(DialogHandler Handler);

    /// <summary>The one answer a dialog gets: claimed once, started under the claim so a second caller never sees it unset.</summary>
    private sealed class Answer
    {
        private readonly Lock _gate = new();
        private readonly HashSet<Exception> _reported = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// Whether <paramref name="error"/> is new to this dialog. A refused second answer reaches both the handler's call and, through a
        /// handler that awaited it, the catch: it is reported once. Upstream's per-dispatch <c>reported</c> set.
        /// </summary>
        public bool Report(Exception error)
        {
            lock (_gate)
            {
                return _reported.Add(error);
            }
        }

        /// <summary>The answer once it was given, still in flight or settled.</summary>
        public Task? Given { get; private set; }

        /// <summary>Starts the answer when none was given and answers it; null when one was.</summary>
        public Task? TryClaim(Func<Task> start)
        {
            lock (_gate)
            {
                return Given is null ? Given = start() : null;
            }
        }

        /// <summary>Starts the router's own answer: the callers have not given one, or a failed handler took none.</summary>
        public Task Claim(Func<Task> start)
        {
            lock (_gate)
            {
                return Given = start();
            }
        }
    }
}
