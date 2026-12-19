---
title: "AppLogLevel"
description: "How bad a line the app logged was (upstream's LogLevel)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppLogLevel"
  hidden: true
---

<a id="E2E_AppLogLevel"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum AppLogLevel
```


How bad a line the app logged was (upstream's `LogLevel`).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Steps.cs)

## Fields

<a id="E2E_AppLogLevel_Debug"></a>

### Debug


```csharp
Debug = 3
```


Reaches [Logs](/api/E2E/App/#E2E_App_Logs) only: the trace page leaves it out.

**Value:** [AppLogLevel](./)

<a id="E2E_AppLogLevel_Error"></a>

### Error


```csharp
Error = 2
```


**Value:** [AppLogLevel](./)

<a id="E2E_AppLogLevel_Info"></a>

### Info


```csharp
Info = 0
```


**Value:** [AppLogLevel](./)

<a id="E2E_AppLogLevel_Warning"></a>

### Warning


```csharp
Warning = 1
```


**Value:** [AppLogLevel](./)
