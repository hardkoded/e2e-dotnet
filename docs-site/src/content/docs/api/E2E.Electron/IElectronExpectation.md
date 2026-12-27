---
title: "IElectronExpectation"
description: "The window assertions of expect(screen) on an Electron target, read with Expect.Of<IElectronExpectation>(screen.Members<ElectronScreenMembers>()), each polle..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IElectronExpectation"
  hidden: true
---

<a id="E2E_Electron_IElectronExpectation"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public interface IElectronExpectation
```


The window assertions of `expect(screen)` on an Electron target, read with
`Expect.Of<IElectronExpectation>(screen.Members<ElectronScreenMembers>())`, each polled until the assertion timeout or `Timeout`
on that screen's window. Upstream's `ElectronExpectation` in `fixtures.ts`; the C# name takes the interface prefix.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_IElectronExpectation_Not_"></a>
<a id="E2E_Electron_IElectronExpectation_Not"></a>

### Not


```csharp
IElectronExpectation Not { get; }
```


The same matchers, negated.

**Value:** [IElectronExpectation](./)

## Methods

<a id="E2E_Electron_IElectronExpectation_ToHaveClassAsync_"></a>
<a id="E2E_Electron_IElectronExpectation_ToHaveClassAsync_E2E_Locator_E2E_TextMatch_E2E_Electron_ElectronExpectOptions_"></a>

### ToHaveClassAsync(Locator, TextMatch, ElectronExpectOptions?)


```csharp
Task ToHaveClassAsync(Locator target, TextMatch expected, ElectronExpectOptions? options = null)
```


The `class` attribute of the one node `target` matches: a string is the whole class list, a regular expression is tested against it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [Locator](/api/E2E/Locator/) |  |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [ElectronExpectOptions](/api/E2E.Electron/ElectronExpectOptions/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_IElectronExpectation_ToHaveTitleAsync_"></a>
<a id="E2E_Electron_IElectronExpectation_ToHaveTitleAsync_E2E_TextMatch_E2E_Electron_ElectronExpectOptions_"></a>

### ToHaveTitleAsync(TextMatch, ElectronExpectOptions?)


```csharp
Task ToHaveTitleAsync(TextMatch expected, ElectronExpectOptions? options = null)
```


The window's title, the document's or else the OS window's.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [ElectronExpectOptions](/api/E2E.Electron/ElectronExpectOptions/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_IElectronExpectation_ToHaveUrlAsync_"></a>
<a id="E2E_Electron_IElectronExpectation_ToHaveUrlAsync_E2E_TextMatch_E2E_Electron_ElectronUrlExpectOptions_"></a>

### ToHaveUrlAsync(TextMatch, ElectronUrlExpectOptions?)


```csharp
Task ToHaveUrlAsync(TextMatch expected, ElectronUrlExpectOptions? options = null)
```


The window's URL: a string is an absolute URL, compared as one; a regular expression is tested against it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [ElectronUrlExpectOptions](/api/E2E.Electron/ElectronUrlExpectOptions/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
