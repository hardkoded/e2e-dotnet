// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebDriverBiDi;

namespace E2E.Bidi.Tests.Tab;

/// <summary>
/// The helper <c>framed</c> of upstream's <c>describe('Tab.focused')</c>: a tab whose documents hold focus in the iframe <c>focus</c> names
/// for each, and that records where each node operation ran.
/// </summary>
internal sealed class FramedTab : IAsyncDisposable
{
    private readonly FakeBrowser _browser;
    private readonly List<string> _ran = [];

    private FramedTab(FakeBrowser browser, string context)
    {
        _browser = browser;
        Subject = new E2E.Bidi.Tab(browser.Driver, context);
    }

    /// <summary>The tab.</summary>
    public E2E.Bidi.Tab Subject { get; private set; }

    /// <summary>The protocol session the tab is in.</summary>
    public BiDiDriver Driver => _browser.Driver;

    /// <summary>The contexts a node operation ran in, in order.</summary>
    public IReadOnlyList<string> Ran
    {
        get
        {
            lock (_ran)
            {
                return [.. _ran];
            }
        }
    }

    /// <summary>Starts the browser; <paramref name="focus"/> maps a context to the iframe that holds focus in it.</summary>
    public static async Task<FramedTab> StartAsync(IReadOnlyDictionary<string, string> focus)
    {
        FramedTab? framed = null;
        var browser = await FakeBrowser.StartAsync(command =>
        {
            var context = command.Params.GetProperty("target").GetProperty("context").GetString()!;
            string? name = null;
            if (command.Params.TryGetProperty("arguments", out var arguments) && arguments.GetArrayLength() > 0)
            {
                name = arguments[0].GetProperty("value").GetString();
            }

            var inner = focus.GetValueOrDefault(context);
            if (name == "focused")
            {
                lock (framed!._ran)
                {
                    framed._ran.Add(context);
                }
            }

            if (context == "gone")
            {
                return FakeAnswer.Error("no such frame", "Browsing context with id gone not found");
            }

            // The library's install takes no arguments and answers the handle the calls after it send.
            if (name is null)
            {
                return FakeAnswer.Success(
                    $$"""{"type":"success","result":{"type":"object","handle":"library-{{context}}"},"realm":"r"}"""
                );
            }

            var result =
                name != "focusedFrame" ? """{"type":"string","value":"true"}"""
                : inner is null ? """{"type":"null"}"""
                : $$$"""{"type":"window","value":{"context":"{{{inner}}}"}}""";
            return FakeAnswer.Success($$"""{"type":"success","result":{{result}},"realm":"r"}""");
        });
        framed = new FramedTab(browser, "top");
        foreach (var frame in focus.Values)
        {
            if (frame != "elsewhere")
            {
                framed.Subject.AddFrame(frame);
            }
        }

        return framed;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _browser.DisposeAsync();
}
