// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine.Cdp;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// The part of a page target the tests read: a real <see cref="PageTarget"/> over a scripted protocol, with the title the document says it
/// has. A null <see cref="Title"/> is a busy renderer, which never answers. .NET-only: upstream's tests use a hand-made <c>FakePage</c>
/// cast to <c>PageTarget</c>.
/// </summary>
internal sealed class FakePage
{
    private readonly Func<string?> _title;

    public FakePage(string address = "file:///app/index.html", Func<string?>? title = null)
    {
        _title = title ?? (() => "");
        Connection = new E2E.Engine.Cdp.Connection(new ScriptedTransport(Answer));
        Page = new PageTarget("target", Connection.Root, address);
    }

    public E2E.Engine.Cdp.Connection Connection { get; }

    public PageTarget Page { get; }

    /// <summary>What the document says its title is; set it to change the answer, null for a busy renderer.</summary>
    public string? Title
    {
        init => _title = () => value;
    }

    public void Close() => Page.Emit(PageEvent.Close);

    private string? Answer(string method, JsonNode? parameters)
    {
        if (method != "Runtime.evaluate")
        {
            return "{}";
        }

        var title = _title();
        return title is null
            ? null
            : $"{{\"result\":{{\"type\":\"string\",\"value\":{JsonSerializer.Serialize(title)}}}}}";
    }
}
