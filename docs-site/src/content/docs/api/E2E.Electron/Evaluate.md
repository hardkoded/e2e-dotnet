---
title: "Evaluate"
description: "Test code run inside the app, in its main process or in a window's page: the function sent as source text, its argument as a protocol value, and what it retu..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Evaluate"
  hidden: true
---

<a id="E2E_Electron_Evaluate"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public static class Evaluate
```


Test code run inside the app, in its main process or in a window's page: the function sent as source text, its argument as a protocol
value, and what it returns brought back as plain data. Port of upstream's `evaluate.ts`. .NET-only holder name: C# has no free
functions. Not ported: `functionSource`, which prints a JavaScript function's source; a .NET caller passes the source text itself.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Evaluate.cs)

## Fields

<a id="E2E_Electron_Evaluate_PlainData"></a>

### PlainData


```csharp
public const string PlainData = "function plainData(value) {\n  const holders = new Set();\n  const plain = (item, depth) => {\n    if (typeof item === 'function' || typeof item === 'symbol') return undefined;\n    if (typeof item === 'bigint') return item.toString();\n    if (typeof item !== 'object' || item === null) return item;\n    if (item instanceof Date) return item.toJSON();\n    if (holders.has(item) || depth > 32) return undefined;\n    holders.add(item);\n    try {\n      if (Array.isArray(item)) return item.map((entry) => plain(entry, depth + 1) ?? null);\n      const out = {};\n      for (const key of Object.keys(item)) {\n        let entry;\n        try {\n          entry = plain(item[key], depth + 1);\n        } catch {\n          // A getter that throws has no value to send.\n        }\n        // Defined, not assigned: a key named __proto__ is data too.\n        if (entry !== undefined) Object.defineProperty(out, key, { value: entry, enumerable: true, writable: true, configurable: true });\n      }\n      return out;\n    } finally {\n      holders.delete(item);\n    }\n  };\n  return plain(value, 0);\n}"
```


Upstream's `plainData`: a value as the plain data that crosses the protocol: objects and arrays of primitives. A function or a
symbol is left out, as is a reference back to an object that holds it, so a `BrowserWindow` or a timer comes back as the plain
part of what it is rather than failing the call. Runs in the main process, sent as source text: self-contained.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_Evaluate_CallForPlainDataAsync_"></a>
<a id="E2E_Electron_Evaluate_CallForPlainDataAsync_E2E_Engine_Cdp_Session_System_String_System_String_System_Object_System_Collections_Generic_IReadOnlyList_System_Object__System_Boolean_"></a>

### `CallForPlainDataAsync(Session, string, string, object?, IReadOnlyList<object>?, bool)`


```csharp
public static Task<object?> CallForPlainDataAsync(Session session, string objectId, string source, object? arg, IReadOnlyList<object>? leading = null, bool userGesture = false)
```


Calls the function `source` on the remote object `objectId` with `leading` and then
`arg`, awaits it, and returns its result as plain data ([PlainData](#E2E_Electron_Evaluate_PlainData)). Throws
[EvaluateException](/api/E2E.Electron/EvaluateException/) when the function throws. The result is the protocol's JSON value (a [JsonElement](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement), null when there is none),
or a [double](https://learn.microsoft.com/dotnet/api/system.double) for a NaN, an infinity, or -0, which JSON cannot hold. Upstream's `callForPlainData`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [Session](/api/E2E.Engine.Cdp/Session/) |  |
| `objectId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `source` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `leading` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `userGesture` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Evaluate_CheckJsonArgument_"></a>
<a id="E2E_Electron_Evaluate_CheckJsonArgument_System_Object_System_String_"></a>

### CheckJsonArgument(object?, string)


```csharp
public static void CheckJsonArgument(object? arg, string caller)
```


Refuses an argument that is not plain JSON, in the caller's name: it crosses the protocol as a value, where a function or a
non-finite number would be changed rather than refused. Upstream's `checkJsonArgument`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `caller` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_Evaluate_DescribeException_"></a>
<a id="E2E_Electron_Evaluate_DescribeException_System_Text_Json_JsonElement_"></a>

### DescribeException(JsonElement)


```csharp
public static string DescribeException(JsonElement details)
```


What a thrown value says of itself: a thrown string whole, else the first line. Upstream's `describeException`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `details` | [JsonElement](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
