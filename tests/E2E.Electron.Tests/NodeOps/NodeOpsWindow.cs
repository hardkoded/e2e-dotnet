// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Electron.Tests.NodeOps;

/// <summary>
/// The window and the helpers at the top of upstream's <c>tests/integration/node-ops.test.ts</c>: one hidden Electron window per test class
/// (upstream's <c>beforeAll</c> and <c>afterAll</c>), <c>run</c>, and <c>element</c>. The page functions upstream imports are the
/// <see cref="InPage.NodeOps"/> and <see cref="E2E.Engine.Masks"/> source constants here.
/// </summary>
public sealed class NodeOpsWindow : IAsyncLifetime
{
    private TestWindow? _window;

    internal DevTools DevTools { get; } = new();

    internal TestWindow Window => _window ?? throw new InvalidOperationException("The window opens before the tests.");

    public async Task InitializeAsync() => _window = await TestWindow.OpenTestWindowAsync();

    public async Task DisposeAsync()
    {
        if (_window is not null)
        {
            await _window.DisposeAsync();
        }
    }

    /// <summary>Runs one of the node operations on a node, as the engine does. Upstream's <c>run</c>.</summary>
    internal Task<JsonElement> Run(int node, string name, params object?[] args) =>
        DevTools.CallOnAsync(Window.Page, node, name, args);

    /// <summary>Upstream's <c>element</c>.</summary>
    internal Task<int> Element(string selector) => Window.ElementAsync(selector);

    /// <summary>Upstream's <c>expect(value).toEqual(expected)</c> for JSON, <paramref name="expected"/> being JSON text.</summary>
    internal static void AssertEqual(string expected, JsonElement actual)
    {
        var wanted = JsonNode.Parse(expected);
        var got = actual.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(actual.GetRawText());
        Assert.True(JsonNode.DeepEquals(wanted, got), $"expected {expected}, got {actual.GetRawText()}");
    }

    /// <summary>Upstream's <c>expect(value).toBeNull()</c>: an answer of nothing reads as null, as the protocol drops <c>undefined</c>.</summary>
    internal static void AssertNull(JsonElement actual) =>
        Assert.True(
            actual.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined,
            $"expected null, got {actual.GetRawText()}"
        );

    internal static void AssertSequence(string?[] expected, string?[]? actual) =>
        Assert.True(
            expected.SequenceEqual(actual!),
            $"expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual ?? [])}]"
        );

    internal static void AssertBool(bool expected, JsonElement actual) =>
        Assert.Equal(expected ? JsonValueKind.True : JsonValueKind.False, actual.ValueKind);

    internal static void AssertString(string expected, JsonElement actual) =>
        Assert.Equal(expected, actual.GetString());

    /// <summary>Upstream's <c>await expect(promise).rejects.toThrow(pattern)</c>.</summary>
    internal static async Task AssertRejects(Task work, string pattern)
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(() => work);
        Assert.Matches(new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(1)), error.Message);
    }
}
