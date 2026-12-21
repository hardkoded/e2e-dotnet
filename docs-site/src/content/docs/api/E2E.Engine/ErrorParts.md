---
title: "ErrorParts"
description: "The parts of an error nothing in the app caught: upstream's inline { name, message, stack } of a pageError event."
editUrl: false
prev: false
next: false
sidebar:
  label: "ErrorParts"
  hidden: true
---

<a id="E2E_Engine_ErrorParts"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record ErrorParts : IEquatable<ErrorParts>
```


The parts of an error nothing in the app caught: upstream's inline `{ name, message, stack }` of a `pageError` event.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ErrorParts&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/AppLogEntry.cs)

## Constructors

<a id="E2E_Engine_ErrorParts__ctor_"></a>
<a id="E2E_Engine_ErrorParts__ctor_System_String_System_String_System_String_"></a>

### ErrorParts(string, string, string)


```csharp
public ErrorParts(string Name, string Message, string Stack)
```


The parts of an error nothing in the app caught: upstream's inline `{ name, message, stack }` of a `pageError` event.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error's name, such as `TypeError`; empty when the engine reports none. |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error's message. |
| `Stack` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The stack as the app's runtime printed it; empty when the engine reports none. |

## Properties

<a id="E2E_Engine_ErrorParts_Message_"></a>
<a id="E2E_Engine_ErrorParts_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


The error's message.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_ErrorParts_Name_"></a>
<a id="E2E_Engine_ErrorParts_Name"></a>

### Name


```csharp
public string Name { get; init; }
```


The error's name, such as `TypeError`; empty when the engine reports none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_ErrorParts_Stack_"></a>
<a id="E2E_Engine_ErrorParts_Stack"></a>

### Stack


```csharp
public string Stack { get; init; }
```


The stack as the app's runtime printed it; empty when the engine reports none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
