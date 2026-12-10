// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Electron.Cdp;
using E2E.Electron.InPage;
using CdpSession = E2E.Electron.Cdp.Session;

namespace E2E.Electron;

/// <summary>
/// One DOM snapshot of a window's main document, indexed, with the document's title. Upstream's <c>DocumentSnapshot</c> in
/// <c>devtools.ts</c>.
/// </summary>
/// <param name="Dom">The indexed snapshot.</param>
/// <param name="Title">The document's title.</param>
/// <param name="BaseUrl">The URL the document resolves its relative links against: its &lt;base href&gt;, else its own.</param>
/// <param name="DocumentUrl">The address of the document the snapshot is of (<c>DOMSnapshot</c>'s <c>documentURL</c>). .NET-only: upstream reads the page's address after the read.</param>
internal sealed record DocumentSnapshot(DomSnapshot Dom, string Title, string? BaseUrl, string DocumentUrl = "");

/// <summary>
/// The DevTools protocol calls on a window's nodes: the ones that run <c>in-page/</c> functions in the engine's isolated world, and the DOM
/// snapshot. Port of upstream's <c>devtools.ts</c>.
/// </summary>
internal sealed class DevTools
{
    private static int s_objectGroups;

    /// <summary>.NET-only: what a test runs as a window's DOM is asked for. Upstream's tests replace <c>devtools.read</c> on an instance.</summary>
    internal Func<PageTarget, Task>? BeforeSnapshotForTest { get; set; }

    /// <summary>
    /// Runs one of the <see cref="NodeOps"/> (<paramref name="name"/>, one of its constants) on a node in the isolated world and returns its
    /// JSON result: <c>default</c> (kind <see cref="JsonValueKind.Undefined"/>) when it answers nothing. The node is resolved fresh from its
    /// backend id, so a node the document dropped fails as stale. Upstream's <c>callOn</c>.
    /// </summary>
    public Task<JsonElement> CallOnAsync(PageTarget page, int backendNodeId, string name, params object?[] args) =>
        InWorldAsync(page, async (session, executionContextId, objectGroup) =>
        {
            var objectId = await ResolveAsync(session, backendNodeId, executionContextId, objectGroup)
                .ConfigureAwait(false);
            var response = await session
                .SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId,
                        functionDeclaration = NodeOps.NodeOp,
                        arguments = new object[] { new { objectId }, new { value = name }, new { value = args } },
                        returnByValue = true,
                        awaitPromise = true,
                    }
                )
                .ConfigureAwait(false);
            ThrowIfException(response);
            return response.GetProperty("result").TryGetProperty("value", out var value) ? value.Clone() : default;
        });

    /// <inheritdoc cref="CallOnAsync(PageTarget, int, string, object?[])"/>
    public async Task<T?> CallOnAsync<T>(PageTarget page, int backendNodeId, string name, params object?[] args)
    {
        var value = await CallOnAsync(page, backendNodeId, name, args).ConfigureAwait(false);
        return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? default : value.Deserialize<T>();
    }

    /// <summary>
    /// The backend id of the element a field action on the node works on: the node's own, or, for the text of a label, the control the
    /// label names (<see cref="NodeOps.FollowLabel"/>). Upstream's <c>followLabel</c>.
    /// </summary>
    public Task<int> FollowLabelAsync(PageTarget page, int backendNodeId) =>
        InWorldAsync(page, async (session, executionContextId, objectGroup) =>
        {
            var objectId = await ResolveAsync(session, backendNodeId, executionContextId, objectGroup)
                .ConfigureAwait(false);
            var response = await session
                .SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId,
                        functionDeclaration = NodeOps.NodeOp,
                        arguments = new object[]
                        {
                            new { objectId },
                            new { value = NodeOps.FollowLabel },
                            new { value = Array.Empty<object>() },
                        },
                        objectGroup,
                    }
                )
                .ConfigureAwait(false);
            ThrowIfException(response);
            if (
                !response.GetProperty("result").TryGetProperty("objectId", out var resultId)
                || resultId.GetString() is not { } followed
            )
            {
                return backendNodeId;
            }

            var described = await session
                .SendAsync("DOM.describeNode", new { objectId = followed })
                .ConfigureAwait(false);
            return described.GetProperty("node").GetProperty("backendNodeId").GetInt32();
        });

    /// <summary>
    /// Whether the element with keyboard focus takes typed text. Page script stops at the host of a closed shadow root; the DevTools
    /// protocol reaches into one, so the walk goes on inside until it finds the focused element. Upstream's <c>focusedTakesText</c>.
    /// </summary>
    public Task<bool> FocusedTakesTextAsync(PageTarget page) =>
        InWorldAsync(page, async (session, executionContextId, objectGroup) =>
        {
            async Task<string?> FocusedUnder(string objectId)
            {
                var response = await session
                    .SendAsync(
                        "Runtime.callFunctionOn",
                        new
                        {
                            objectId,
                            functionDeclaration = NodeOps.ActiveUnder,
                            arguments = new object[] { new { objectId } },
                            objectGroup,
                        }
                    )
                    .ConfigureAwait(false);
                return response.GetProperty("result").TryGetProperty("objectId", out var id) ? id.GetString() : null;
            }

            var evaluated = await session
                .SendAsync(
                    "Runtime.evaluate",
                    new
                    {
                        expression = "document",
                        contextId = executionContextId,
                        objectGroup,
                    }
                )
                .ConfigureAwait(false);
            var first =
                evaluated.GetProperty("result").TryGetProperty("objectId", out var documentId)
                && documentId.GetString() is { } document
                    ? await FocusedUnder(document).ConfigureAwait(false)
                    : null;
            if (first is null)
            {
                return false;
            }

            var active = first;
            while (true)
            {
                var described = await session
                    .SendAsync(
                        "DOM.describeNode",
                        new
                        {
                            objectId = active,
                            depth = 1,
                            pierce = true,
                        }
                    )
                    .ConfigureAwait(false);
                var node = described.GetProperty("node");
                int? closed = null;
                if (node.TryGetProperty("shadowRoots", out var roots))
                {
                    foreach (var root in roots.EnumerateArray())
                    {
                        if (root.TryGetProperty("shadowRootType", out var type) && type.GetString() == "closed")
                        {
                            closed = root.GetProperty("backendNodeId").GetInt32();
                            break;
                        }
                    }
                }

                if (closed is null)
                {
                    break;
                }

                var rootId = await ResolveOrNullAsync(session, closed.Value, executionContextId, objectGroup)
                    .ConfigureAwait(false);
                // Nothing focused inside: the host itself has focus.
                var inner = rootId is null ? null : await FocusedUnder(rootId).ConfigureAwait(false);
                if (inner is null)
                {
                    break;
                }

                active = inner;
            }

            var response = await session
                .SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId = active,
                        functionDeclaration = NodeOps.NodeOp,
                        arguments = new object[]
                        {
                            new { objectId = active },
                            new { value = NodeOps.TakesText },
                            new { value = Array.Empty<object>() },
                        },
                        returnByValue = true,
                    }
                )
                .ConfigureAwait(false);
            var result = response.GetProperty("result");
            return result.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.True;
        });

    /// <summary>
    /// The backend ids of the elements a CSS selector matches in the window's document and in each open shadow root
    /// (<see cref="NodeOps.QueryAll"/>), run in the isolated world. Upstream's <c>querySelectorAll</c>.
    /// </summary>
    public Task<IReadOnlySet<int>> QuerySelectorAllAsync(PageTarget page, string selector) =>
        InWorldAsync<IReadOnlySet<int>>(page, async (session, contextId, objectGroup) =>
        {
            var evaluated = await session
                .SendAsync(
                    "Runtime.evaluate",
                    new
                    {
                        expression = $"({NodeOps.QueryAll})({JsonSerializer.Serialize(selector)})",
                        contextId,
                        objectGroup,
                    }
                )
                .ConfigureAwait(false);
            if (evaluated.TryGetProperty("exceptionDetails", out var details))
            {
                throw new TestException(
                    "INVALID_LOCATOR",
                    $"{JsonSerializer.Serialize(selector)} is not a CSS selector: {FirstLine(PageTarget.Thrown(details))}"
                );
            }

            if (
                !evaluated.GetProperty("result").TryGetProperty("objectId", out var listId)
                || listId.GetString() is not { } list
            )
            {
                return new HashSet<int>();
            }

            var properties = await session
                .SendAsync("Runtime.getProperties", new { objectId = list, ownProperties = true })
                .ConfigureAwait(false);
            // One round trip per match, sent together: a broad selector on a long list is read on every poll of an expect.
            var pending = new List<Task<JsonElement>>();
            foreach (var entry in properties.GetProperty("result").EnumerateArray())
            {
                var name = entry.GetProperty("name").GetString() ?? "";
                if (
                    name.Length > 0
                    && name.All(char.IsAsciiDigit)
                    && entry.TryGetProperty("value", out var value)
                    && value.TryGetProperty("objectId", out var elementId)
                )
                {
                    pending.Add(session.SendAsync("DOM.describeNode", new { objectId = elementId.GetString() }));
                }
            }

            var described = await Task.WhenAll(pending).ConfigureAwait(false);
            return described
                .Select(each => each.GetProperty("node").GetProperty("backendNodeId").GetInt32())
                .ToHashSet();
        });

    /// <summary>
    /// One DOM snapshot of the window's main document, the only place one is captured; null while it has none. Upstream's <c>snapshot</c>.
    /// </summary>
    public async Task<DocumentSnapshot?> SnapshotAsync(PageTarget page)
    {
        if (BeforeSnapshotForTest is { } before)
        {
            await before(page).ConfigureAwait(false);
        }

        var captured = await page
            .Session.SendAsync("DOMSnapshot.captureSnapshot", new { computedStyles = Snapshot.SnapshotStyles })
            .ConfigureAwait(false);
        var documents = captured.GetProperty("documents");
        if (documents.GetArrayLength() == 0)
        {
            return null;
        }

        var strings = captured.GetProperty("strings").Deserialize<List<string>>() ?? [];
        var document = documents[0];
        string StringAt(string property) =>
            document.TryGetProperty(property, out var index)
            && index.TryGetInt32(out var at)
            && at >= 0
            && at < strings.Count
                ? strings[at]
                : "";
        var baseUrl =
            document.TryGetProperty("baseURL", out var baseIndex)
            && baseIndex.TryGetInt32(out var baseAt)
            && baseAt >= 0
            && baseAt < strings.Count
                ? strings[baseAt]
                : null;
        return new DocumentSnapshot(
            new DomSnapshot(document.Deserialize<SnapshotDocument>()!, strings),
            StringAt("title"),
            baseUrl,
            StringAt("documentURL")
        );
    }

    private static string FirstLine(string text)
    {
        var end = text.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? text : text[..end];
    }

    private static void ThrowIfException(JsonElement response)
    {
        if (response.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException(PageTarget.Thrown(details));
        }
    }

    /// <summary>A DevTools object group of one call's own: releasing it frees that call's handles and never another's still in use.</summary>
    private static string NewObjectGroup() => $"{PageTarget.WorldName}{Interlocked.Increment(ref s_objectGroups)}";

    private static async Task<string> ResolveAsync(
        CdpSession session,
        int backendNodeId,
        int executionContextId,
        string objectGroup
    ) =>
        await ResolveOrNullAsync(session, backendNodeId, executionContextId, objectGroup).ConfigureAwait(false)
        ?? throw ElectronErrors.Stale($"node {backendNodeId} is no longer in the window");

    private static async Task<string?> ResolveOrNullAsync(
        CdpSession session,
        int backendNodeId,
        int executionContextId,
        string objectGroup
    )
    {
        var resolved = await session
            .SendAsync(
                "DOM.resolveNode",
                new
                {
                    backendNodeId,
                    executionContextId,
                    objectGroup,
                }
            )
            .ConfigureAwait(false);
        return resolved.GetProperty("object").TryGetProperty("objectId", out var id) ? id.GetString() : null;
    }

    /// <summary>Runs <paramref name="work"/> in the window's isolated world with an object group of its own, released when the call ends.</summary>
    private static async Task<T> InWorldAsync<T>(PageTarget page, Func<CdpSession, int, string, Task<T>> work)
    {
        var session = page.Session;
        var contextId = await page.WorldAsync().ConfigureAwait(false);
        var group = NewObjectGroup();
        try
        {
            return await work(session, contextId, group).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await session
                    .SendAsync("Runtime.releaseObjectGroup", new { objectGroup = group })
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream's .catch(() => undefined): the call's own result stands.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                // Nothing to restore: the session may be gone already.
                System.Diagnostics.Debug.WriteLine($"releasing a DevTools object group: {cause.Message}");
            }
        }
    }
}
