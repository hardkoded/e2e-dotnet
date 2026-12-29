// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;
using CdpSession = E2E.Electron.Cdp.Session;

namespace E2E.Electron.Tests.Support;

/// <summary>A page that records the input events sent to it, as upstream's <c>recorder</c> of <c>input.test.ts</c> does.</summary>
internal sealed class InputRecorder : IInputTarget
{
    private readonly FakeTransport _transport = new() { AutoAnswer = true };

    public InputRecorder()
    {
        Connection = new E2E.Electron.Cdp.Connection(_transport);
        Session = Connection.Session("S1");
    }

    public E2E.Electron.Cdp.Connection Connection { get; }

    public CdpSession Session { get; }

    /// <summary>Each command sent: its <c>method</c> and its params, flat.</summary>
    public List<JsonObject> Events
    {
        get { return [.. _transport.Sent.Select(Flatten)]; }
    }

    private static JsonObject Flatten(JsonObject sent)
    {
        var flat = new JsonObject { ["method"] = sent["method"]!.GetValue<string>() };
        foreach (var (name, value) in sent["params"]!.AsObject())
        {
            flat[name] = value?.DeepClone();
        }

        return flat;
    }
}
