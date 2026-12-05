---
title: "KeyDescription"
description: "One key as a key event describes it. Upstream's KeyDescription."
editUrl: false
prev: false
next: false
sidebar:
  label: "KeyDescription"
  hidden: true
---

<a id="E2E_Electron_Cdp_KeyDescription"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed record KeyDescription : IEquatable<KeyDescription>
```


One key as a key event describes it. Upstream's `KeyDescription`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;KeyDescription&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Keys.cs)

## Constructors

<a id="E2E_Electron_Cdp_KeyDescription__ctor_"></a>
<a id="E2E_Electron_Cdp_KeyDescription__ctor_System_String_System_Int32_System_Int32_System_String_System_String_System_Int32_E2E_Electron_Cdp_KeyDescription_"></a>

### KeyDescription(string, int, int, string, string, int, KeyDescription?)


```csharp
public KeyDescription(string Key, int KeyCode, int KeyCodeWithoutLocation, string Code, string Text, int Location, KeyDescription? Shifted = null)
```


One key as a key event describes it. Upstream's `KeyDescription`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `KeyCode` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `KeyCodeWithoutLocation` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Location` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Shifted` | [KeyDescription](./) |  |

## Properties

<a id="E2E_Electron_Cdp_KeyDescription_Code_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_Code"></a>

### Code


```csharp
public string Code { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_Cdp_KeyDescription_Key_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_Key"></a>

### Key


```csharp
public string Key { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_Cdp_KeyDescription_KeyCode_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_KeyCode"></a>

### KeyCode


```csharp
public int KeyCode { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_Cdp_KeyDescription_KeyCodeWithoutLocation_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_KeyCodeWithoutLocation"></a>

### KeyCodeWithoutLocation


```csharp
public int KeyCodeWithoutLocation { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_Cdp_KeyDescription_Location_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_Location"></a>

### Location


```csharp
public int Location { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_Cdp_KeyDescription_Shifted_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_Shifted"></a>

### Shifted


```csharp
public KeyDescription? Shifted { get; init; }
```


**Value:** [KeyDescription](./)

<a id="E2E_Electron_Cdp_KeyDescription_Text_"></a>
<a id="E2E_Electron_Cdp_KeyDescription_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
