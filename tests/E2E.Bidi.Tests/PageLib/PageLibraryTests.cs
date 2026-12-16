// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using WebDriverBiDi;

namespace E2E.Bidi.Tests.PageLib;

/// <summary>
/// Ported from <c>describe('page library')</c> in upstream's <c>packages/bidi/tests/unit/page-lib.test.ts</c>. Upstream runs the
/// sent source in <c>node:vm</c>; here it runs in <see cref="JsPage"/>.
/// </summary>
public sealed class PageLibraryTests
{
    /// <summary>What one page library command sent: the function declaration and its arguments.</summary>
    private sealed record Sent(string Declaration, IReadOnlyList<string> Args);

    /// <summary>Captures the command the page library sends, and answers with nothing.</summary>
    private static async Task<Sent> SentAsync(Func<BiDiDriver, Task> call)
    {
        var command = new Sent("", []);
        await using var browser = await FakeBrowser.StartAsync(received =>
        {
            command = new Sent(
                received.Params.GetProperty("functionDeclaration").GetString()!,
                received.Params.TryGetProperty("arguments", out var arguments)
                    ? arguments.EnumerateArray().Select(argument => argument.GetProperty("value").GetString()!).ToList()
                    : []
            );
            return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"undefined"}}""");
        });
        Exception? answered = null;
        try
        {
            await call(browser.Driver);
        }
#pragma warning disable CA1031 // Upstream catches whatever the call answers: only what it sent matters.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            answered = cause;
        }

        GC.KeepAlive(answered);
        return command;
    }

    // The library is sent as source text: plain JavaScript a type checker never sees, so a TypeScript cast there fails only in the page.
    [Fact]
    public async Task Sends_source_the_page_can_parse_for_a_call_and_a_read()
    {
        var options = new ReadOptions
        {
            TestIdAttribute = "data-testid",
            SecureFieldSelector = ReadNode.SecureFieldSelector,
            Mode = new ReadModeOptions("all", 10, 1),
        };
        var call = await SentAsync(driver => E2E.Bidi.PageLib.PageCallAsync(driver, "context", "readyState", []));
        var read = await SentAsync(driver => E2E.Bidi.PageLib.PageReadAsync(driver, "context", options, ["#a"], true));
        foreach (var declaration in new[] { call.Declaration, read.Declaration })
        {
            // A command that left the declaration out sends nothing, which is no source at all.
            Assert.False(string.IsNullOrEmpty(declaration));
            using var page = new JsPage();
            page.Run($"({declaration})");
        }

        Assert.Equal(
            [
                "read",
                JsonSerializer.Serialize(new object[] { options, new[] { "#a" }, true }, E2E.Bidi.PageLib.WireOptions),
            ],
            read.Args
        );
    }

    // A window answers as its browsing context only when the call returns it as it is: as JSON it is {}.
    [Fact]
    public async Task Answers_the_focused_iframe_as_its_window_not_as_JSON()
    {
        var sent = await SentAsync(driver => E2E.Bidi.PageLib.FocusedFrameAsync(driver, "context"));
        using var page = new JsPage();

        // Stands in for Document and ShadowRoot, which the library tests a root against.
        page.Run(
            $$"""
            globalThis.frameWindow = { name: 'frame window' };
            class Root {
              activeElement = { localName: 'iframe', contentWindow: frameWindow, shadowRoot: null };
            }
            globalThis.document = new Root();
            globalThis.Document = Root;
            globalThis.ShadowRoot = Root;
            globalThis.call = ({{sent.Declaration}});
            """
        );
        Assert.Equal("true", page.Settle("call('focusedFrame', '[]').then((value) => value === frameWindow)"));
        page.Run("document.activeElement = { localName: 'input', contentWindow: frameWindow, shadowRoot: null };");
        Assert.Equal("true", page.Settle("call('focusedFrame', '[]').then((value) => value === null)"));
    }

    // The reader goes by both records: without the modal order, it cannot tell which of two open modal dialogs is on top.
    [Fact]
    public async Task Registers_every_reader_script_as_a_preload_script_that_runs()
    {
        var declarations = new List<string>();
        await using var browser = await FakeBrowser.StartAsync(received =>
        {
            Assert.Equal("script.addPreloadScript", received.Method);
            Assert.Equal(
                ["user"],
                received.Params.GetProperty("userContexts").EnumerateArray().Select(each => each.GetString()).ToList()
            );
            lock (declarations)
            {
                declarations.Add(received.Params.GetProperty("functionDeclaration").GetString()!);
            }

            return FakeAnswer.Success($$"""{"script":"preload-{{received.Id}}"}""");
        });
        await E2E.Bidi.PageLib.InstallPreloadScriptsAsync(browser.Driver, "user");
        Assert.Equal(DocumentScripts.ReaderInitScripts.Count, declarations.Count);

        using var page = new JsPage();
        page.Run(
            """
            class Element {
              attachShadow(init) {
                return { mode: init.mode };
              }
            }
            class HTMLDialogElement extends Element {
              showModal() {}
            }
            class EventTarget {
              addEventListener() {}
            }
            globalThis.Element = Element;
            globalThis.HTMLDialogElement = HTMLDialogElement;
            globalThis.EventTarget = EventTarget;
            """
        );
        foreach (var declaration in declarations)
        {
            page.Run($"({declaration})()");
        }

        Assert.Equal(
            "true",
            page.Json(
                $"globalThis[Symbol.for({JsonSerializer.Serialize(DocumentScripts.ClosedShadowRootsKey)})] instanceof WeakMap"
            )
        );
        Assert.Equal("true", page.Json("globalThis[Symbol.for('e2e.modalDialogOrder')] instanceof WeakMap"));
    }

    [Fact]
    public async Task Omits_userContexts_when_registering_preload_scripts_for_the_whole_session()
    {
        var seen = new List<JsonElement>();
        await using var browser = await FakeBrowser.StartAsync(received =>
        {
            Assert.Equal("script.addPreloadScript", received.Method);
            lock (seen)
            {
                seen.Add(received.Params.Clone());
            }

            return FakeAnswer.Success($$"""{"script":"preload-{{received.Id}}"}""");
        });
        await E2E.Bidi.PageLib.InstallPreloadScriptsAsync(browser.Driver);
        Assert.Equal(DocumentScripts.ReaderInitScripts.Count, seen.Count);
        foreach (var parameters in seen)
        {
            Assert.False(parameters.TryGetProperty("userContexts", out _));
        }
    }
}
