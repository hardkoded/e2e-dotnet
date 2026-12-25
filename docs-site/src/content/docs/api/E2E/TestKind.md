---
title: "TestKind"
description: "Whether a collected test is an ordinary test or a setup test that saves a session (upstream's kind: 'test' | 'setup', collect/collect.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "TestKind"
  hidden: true
---

<a id="E2E_TestKind"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum TestKind
```


Whether a collected test is an ordinary test or a setup test that saves a session (upstream's `kind: 'test' | 'setup'`, `collect/collect.ts`).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Collect/Collect.cs)

## Fields

<a id="E2E_TestKind_Setup"></a>

### Setup


```csharp
Setup = 1
```


A test that saves a session for others.

**Value:** [TestKind](./)

<a id="E2E_TestKind_Test"></a>

### Test


```csharp
Test = 0
```


An ordinary test.

**Value:** [TestKind](./)
