---
title: "ConsoleTexts"
description: "The text of a console call, and where it was made, and an exception nothing caught as a pageError entry, from what the DevTools protocol reports them with. P..."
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


The text of a console call, and where it was made, and an exception nothing caught as a `pageError` entry, from what the DevTools
protocol reports them with. Port of upstream's `console-text.ts`.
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

<a id="E2E_Electron_ConsoleTexts_ExceptionEvent_"></a>
<a id="E2E_Electron_ConsoleTexts_ExceptionEvent_System_Text_Json_JsonElement_"></a>

### ExceptionEvent(JsonElement)


```csharp
public static AppLogEntry ExceptionEvent(JsonElement details)
```


An exception nothing in the page caught, as a [Error](/api/E2E/AppLogSource/#E2E_AppLogSource_Error) entry: the parts [Errors](/api/E2E/App/#E2E_App_Errors) returns, which the
trace's line is made of. The protocol describes an `Error` by its stack, which starts with its name and message, or with its name alone
when it has no message, and anything else thrown by its value. Some arrive with no exception object, only the line V8 printed
(`Uncaught TypeError: x is undefined`) and the frames, as one thrown by a function `screen.evaluate` ran does: those are read
into the same shape. The stack is cut from the message where its first frame starts, past any line of the message that reads like a frame.
Upstream's `exceptionEvent`; its entry carries the line core would make of the parts, since an [AppLogEntry](/api/E2E.Engine/AppLogEntry/) has a text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `details` | [JsonElement](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement) | A protocol `Runtime.ExceptionDetails` as JSON. |

**Returns:** [AppLogEntry](/api/E2E.Engine/AppLogEntry/)

<a id="E2E_Electron_ConsoleTexts_LevelOf_"></a>
<a id="E2E_Electron_ConsoleTexts_LevelOf_System_String_"></a>

### LevelOf(string)


```csharp
public static AppLogLevel LevelOf(string type)
```


A console call's type (`log`, `warning`, `trace`) as an entry's level. Upstream's `levelOf`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `type` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_Electron_ConsoleTexts_LocationOf_"></a>
<a id="E2E_Electron_ConsoleTexts_LocationOf_System_Nullable_System_Text_Json_JsonElement__"></a>

### LocationOf(JsonElement?)


```csharp
public static LogLocation? LocationOf(JsonElement? stackTrace)
```


Where the top frame of a stack is, 1-based as [LogLocation](/api/E2E/LogLocation/) counts. Upstream's `locationOf`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `stackTrace` | [JsonElement?](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement) | A protocol `Runtime.StackTrace` as JSON, or null. |

**Returns:** [LogLocation](/api/E2E/LogLocation/)
