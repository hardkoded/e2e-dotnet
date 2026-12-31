// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine.Cdp;

namespace E2E.Electron.Tests.Support;

/// <summary>What a <see cref="ControlledTransport"/> does with a command.</summary>
internal enum Reply
{
    /// <summary>Answers at once with an empty result.</summary>
    Answer,

    /// <summary>Fails at once with <c>Target closed</c>.</summary>
    Reject,

    /// <summary>Keeps the command until the test answers or rejects it.</summary>
    Hold,

    /// <summary>Never answers: a renderer that is busy or gone.</summary>
    Never,
}

/// <summary>
/// A transport whose answers the test decides, command by command, and records each command flat (<c>method</c> and its params). .NET-only
/// holder for the hand-made <c>Session</c> objects (<c>{ send: ... }</c>) of upstream's <c>input.test.ts</c> and <c>modifiers.test.ts</c>.
/// </summary>
internal sealed class ControlledTransport : ITransport
{
    private readonly List<long> _held = [];
    private readonly object _gate = new();
    private Action<string> _onMessage = _ => { };

    /// <summary>Decides what happens to a command, from its flat form. Default: answers every command.</summary>
    public Func<JsonObject, Reply> Decide { get; set; } = _ => Reply.Answer;

    /// <summary>Each command sent: its <c>method</c> and its params, flat.</summary>
    public List<JsonObject> Events { get; } = [];

    /// <summary>The ids of commands kept by <see cref="Reply.Hold"/> that are still waiting.</summary>
    public int Waiting
    {
        get
        {
            lock (_gate)
            {
                return _held.Count;
            }
        }
    }

    public void Send(string message)
    {
        var sent = JsonNode.Parse(message)!.AsObject();
        var flat = new JsonObject { ["method"] = sent["method"]!.GetValue<string>() };
        if (sent["params"] is JsonObject parameters)
        {
            foreach (var (name, value) in parameters)
            {
                flat[name] = value?.DeepClone();
            }
        }

        var id = sent["id"]!.GetValue<long>();
        lock (_gate)
        {
            Events.Add(flat);
        }

        switch (Decide(flat))
        {
            case Reply.Answer:
                _onMessage($"{{\"id\":{id},\"result\":{{}}}}");
                break;
            case Reply.Reject:
                Fail(id);
                break;
            case Reply.Hold:
                lock (_gate)
                {
                    _held.Add(id);
                }

                break;
        }
    }

    /// <summary>Answers the oldest held command, if any.</summary>
    public void AnswerNext()
    {
        long id;
        lock (_gate)
        {
            if (_held.Count == 0)
            {
                return;
            }

            id = _held[0];
            _held.RemoveAt(0);
        }

        _onMessage($"{{\"id\":{id},\"result\":{{}}}}");
    }

    /// <summary>Answers the newest held command, if any.</summary>
    public void AnswerLast()
    {
        long id;
        lock (_gate)
        {
            if (_held.Count == 0)
            {
                return;
            }

            id = _held[^1];
            _held.RemoveAt(_held.Count - 1);
        }

        _onMessage($"{{\"id\":{id},\"result\":{{}}}}");
    }

    /// <summary>Answers the oldest held command every millisecond, as upstream's <c>setInterval(answer, 1)</c>; dispose it to stop.</summary>
    public IDisposable Answering() => new Timer(_ => AnswerNext(), null, 1, 1);

    /// <summary>Answers every held command.</summary>
    public void AnswerAll()
    {
        while (Waiting > 0)
        {
            AnswerNext();
        }
    }

    /// <summary>Fails every held command with <c>Target closed</c>.</summary>
    public void RejectAll()
    {
        long[] ids;
        lock (_gate)
        {
            ids = [.. _held];
            _held.Clear();
        }

        foreach (var id in ids)
        {
            Fail(id);
        }
    }

    public void OnMessage(Action<string> handler) => _onMessage = handler;

    public void OnClose(Action handler) { }

    public void Close() { }

    private void Fail(long id) =>
        _onMessage($"{{\"id\":{id},\"error\":{{\"code\":-32000,\"message\":\"Target closed\"}}}}");
}

/// <summary>A <see cref="PageTarget"/> over a <see cref="ControlledTransport"/>.</summary>
internal sealed class ControlledPage
{
    public ControlledPage(
        string id,
        ControlledPage? opener = null,
        Func<JsonObject, Reply>? decide = null,
        HeldInput? held = null
    )
    {
        if (decide is not null)
        {
            Transport.Decide = decide;
        }

        Page = new PageTarget(
            id,
            new E2E.Engine.Cdp.Connection(Transport).Session("S1"),
            $"file:///{id}.html",
            opener?.Page,
            held
        );
    }

    public ControlledTransport Transport { get; } = new();

    public PageTarget Page { get; }

    public List<JsonObject> Events => Transport.Events;

    public E2E.Engine.Cdp.Keyboard Keyboard => Page.Keyboard;

    public Mouse Mouse => Page.Mouse;

    /// <summary>The events as a JSON array, to match as a whole.</summary>
    public JsonArray EventArray => new([.. Transport.Events.Select(e => (JsonNode?)e.DeepClone())]);

    /// <summary>Runs <paramref name="work"/> and says whether it failed, as upstream's <c>.catch(() =&gt; 'rejected')</c>.</summary>
    public static async Task<string> Settled(Task work)
    {
        try
        {
            await work;
            return "resolved";
        }
        catch (Exception)
        {
            return "rejected";
        }
    }

    /// <summary>Asserts that <paramref name="work"/> fails with <paramref name="message"/> in its message, as <c>rejects.toThrow</c>.</summary>
    public static async Task Closed(Task work, string message = "Target closed")
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(() => work);
        Assert.Contains(message, error.Message);
    }
}
