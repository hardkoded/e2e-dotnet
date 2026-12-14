// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// A value a handle drives until the handle is disposed: <see cref="Value"/> throws <c>INVALID_STATE</c> from the first dispose on, so a stale
/// handle never reaches a surface the worker hands to the next one. Upstream's <c>RevocableHandle</c> (<c>engine/revocable.ts</c>), whose
/// <c>revocableHandle</c> is the constructor. .NET-only differences: the dispose takes no options, since the closure that releases the value
/// already holds what it needs, and a stale handle names the attempt it served (<see cref="AttemptId"/>), which a context kept past its attempt
/// is checked against.
/// </summary>
/// <typeparam name="T">What the handle drives.</typeparam>
public sealed class RevocableHandle<T>
    where T : class
{
    private readonly Func<Task> _close;
    private readonly string _what;
    private T? _held;
    private Task? _disposal;

    /// <summary>Wraps <paramref name="value"/> so a handle stops reaching it once disposed; <paramref name="close"/> releases it once and must not await <see cref="DisposeAsync"/>.</summary>
    public RevocableHandle(T value, Func<Task> close, string what = "handle", string? attemptId = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(close);
        _held = value;
        _close = close;
        _what = what;
        AttemptId = attemptId;
    }

    /// <summary>The id of the attempt this handle serves, or null when it names none.</summary>
    public string? AttemptId { get; }

    /// <summary>The value, until the handle is disposed. Throws <c>INVALID_STATE</c> after.</summary>
    public T Value =>
        Volatile.Read(ref _disposal) is not null
            ? throw new EngineException("INVALID_STATE", $"this {_what} was disposed", retryable: false)
            : _held!;

    /// <summary>The value while the handle is open, else null: for a step label, which must not throw.</summary>
    public T? Current => _held;

    /// <summary>Revokes the value and runs the close once; every later call shares that first disposal.</summary>
    public Task DisposeAsync()
    {
        lock (_close)
        {
            if (_disposal is null)
            {
                _held = null;

                // Published before close runs, so a reentrant dispose or a synchronous throw still shares this one disposal. Upstream resolves
                // the promise with close's own result, so returning handle.dispose() from close rejects instead of deadlocking; a task
                // awaited from inside its own close cannot complete, so the close must not await DisposeAsync.
                var disposal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _disposal = disposal.Task;
                try
                {
                    var closing = _close();
                    if (ReferenceEquals(closing, disposal.Task))
                    {
                        disposal.SetException(
                            new InvalidOperationException($"the close of this {_what} returned its own disposal")
                        );
                    }
                    else
                    {
                        _ = closing.ContinueWith(
                            static (task, state) =>
                            {
                                var source = (TaskCompletionSource)state!;
                                if (task.IsFaulted)
                                {
                                    source.TrySetException(task.Exception!.InnerExceptions);
                                }
                                else if (task.IsCanceled)
                                {
                                    source.TrySetCanceled();
                                }
                                else
                                {
                                    source.TrySetResult();
                                }
                            },
                            disposal,
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        );
                    }
                }
                catch (Exception cause)
                {
                    disposal.TrySetException(cause);
                }
            }

            return _disposal;
        }
    }
}
