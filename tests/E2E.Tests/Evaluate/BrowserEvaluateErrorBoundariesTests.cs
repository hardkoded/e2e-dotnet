// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E;
using E2E.Engine;

namespace E2E.Tests.Evaluate;

/// <summary>
/// <c>browser.evaluate</c> keeps a page's own failure, which a test can fix, apart from
/// a failure of the browser, which it cannot.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class BrowserEvaluateErrorBoundariesTests
{
    private const string Hang = "async () => { await globalThis.__e2eReady(); await new Promise(() => { }); }";

    [Theory]
    [InlineData("""() => { throw new Error("cart is empty"); }""", "cart is empty")]
    [InlineData("""() => { throw "cart is empty"; }""", "cart is empty")]
    [InlineData("""() => { throw { message: "cart is empty" }; }""", "cart is empty")]
    [InlineData("() => { throw Object.create(null); }", "Page evaluation threw an unprintable value")]
    [InlineData("() => { throw null; }", "null")]
    [InlineData("""() => { throw new Error("page.evaluate: Target closed"); }""", "page.evaluate: Target closed")]
    public async Task Preserves_the_message_of_a_page_exception(string source, string message)
    {
        await AttemptAsync(async session =>
        {
            var error = await Assert.ThrowsAsync<TestException>(() => session.Web().EvaluateAsync<object>(source));
            Assert.Equal("EVALUATE_FAILED", error.Code);
            Assert.Equal(message, error.Message);
        });
    }

    // Upstream mocks the rejection Playwright raises. The port has no such seam, so each row makes the browser raise it.
    [Theory]
    [InlineData("Target page, context or browser has been closed")]
    [InlineData("Execution context was destroyed, most likely because of a navigation.")]
    public async Task Keeps_a_Playwright_rejection_as_infrastructure(string rejection)
    {
        await AttemptAsync(async session =>
        {
            var error = rejection.StartsWith("Target", StringComparison.Ordinal)
                ? await EvaluateWhileAsync(session, () =>
                    WebEngineAdapter.SurfaceOf(session.WebSession())!.Page().CloseAsync()
                )
                : await Assert.ThrowsAsync<EngineException>(() =>
                    session
                        .Web()
                        .EvaluateAsync<object>(
                            "() => { location.href = 'about:blank'; return new Promise(() => { }); }"
                        )
                );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains(rejection, error.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Keeps_a_Playwright_timeout_as_OPERATION_TIMEOUT()
    {
        await AttemptAsync(async session =>
        {
            // Upstream calls the bare surface; a recorded step maps the engine error onto ACTION_FAILED.
            session.BrowserCore.Steps = null;
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                session.Web().EvaluateAsync<object>("() => new Promise(() => { })")
            );
            Assert.Equal("OPERATION_TIMEOUT", error.Code);
        });
    }

    [Theory]
    [InlineData("page")]
    [InlineData("context")]
    public async Task Keeps_a_real_closure_during_evaluation_as_infrastructure(string target)
    {
        await AttemptAsync(async session =>
        {
            var surface = WebEngineAdapter.SurfaceOf(session.WebSession())!;
            var error = await EvaluateWhileAsync(session, () =>
                target == "page" ? surface.Page().CloseAsync() : surface.Context().CloseAsync()
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
        });
    }

    [Fact]
    public async Task Preserves_JSON_results_and_explicit_arguments_and_calls_a_function_with_one_argument_when_none_is_given()
    {
        await AttemptAsync(async session =>
        {
            Assert.Equal(
                new Counter(5),
                await session.Web().EvaluateAsync<Counter>("value => ({ count: value.count + 1 })", new { count = 4 })
            );
            var data = await session
                .Web()
                .EvaluateAsync<Outcome>("async () => ({ success: false, message: \"ordinary data\" })");
            Assert.Equal(new Outcome(false, "ordinary data"), data);
            Assert.Equal(
                ["1", "undefined"],
                (
                    await session
                        .Web()
                        .EvaluateAsync<string[]>(
                            "function () { return [String(arguments.length), typeof arguments[0]]; }"
                        )
                )!
            );
            Assert.Equal(1, await session.Web().EvaluateAsync<int>("function () { return arguments.length; }", null));
            var store = new { name = "Mill" };
            Assert.Equal(
                0,
                await session
                    .Web()
                    .EvaluateAsync<int>(
                        "(list) => list.stores.indexOf(list.selected)",
                        new { stores = new object[] { store }, selected = store }
                    )
            );
            Assert.True(await session.Web().EvaluateAsync<bool>("(zero) => Object.is(zero, -0)", -0.0));
            var rounded = await session
                .Web()
                .EvaluateAsync<JsonElement>(
                    "(change) => [Object.is(change.deltas[0], -0), Math.round(-0.2)]",
                    new { deltas = new[] { -0.0 } }
                );
            Assert.True(rounded[0].GetBoolean());
            Assert.True(double.IsNegative(rounded[1].GetDouble()));
        });
    }

    [Fact]
    public async Task Evaluates_a_string_as_an_expression_and_calls_a_function_it_evaluates_to()
    {
        await AttemptAsync(async session =>
        {
            Assert.Equal("Cart", await session.Web().EvaluateAsync<string>("document.title"));
            Assert.Equal("Cart", await session.Web().EvaluateAsync<string>("(() => document.title)()"));
            Assert.Equal(
                "ok",
                await session
                    .Web()
                    .EvaluateAsync<string>("""fetch("data:text/plain,ok").then((response) => response.text())""")
            );
            Assert.Equal("Cart", await session.Web().EvaluateAsync<string>("(name) => document[name]", "title"));
        });
    }

    [Fact]
    public async Task Rejects_invalid_JSON_results_and_syntax_as_test_errors()
    {
        await AttemptAsync(async session =>
        {
            var infinity = await Assert.ThrowsAsync<TestException>(() =>
                session.Web().EvaluateAsync<double>("() => Infinity")
            );
            Assert.Equal("INVALID_ARGUMENT", infinity.Code);
            var syntax = await Assert.ThrowsAsync<TestException>(() => session.Web().EvaluateAsync<object>("() => {"));
            Assert.Equal("EVALUATE_FAILED", syntax.Code);
            var withArgument = await Assert.ThrowsAsync<TestException>(() =>
                session.Web().EvaluateAsync<object>("() => {", null)
            );
            Assert.Equal("EVALUATE_FAILED", withArgument.Code);
            await AssertInvalidAsync(session, "() => new Date()", "evaluate result must be JSON-safe");
            await AssertInvalidAsync(
                session,
                """() => { try { document.querySelector("!!"); } catch (error) { return error; } }""",
                "evaluate result must be JSON-safe"
            );
            await AssertInvalidAsync(session, "() => ({ missing: undefined })", null);
            await AssertInvalidAsync(
                session,
                "() => { const cart = {}; cart.self = cart; return cart; }",
                "evaluate result contains a cycle"
            );
        });
    }

    [Theory]
    [InlineData(
        "new (class Draft extends null { constructor() { return Object.create(new.target.prototype) } get sku() { return 42 } })()"
    )]
    [InlineData("Object.create(Object.assign(Object.create(null), { sku: 42 }))")]
    [InlineData("Object.create(Object.assign(Object.create(null), { constructor: Object }))")]
    [InlineData(
        """
            () => {
              const prototype = Object.create(null);
              prototype.sku = 42;
              prototype.constructor = function Draft() {};
              Object.setPrototypeOf(prototype.constructor, Object.setPrototypeOf(function () {}, prototype));
              return Object.create(prototype);
            }
            """
    )]
    [InlineData(
        """
            () => {
              const prototype = Object.create(null);
              prototype.valueOf = Object.setPrototypeOf(function valueOf() {}, Object.setPrototypeOf(function () {}, prototype));
              return Object.create(prototype);
            }
            """
    )]
    [InlineData(
        """
            () => {
              const prototype = Object.defineProperty(Object.create(null), 'constructor', { get() { throw Error() } });
              Object.defineProperty(Object.prototype, 'value', { get() { throw Error() } });
              return Object.create(prototype);
            }
            """
    )]
    public async Task Rejects_a_result_with_a_custom_prototype_even_when_its_prototype_inherits_from_null(string source)
    {
        await AttemptAsync(session => AssertInvalidAsync(session, source, null));
    }

    [Theory]
    [InlineData("function () {}")]
    [InlineData("function () {}.bind(null)")]
    [InlineData("new Proxy(function () {}, {})")]
    public async Task Rejects_a_borrowed_native_method_with_a_fabricated_parent(string parent)
    {
        await AttemptAsync(session =>
            AssertInvalidAsync(
                session,
                "() => { const prototype = Object.assign(Object.create(null), { sku: 42, valueOf: Object.prototype.valueOf }); "
                    + "Object.setPrototypeOf(prototype.valueOf, Object.setPrototypeOf("
                    + parent
                    + ", prototype)); return Object.create(prototype); }",
                null
            )
        );
    }

    [Theory]
    [InlineData("Array.isArray")]
    [InlineData("Function.prototype")]
    public async Task Does_not_invoke_a_toString_accessor(string target)
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(
                session,
                $"<script>Object.defineProperty({target}, 'toString', {{ get() {{ throw Error() }} }})</script>"
            );
            Assert.Equal(42, await session.Web().EvaluateAsync<int>("42"));
        });
    }

    [Theory]
    [InlineData("delete Object.prototype.constructor")]
    [InlineData("Object.prototype.constructor = null")]
    [InlineData("delete Object.prototype.valueOf; delete Object.prototype.hasOwnProperty")]
    public async Task Preserves_plain_iframe_objects_after(string change)
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(
                session,
                $"<iframe srcdoc=\"<script>window.draft = {{ sku: 42 }}; {change}</script>\"></iframe>"
            );
            Assert.Equal(42, (await session.Web().EvaluateAsync<Dictionary<string, int>>("frames[0].draft"))!["sku"]);
        });
    }

    [Fact]
    public async Task Does_not_call_an_iframe_prototype_getter_when_checking_its_realm()
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(
                session,
                "<iframe srcdoc=\"<script>window.draft = { sku: 42 }; Object.defineProperty(Object.prototype, 'valueOf', { get() { throw Error() } });</script>\"></iframe>"
            );
            Assert.Equal(42, (await session.Web().EvaluateAsync<Dictionary<string, int>>("frames[0].draft"))!["sku"]);
        });
    }

    // Partial: upstream also asserts the two shared places are one object, which the typed result cannot be.
    [Fact]
    public async Task Partial_returns_JSON_only()
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(
                session,
                "<div></div><iframe srcdoc=\"<script>window.draft = { text: 'hello' }; window.saved = new Date(0);</script>\"></iframe>"
            );
            var draft = await session.Web().EvaluateAsync<Dictionary<string, string>>("frames[0].draft");
            Assert.Equal(new Dictionary<string, string> { ["text"] = "hello" }, draft);
            await AssertInvalidAsync(session, "frames[0].saved", "evaluate result must be JSON-safe");
            await AssertInvalidAsync(
                session,
                """() => document.querySelector("div").getBoundingClientRect()""",
                "evaluate result must be JSON-safe"
            );
            await AssertInvalidAsync(session, "() => document.body", null);
            var box = await session
                .Web()
                .EvaluateAsync<Dictionary<string, double>>(
                    """() => document.querySelector("div").getBoundingClientRect().toJSON()"""
                );
            Assert.True(box!.ContainsKey("width"));
            Assert.Equal(
                [new Item("a"), new Item("a")],
                (
                    await session
                        .Web()
                        .EvaluateAsync<Item[]>("""() => { const item = { sku: "a" }; return [item, item]; }""")
                )!
            );
            Assert.Equal(
                "quote \" line\n\u2028 \ud83d\ude00 lone \ud800",
                await session.Web().EvaluateAsync<string>("""() => "quote \" line\n\u2028 \ud83d\ude00 lone \ud800" """)
            );
        });
    }

    [Fact]
    public async Task Returns_each_object_the_page_returned_once_the_page_replaced_Map_with_one_that_lacks_methods_or_lies()
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(session, "<script>window.Map = class {};</script>");
            Assert.Equal(
                [new Item("a"), new Item("a")],
                (
                    await session
                        .Web()
                        .EvaluateAsync<Item[]>("""() => { const item = { sku: "a" }; return [item, item]; }""")
                )!
            );
            await SetContentAsync(
                session,
                "<script>window.Map = class { set(key, id) { this.last = id; } get() { return this.last >= 1 ? 1 : undefined; } };</script>"
            );
            Assert.Equal(
                [new Item("a"), new Item("b")],
                (await session.Web().EvaluateAsync<Item[]>("""() => [{ sku: "a" }, { sku: "b" }]"""))!
            );
        });
    }

    // .NET-only: System.Text.Json refuses a lone surrogate, which a page's string, property, or error message can hold.
    [Fact]
    public async Task Keeps_a_lone_surrogate_in_a_property_and_in_a_thrown_message()
    {
        await AttemptAsync(async session =>
        {
            var basket = await session
                .Web()
                .EvaluateAsync<Dictionary<string, string[]>>("""() => ({ items: ["a\ud800", "\\ b"] })""");
            Assert.Equal(["a\ud800", "\\ b"], basket!["items"]);
            var thrown = await Assert.ThrowsAsync<TestException>(() =>
                session.Web().EvaluateAsync<object>("""() => { throw new Error("bad \ud800"); }""")
            );
            Assert.Equal("EVALUATE_FAILED", thrown.Code);
            Assert.Contains("bad \ud800", thrown.Message);
        });
    }

    [Fact]
    public async Task Returns_a_result_after_the_page_deletes_or_replaces_the_globals_the_transport_could_use()
    {
        await AttemptAsync(async session =>
        {
            var result = await session
                .Web()
                .EvaluateAsync<Basket>(
                    "() => { delete window.Array; window.Map = 1; window.JSON = 1; window.Object = 1; window.String = 1; return { items: [1, \"two\"], ok: true }; }"
                );
            Assert.True(result!.Ok);
            Assert.Equal(2, result.Items.Length);
        });
    }

    // Upstream's 'keeps evaluating and locating once the page replaced Map and deleted other built-ins' (e2e-inc/e2e#3954): the
    // engine's scripts and selector engines run in the isolated world on Chromium, so the replaced and deleted globals do not reach them.
    [Fact]
    public async Task Keeps_evaluating_and_locating_once_the_page_replaced_Map_and_deleted_other_built_ins()
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(
                session,
                """<div>cart</div><script>window.Map = 1; for (const name of ["Set", "WeakMap", "WeakRef", "Symbol", "Array", "JSON", "Element"]) delete window[name];</script>"""
            );
            Assert.Equal("number", await session.Web().EvaluateAsync<string>("() => typeof window.Map"));
            Assert.Equal(1, await session.Web().Locator("div").CountAsync());
        });
    }

    [Fact]
    public async Task Keeps_returning_results_on_a_page_that_deleted_Array_and_JSON_and_hid___proto__()
    {
        await AttemptAsync(async session =>
        {
            await SetContentAsync(
                session,
                "<script>delete window.Array; delete window.JSON; delete Object.prototype.__proto__;</script>"
            );
            var basket = await session.Web().EvaluateAsync<Basket>("(n) => ({ items: [n, 'two'], ok: true })", 1);
            Assert.Equal(2, basket!.Items.Length);
            var pair = await session.Web().EvaluateAsync<int[]>("() => [1, 2]");
            Assert.Equal(new[] { 1, 2 }, pair);
        });
    }

    private static Task SetContentAsync(E2ESession session, string html) =>
        WebEngineAdapter.SurfaceOf(session.WebSession())!.Page().SetContentAsync(html);

    /// <summary>Evaluates <paramref name="source"/> and expects <c>INVALID_ARGUMENT</c>, with <paramref name="message"/> when given.</summary>
    private static async Task AssertInvalidAsync(E2ESession session, string source, string? message)
    {
        var error = await Assert.ThrowsAsync<TestException>(() => session.Web().EvaluateAsync<object>(source));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    /// <summary>Starts a script that never ends, waits until it runs, then lets <paramref name="close"/> take the browser from under it.</summary>
    private static async Task<E2EException> EvaluateWhileAsync(E2ESession session, Func<Task> close)
    {
        var started = new TaskCompletionSource();
        await WebEngineAdapter
            .SurfaceOf(session.WebSession())!
            .Page()
            .ExposeFunctionAsync("__e2eReady", () => started.TrySetResult());
        var pending = session.Web().EvaluateAsync<object>(Hang);
        await started.Task;
        await close();
        return await Assert.ThrowsAnyAsync<E2EException>(() => pending);
    }

    // .NET-only: no upstream it. A JavaScript string may hold a lone surrogate, which upstream passes back to the page as it is.
    [Theory]
    [InlineData("() => 'a\\ud800'", "\"a\\ud800\"")]
    [InlineData("() => ['a\\udc00', 1.5, null, true]", "[\"a\\udc00\",1.5,null,true]")]
    [InlineData("""() => ({ 'k\ud800': { ['__proto__']: 'x" : y' } })""", """{"k\ud800":{"__proto__":"x\" : y"}}""")]
    public async Task Passes_a_result_with_a_lone_surrogate_back_to_the_page(string source, string expected)
    {
        await AttemptAsync(async session =>
        {
            var result = await session.Web().EvaluateAsync<JsonElement>(source);
            Assert.Equal(expected, await session.Web().EvaluateAsync<string>("(v) => JSON.stringify(v)", result));
            var nested = await session.Web().EvaluateAsync<string>("(v) => JSON.stringify(v.result)", new { result });
            Assert.Equal(expected, nested);
            Assert.Equal(
                "NaN",
                await session.Web().EvaluateAsync<string>("(v) => `${v.bad}`", new { result, bad = double.NaN })
            );
            // Without the page's Array, Chromium runs the evaluation over CDP.
            await session.Web().EvaluateAsync<object>("() => { delete globalThis.Array; }");
            Assert.Equal(expected, await session.Web().EvaluateAsync<string>("(v) => JSON.stringify(v)", result));
        });
    }

    // .NET-only: no upstream it. Upstream passes a string that holds a lone surrogate to the page as it is.
    [Fact]
    public async Task Passes_a_string_with_a_lone_surrogate_to_the_page()
    {
        await AttemptAsync(async session =>
        {
            const string read = "(v) => JSON.stringify(v)";
            object[] arguments =
            [
                "a\ud800",
                '\udc00',
                new[] { "\udc00\ud83d\ude00" },
                new Dictionary<string, string> { ["k\ud800"] = "v" },
                new { text = "a\ud800", count = 1 },
                JsonNode.Parse("""{"k\ud800":["a\ud800"]}""")!,
            ];
            string[] expected =
            [
                "\"a\\ud800\"",
                "\"\\udc00\"",
                "[\"\\udc00\ud83d\ude00\"]",
                "{\"k\\ud800\":\"v\"}",
                "{\"text\":\"a\\ud800\",\"count\":1}",
                """{"k\ud800":["a\ud800"]}""",
            ];
            for (var index = 0; index < arguments.Length; index++)
            {
                Assert.Equal(expected[index], await session.Web().EvaluateAsync<string>(read, arguments[index]));
            }

            Assert.Equal(
                "NaN -Infinity 0.5 true",
                await session
                    .Web()
                    .EvaluateAsync<string>(
                        "(v) => `${v.bad} ${v.low} ${v.half} ${v.text === 'a\\ud800'}`",
                        new
                        {
                            text = "a\ud800",
                            bad = double.NaN,
                            low = float.NegativeInfinity,
                            half = 0.5f,
                        }
                    )
            );
            // Without the page's Array, Chromium runs the evaluation over CDP.
            await session.Web().EvaluateAsync<object>("() => { delete globalThis.Array; }");
            Assert.Equal(expected[0], await session.Web().EvaluateAsync<string>(read, arguments[0]));
        });
    }

    private static async Task AttemptAsync(Func<E2ESession, Task> body)
    {
        using var site = await TinySite.StartAsync("<!doctype html><title>Cart</title><h1>Cart</h1>");
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                BaseUrl = site.Url,
                HookApp = HookApps.At(site.Url),
                TestTitle = "context.evaluate error boundaries",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(1),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await using (session)
        {
            Exception? error = null;
            try
            {
                await session.Screen.NavigateAsync("/");
                await body(session);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            session.Complete(error);
            Assert.Null(error);
        }
    }

    private sealed record Item(string Sku);

    private sealed record Basket(object[] Items, bool Ok);

    private sealed record Counter(int Count);

    private sealed record Outcome(bool Success, string Message);
}
