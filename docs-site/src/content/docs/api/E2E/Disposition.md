---
title: "Disposition"
description: "What a pair does (upstream's disposition): run it, report it skipped, or report it as unselected."
editUrl: false
prev: false
next: false
sidebar:
  label: "Disposition"
  hidden: true
---

<a id="E2E_Disposition"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum Disposition
```


What a pair does (upstream's `disposition`): run it, report it skipped, or report it as unselected.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Collect/Select.cs)

## Fields

<a id="E2E_Disposition_Filtered"></a>

### Filtered


```csharp
Filtered = 2
```


The selection left it out.

**Value:** [Disposition](./)

<a id="E2E_Disposition_Run"></a>

### Run


```csharp
Run = 0
```


The test runs.

**Value:** [Disposition](./)

<a id="E2E_Disposition_Skip"></a>

### Skip


```csharp
Skip = 1
```


The test or the run skips it.

**Value:** [Disposition](./)
