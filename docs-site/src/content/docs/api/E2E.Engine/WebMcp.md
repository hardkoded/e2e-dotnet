---
title: "WebMcp"
description: "screen.webMcp: the tools a tab's page registers through WebMCP, listed and called from test code, and the launch settings that turn WebMCP on (upstream web/s..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebMcp"
  hidden: true
---

<a id="E2E_Engine_WebMcp"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebMcp
```


`screen.webMcp`: the tools a tab's page registers through WebMCP, listed and called from test code, and the launch settings that turn
WebMCP on (upstream `web/src/webmcp.ts`). Read it from [WebMcp](/api/E2E.Engine/WebScreenMembers/#E2E_Engine_WebScreenMembers_WebMcp).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

The engine talks to the page's own `modelContext` from one in-page function, so everything the page answers (the tools, a missing tool, a
tool that threw) comes back as data. A call that rejects on the engine's side is then never the tool's own failure: the page navigated,
closed, or ran out of time. A result is read from its text, the one form every browser can give. WebMCP hands a result to its caller as
text, which is all Chromium gives; Firefox gives the value, so the page function writes that text itself.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebMcp.cs)

## Methods

<a id="E2E_Engine_WebMcp_CallToolAsync_"></a>
<a id="E2E_Engine_WebMcp_CallToolAsync_System_String_System_Nullable_System_Text_Json_JsonElement__System_Threading_CancellationToken_"></a>

### CallToolAsync(string, JsonElement?, CancellationToken)


```csharp
public Task<JsonElement> CallToolAsync(string name, JsonElement? input = null, CancellationToken cancellationToken = default)
```


Calls one tool with `input`, a JSON object (an empty one when left out or `null`), and resolves with what its
`execute` resolved to, usually an object with a `content` array; a result with `isError: true` comes back as it is, and a
tool that resolves with nothing gives JSON `null`. Upstream's `callTool`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `input` | [JsonElement?](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: `name` is empty, or `input` is not a JSON object. `ACTION_FAILED`: the page registers no tool of that name (the message names the ones it does), or the tool throws or resolves with something JSON cannot hold. |
| [EngineException](/api/E2E/EngineException/) | `ACTION_MAY_HAVE_COMMITTED`: the call ended before the tool answered, because the tool navigated the page or the time ran out; the tool may have run. `UNSUPPORTED_CAPABILITY`: the page has no WebMCP. |

<a id="E2E_Engine_WebMcp_ListToolsAsync_"></a>
<a id="E2E_Engine_WebMcp_ListToolsAsync_System_Threading_CancellationToken_"></a>

### ListToolsAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<WebMcpTool>> ListToolsAsync(CancellationToken cancellationToken = default)
```


Returns the tools the page has registered now. A listing cut off by the page loading another document on its own is read again once
that document has loaded. Upstream's `listTools`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;WebMcpTool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

**Exceptions**

| Type | Condition |
| --- | --- |
| [EngineException](/api/E2E/EngineException/) | `UNSUPPORTED_CAPABILITY`: the page has no WebMCP, because the browser runs without it or the page is not a secure context. |
