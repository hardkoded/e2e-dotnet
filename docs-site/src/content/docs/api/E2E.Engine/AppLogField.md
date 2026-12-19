---
title: "AppLogField"
description: "A text field of an app log entry that can be cut at its limit (upstream's AppLogField)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppLogField"
  hidden: true
---

<a id="E2E_Engine_AppLogField"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public enum AppLogField
```


A text field of an app log entry that can be cut at its limit (upstream's `AppLogField`).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/AppLogEntry.cs)

## Fields

<a id="E2E_Engine_AppLogField_Message"></a>

### Message


```csharp
Message = 3
```


An error's message.

**Value:** [AppLogField](./)

<a id="E2E_Engine_AppLogField_Name"></a>

### Name


```csharp
Name = 2
```


An error's name.

**Value:** [AppLogField](./)

<a id="E2E_Engine_AppLogField_Stack"></a>

### Stack


```csharp
Stack = 4
```


An error's stack.

**Value:** [AppLogField](./)

<a id="E2E_Engine_AppLogField_Text"></a>

### Text


```csharp
Text = 0
```


A console entry's text.

**Value:** [AppLogField](./)

<a id="E2E_Engine_AppLogField_Url"></a>

### Url


```csharp
Url = 1
```


A console entry's location URL.

**Value:** [AppLogField](./)
