// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron;

/// <summary>The kind of an Electron dialog. Electron has no <c>prompt</c>. Upstream's <c>Dialog['type']</c>.</summary>
public enum DialogType
{
    /// <summary><c>alert</c>.</summary>
    Alert,

    /// <summary><c>confirm</c>.</summary>
    Confirm,
}

/// <summary>An <c>alert</c> or <c>confirm</c> as a test's handler sees it. Upstream's <c>Dialog</c>.</summary>
public sealed class Dialog
{
    private readonly Func<Task> _accept;
    private readonly Func<Task> _dismiss;

    internal Dialog(DialogType type, string message, Func<Task> accept, Func<Task> dismiss)
    {
        Type = type;
        Message = message;
        _accept = accept;
        _dismiss = dismiss;
    }

    /// <summary>The dialog kind.</summary>
    public DialogType Type { get; }

    /// <summary>The dialog's text.</summary>
    public string Message { get; }

    /// <summary>Accepts the dialog once, as clicking OK does.</summary>
    public Task AcceptAsync() => _accept();

    /// <summary>Dismisses the dialog once.</summary>
    public Task DismissAsync() => _dismiss();
}

/// <summary>
/// What answers a dialog: <see cref="Accept"/>, <see cref="Dismiss"/>, or a function that must call <see cref="Dialog.AcceptAsync"/>
/// or <see cref="Dialog.DismissAsync"/> before it returns. Upstream's <c>DialogHandler</c>.
/// </summary>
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

/// <summary>A dialog the app opened, and how the engine answers it. Upstream's <c>OpenDialog</c>.</summary>
internal sealed class OpenDialog
{
    public required DialogType Type { get; init; }

    public required string Message { get; init; }

    /// <summary>Upstream's <c>answer</c>.</summary>
    public required Func<bool, Task> Answer { get; init; }
}

/// <summary>
/// The <c>alert</c> and <c>confirm</c> dialogs of one attempt: each goes to the handler <c>context.onDialog</c> registered last. One nothing
/// answers is dismissed, so the app goes on, and its failure goes to the attempt's <c>OnEvent</c> as an <c>error</c> event at once, which core throws from the
/// test's next step. Upstream's <c>DialogRouter</c>.
/// </summary>
internal sealed class DialogRouter
{
    private readonly Lock _gate = new();
    private List<Registration> _registrations = [];
    private readonly Action<Exception> _onError;
    private HashSet<Task> _running = [];

    // Bumped by Reset: a handler of an earlier attempt that is still running reports into none of the next one's state.
    private int _generation;

    /// <summary><paramref name="onError"/> takes what a dialog left failed: one nothing answered, or a handler that failed. Default: nothing.</summary>
    public DialogRouter(Action<Exception>? onError = null)
    {
        _onError = onError ?? (static _ => { });
    }

    /// <summary>Registers a handler, the newest winning, and returns what removes it. Upstream's <c>add</c>.</summary>
    public Action Add(DialogHandler handler)
    {
        // Each registration is its own object, so a handler added twice and removed once stays registered once.
        var registration = new Registration(handler);
        lock (_gate)
        {
            _registrations = [.. _registrations, registration];
        }

        return () =>
        {
            lock (_gate)
            {
                _registrations = [.. _registrations.Where(each => !ReferenceEquals(each, registration))];
            }
        };
    }

    /// <summary>Forgets the attempt's handlers. Upstream's <c>reset</c>.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _registrations = [];
            _running = [];
            _generation++;
        }
    }

    /// <summary>Completes once the handlers running now have returned. Upstream's <c>settled</c>.</summary>
    public async Task SettledAsync()
    {
        Task[] running;
        lock (_gate)
        {
            running = [.. _running];
        }

        await Task.WhenAll(running).ConfigureAwait(false);
    }

    /// <summary>Answers one dialog through the newest handler. Upstream's <c>dispatch</c>.</summary>
    public void Dispatch(OpenDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        HashSet<Task> running;
        lock (_gate)
        {
            running = _running;
        }

        var work = RouteAsync(dialog);
        lock (_gate)
        {
            running.Add(work);
        }

        _ = work.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    running.Remove(work);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>An error a handler threw that already says what failed: a failed <c>expect</c>, a refusal. Upstream's <c>classified</c>.</summary>
    private static bool Classified(Exception cause) => cause is E2EException;

    /// <summary>Upstream's <c>.catch(() =&gt; undefined)</c>: a dialog that is already gone cannot be answered. Says whether it was.</summary>
    private static async Task<bool> QuietlyAsync(Func<bool, Task> answer, bool accept)
    {
        try
        {
            await answer(accept).ConfigureAwait(false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task RouteAsync(OpenDialog dialog)
    {
        // Left to the caller's thread until the first await, so the handler and the generation are read at the dispatch.
        DialogHandler? handler;
        int generation;
        lock (_gate)
        {
            handler = _registrations.Count == 0 ? null : _registrations[^1].Handler;
            generation = _generation;
        }

        void Fail(Exception error)
        {
            // The check and the delivery are one decision under the lock Reset takes, so a failure of an earlier attempt never reaches the next.
            lock (_gate)
            {
                if (_generation != generation)
                {
                    return;
                }

                try
                {
                    _onError(error);
                }
#pragma warning disable CA1031 // A listener that throws never fails the engine.
                catch (Exception)
#pragma warning restore CA1031
                { }
            }
        }

        var kind = dialog.Type.ToString().ToLowerInvariant();
        if (handler is null)
        {
            Fail(
                ElectronErrors.InvalidState(
                    $"unhandled {kind} dialog: {dialog.Message}; answer it with context.onDialog(DialogHandler.Accept), DialogHandler.Dismiss, or a handler"
                )
            );
            await QuietlyAsync(dialog.Answer, false).ConfigureAwait(false);
            return;
        }

        var decided = false;
        var answered = false;
        Exception? refused = null;
        async Task AnswerAsync(bool accept)
        {
            decided = true;
            try
            {
                await dialog.Answer(accept).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                refused = cause;
                throw;
            }

            answered = true;
        }

        try
        {
            if (handler.AcceptsAll is { } acceptAll)
            {
                await AnswerAsync(acceptAll).ConfigureAwait(false);
            }
            else
            {
                await handler
                    .Function!(
                        new Dialog(dialog.Type, dialog.Message, () => AnswerAsync(true), () => AnswerAsync(false))
                    )
                    .ConfigureAwait(false);
            }

            if (decided)
            {
                return;
            }

            // Left open, it would block the page and surface later as an unrelated timeout.
            await QuietlyAsync(dialog.Answer, false).ConfigureAwait(false);
            Fail(
                ElectronErrors.InvalidState(
                    $"dialog handler returned without calling accept or dismiss for {kind} dialog: {dialog.Message}"
                )
            );
        }
        catch (Exception cause)
        {
            if (!answered)
            {
                await QuietlyAsync(dialog.Answer, false).ConfigureAwait(false);
            }

            // A window that closed under the answer has no dialog left to refuse.
            if (ReferenceEquals(cause, refused) && ElectronErrors.ClosedWindow(cause))
            {
                return;
            }

            Fail(
                handler.AcceptsAll is { } acceptAll
                    ? new EngineException(
                        EngineErrorCodes.EngineFailure,
                        $"could not {(acceptAll ? "accept" : "dismiss")} the {kind} dialog: {cause.Message}",
                        false,
                        cause
                    )
                : Classified(cause) ? cause
                : new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"dialog handler failed: {cause.Message}",
                    false,
                    cause
                )
            );
        }
    }

    private sealed class Registration(DialogHandler handler)
    {
        public DialogHandler Handler { get; } = handler;
    }
}
