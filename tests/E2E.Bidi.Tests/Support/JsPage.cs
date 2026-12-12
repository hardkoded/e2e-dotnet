// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Jint;
using Jint.Native;

namespace E2E.Bidi.Tests;

/// <summary>
/// .NET-only: a JavaScript realm for the tests that run the engine's page functions where upstream's unit tests run them under Node, in
/// <c>vitest</c> with stubbed globals (<c>node-ops.test.ts</c>) or in <c>node:vm</c> (<c>page-lib.test.ts</c>). The page functions are
/// JavaScript sent as source text, so a test needs a JavaScript engine to run them; this is Jint with a virtual clock for timers, which
/// stands for <c>vi.useFakeTimers</c>.
/// </summary>
internal sealed class JsPage : IDisposable
{
    private readonly Jint.Engine _engine = new();

    /// <summary>Creates a realm with a virtual <c>setTimeout</c>, <c>clearTimeout</c>, and clock.</summary>
    public JsPage()
    {
        _engine.Execute(
            """
            globalThis.__now = 0;
            globalThis.__nextTimer = 1;
            globalThis.__timers = [];
            globalThis.setTimeout = (callback, ms) => {
              const id = globalThis.__nextTimer++;
              globalThis.__timers.push({ id, at: globalThis.__now + (ms ?? 0), callback });
              return id;
            };
            globalThis.clearTimeout = (id) => {
              globalThis.__timers = globalThis.__timers.filter((timer) => timer.id !== id);
            };
            globalThis.__runDue = (end) => {
              const due = globalThis.__timers.filter((timer) => timer.at <= end).sort((a, b) => a.at - b.at || a.id - b.id)[0];
              if (due === undefined) return false;
              globalThis.__timers = globalThis.__timers.filter((timer) => timer !== due);
              globalThis.__now = Math.max(globalThis.__now, due.at);
              due.callback();
              return true;
            };
            """
        );
    }

    /// <summary>Runs source in the realm; the answer of its last expression.</summary>
    public JsValue Run(string source) => _engine.Evaluate(source);

    /// <summary>Runs source and answers the JSON text of its last expression, <c>undefined</c> as <c>undefined</c>.</summary>
    public string Json(string expression)
    {
        _engine.Execute(
            $"globalThis.__json = (() => {{ const value = ({expression}); return value === undefined ? 'undefined' : JSON.stringify(value); }})();"
        );
        return _engine.Evaluate("globalThis.__json").AsString();
    }

    /// <summary>
    /// Runs an async expression to its end, advancing the virtual clock a timer at a time when it waits on one, and answers its JSON text,
    /// or throws the error it rejected with.
    /// </summary>
    public string Settle(string expression)
    {
        _engine.Execute(
            $$"""
            globalThis.__settled = undefined;
            globalThis.__failed = undefined;
            Promise.resolve().then(() => ({{expression}})).then(
              (value) => { globalThis.__settled = value === undefined ? 'undefined' : JSON.stringify(value); },
              (error) => { globalThis.__failed = String(error && error.message || error); },
            );
            """
        );
        for (var turn = 0; turn < 1000; turn += 1)
        {
            _engine.Advanced.ProcessTasks();
            if (
                !_engine.Evaluate("globalThis.__settled === undefined && globalThis.__failed === undefined").AsBoolean()
            )
            {
                break;
            }

            Advance(10);
        }

        if (_engine.Evaluate("globalThis.__failed").IsString())
        {
            throw new InvalidOperationException(_engine.Evaluate("globalThis.__failed").AsString());
        }

        return _engine.Evaluate("globalThis.__settled").AsString();
    }

    /// <summary>
    /// Starts an async expression without waiting on it. <see cref="Advance"/> then moves the virtual clock; <see cref="Settled"/> says
    /// whether it ended.
    /// </summary>
    public void Start(string expression) =>
        _engine.Execute(
            $$"""
            globalThis.__settled = undefined;
            globalThis.__failed = undefined;
            Promise.resolve().then(() => ({{expression}})).then(
              (value) => { globalThis.__settled = value === undefined ? 'undefined' : JSON.stringify(value); },
              (error) => { globalThis.__failed = String(error && error.message || error); },
            );
            """
        );

    /// <summary>Moves the virtual clock by <paramref name="milliseconds"/>, running each timer that falls due, and what they set going.</summary>
    public void Advance(int milliseconds)
    {
        var end = _engine.Evaluate("globalThis.__now").AsNumber() + milliseconds;
        _engine.Advanced.ProcessTasks();
        while (
            _engine
                .Evaluate($"globalThis.__runDue({end.ToString(System.Globalization.CultureInfo.InvariantCulture)})")
                .AsBoolean()
        )
        {
            _engine.Advanced.ProcessTasks();
        }

        _engine.Execute($"globalThis.__now = {end.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }

    /// <summary>Whether the expression <see cref="Start"/> began has ended.</summary>
    public bool Settled =>
        _engine.Evaluate("globalThis.__settled !== undefined || globalThis.__failed !== undefined").AsBoolean();

    /// <summary>The JSON text the expression <see cref="Start"/> began ended with.</summary>
    public string Result => _engine.Evaluate("globalThis.__settled").AsString();

    /// <inheritdoc />
    public void Dispose() => _engine.Dispose();
}
