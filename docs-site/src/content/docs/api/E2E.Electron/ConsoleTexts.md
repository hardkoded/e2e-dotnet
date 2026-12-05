---
title: "ConsoleTexts"
description: "The text of a console call, from the arguments the DevTools protocol reports it with. Port of upstream's console-text.ts. .NET-only holder name: C# has no fr..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ConsoleTexts"
  hidden: true
---

<a id="E2E_Electron_ConsoleTexts"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public static class ConsoleTexts
```


The text of a console call, from the arguments the DevTools protocol reports it with. Port of upstream's `console-text.ts`.
.NET-only holder name: C# has no free functions. An argument is a protocol `Runtime.RemoteObject` as JSON.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ConsoleText.cs)

## Methods

<a id="E2E_Electron_ConsoleTexts_ConsoleText_"></a>
<a id="E2E_Electron_ConsoleTexts_ConsoleText_System_Collections_Generic_IEnumerable_System_Text_Json_JsonElement__"></a>

### `ConsoleText(IEnumerable<JsonElement>)`


```csharp
public static string ConsoleText(IEnumerable<JsonElement> args)
```


A console call's arguments as one line, the way a terminal would print them. Upstream's `consoleText`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `args` | [IEnumerable&lt;JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
