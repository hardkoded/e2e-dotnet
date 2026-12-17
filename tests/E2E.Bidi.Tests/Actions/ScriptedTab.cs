// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Bidi.Tests.Actions;

/// <summary>A page call's answer: what the page library returns, as its JSON string, or the exception it throws. Upstream's <c>PageAnswer</c>.</summary>
internal abstract record PageAnswer
{
    /// <summary>A value the page library returns.</summary>
    public static PageAnswer Value(object? value) => new Returned(value);

    /// <summary>An exception the page library throws.</summary>
    public static PageAnswer Exception(string text) => new Thrown(text);

    internal sealed record Returned(object? Json) : PageAnswer;

    internal sealed record Thrown(string Text) : PageAnswer;
}

/// <summary>
/// The helpers of upstream's <c>actions.test.ts</c> that stand for a browser: <c>offlineTab</c>, <c>scriptedTab</c>, and <c>budgetFor</c>.
/// </summary>
internal static class ActionsFixtures
{
    /// <summary>
    /// A budget of three seconds for an action named <paramref name="label"/>. Upstream's <c>budgetFor</c> gives one second; a loaded CI runner
    /// can spend that on the first probe alone (a cold start), and the action then fails as "never became actionable" instead of the outcome
    /// the test asserts. No test here relies on the budget running out.
    /// </summary>
    public static global::E2E.Bidi.Budget BudgetFor(string label) =>
        new(new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(3000) }, label);

    /// <summary>A tab whose browser fails every command: the checks under test run before any reaches it. Upstream's <c>offlineTab</c>.</summary>
    public static async Task<ScriptedTab> OfflineTabAsync() =>
        await ScriptedTab.StartRawAsync(_ => FakeAnswer.Error("unknown error", "no browser in a unit test"));

    /// <summary>
    /// A tab whose page answers each library call through <paramref name="answer"/>, by the call's name and arguments (a node op as the op's
    /// name first), and every other script with <paramref name="script"/> (the JSON of a remote value). Input goes through and is recorded in
    /// <see cref="ScriptedTab.Inputs"/>. Upstream's <c>scriptedTab</c>.
    /// </summary>
    public static async Task<ScriptedTab> ScriptedTabAsync(
        Func<string, JsonElement[], Task<PageAnswer>> answer,
        Func<string> script
    )
    {
        ScriptedTab? page = null;
        page = await ScriptedTab.StartRawAsync(async command =>
        {
            if (command.Method == "input.performActions")
            {
                page!.Record(command.Params);
                return FakeAnswer.Success("{}");
            }

            // A library call sends its name and its arguments as JSON; a node op's are the page id, the op, and the op's.
            var arguments = command.Params.TryGetProperty("arguments", out var found) ? found : default;
            var library =
                command.Params.GetProperty("functionDeclaration").GetString() == E2E.Bidi.PageLib.LibraryCall
                && arguments.ValueKind == JsonValueKind.Array
                && arguments.GetArrayLength() == 2;
            if (!library)
            {
                return FakeAnswer.Success($$"""{"type":"success","realm":"r","result":{{script()}}}""");
            }

            var name = arguments[0].GetProperty("value").GetString()!;
            var args = JsonDocument.Parse(arguments[1].GetProperty("value").GetString()!).RootElement;
            var items = args.EnumerateArray().Select(item => item.Clone()).ToArray();
            var got =
                name == "op"
                    ? await answer(
                        items[1].GetString()!,
                        items.Length > 2 && items[2].ValueKind == JsonValueKind.Array
                            ? items[2].EnumerateArray().Select(item => item.Clone()).ToArray()
                            : []
                    )
                    : await answer(name, items);
            return got switch
            {
                PageAnswer.Thrown thrown => FakeAnswer.Success(
                    """{"type":"exception","realm":"r","exceptionDetails":{"lineNumber":0,"columnNumber":0,"exception":{"type":"error"},"stackTrace":{"callFrames":[]},"text":"""
                        + JsonSerializer.Serialize(thrown.Text)
                        + "}}"
                ),
                PageAnswer.Returned returned => FakeAnswer.Success(
                    """{"type":"success","realm":"r","result":{"type":"string","value":"""
                        + JsonSerializer.Serialize(JsonSerializer.Serialize(returned.Json))
                        + "}}"
                ),
                _ => throw new InvalidOperationException("A page answer is a value or an exception."),
            };
        });
        return page;
    }

    /// <inheritdoc cref="ScriptedTabAsync(Func{string, JsonElement[], Task{PageAnswer}}, Func{string})"/>
    public static Task<ScriptedTab> ScriptedTabAsync(Func<string, PageAnswer> answer, Func<string> script) =>
        ScriptedTabAsync((name, _) => Task.FromResult(answer(name)), script);

    /// <summary>The remote value <c>null</c>, the answer of a script that returns nothing.</summary>
    public static string NullValue() => """{"type":"null"}""";
}

/// <summary>A tab over a fake browser, and the input its browser received.</summary>
internal sealed class ScriptedTab : IAsyncDisposable
{
    private readonly FakeBrowser _browser;
    private readonly List<JsonElement> _inputs = [];

    private ScriptedTab(FakeBrowser browser, bool syncFrameBeforeWheel)
    {
        _browser = browser;
        Tab = new E2E.Bidi.Tab(browser.Driver, "top", null, syncFrameBeforeWheel);
    }

    /// <summary>The tab.</summary>
    public E2E.Bidi.Tab Tab { get; }

    /// <summary>The <c>input.performActions</c> parameters the browser received, in order. Upstream's <c>inputs</c>.</summary>
    public IReadOnlyList<JsonElement> Inputs
    {
        get
        {
            lock (_inputs)
            {
                return [.. _inputs];
            }
        }
    }

    internal static async Task<ScriptedTab> StartRawAsync(
        Func<FakeCommand, Task<FakeAnswer>> handler,
        bool syncFrameBeforeWheel = false
    )
    {
        var browser = await FakeBrowser.StartAsync(command => handler(command));
        return new ScriptedTab(browser, syncFrameBeforeWheel);
    }

    internal static Task<ScriptedTab> StartRawAsync(Func<FakeCommand, FakeAnswer> handler) =>
        StartRawAsync(command => Task.FromResult(handler(command)));

    /// <summary>Notes an input the browser received.</summary>
    internal void Record(JsonElement parameters)
    {
        lock (_inputs)
        {
            _inputs.Add(parameters.Clone());
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _browser.DisposeAsync();
}
