---
title: "MobileScreenMembers"
description: "What a mobile target adds to screen, read as screen.Members<MobileScreenMembers>(): the screen's viewport and an agent-device selector. Upstream's MobileScre..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileScreenMembers"
  hidden: true
---

<a id="E2E_Mobile_MobileScreenMembers"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileScreenMembers
```


What a mobile target adds to `screen`, read as `screen.Members<MobileScreenMembers>()`: the screen's viewport and an agent-device selector.
Upstream's `MobileScreenMembers` (`mobile/fixtures.ts`); the other members of upstream's `MobileScreen` are core `Screen` members here
(`NavigateAsync`, `BackAsync`, and
[Keyboard](/api/E2E/Screen/#E2E_Screen_Keyboard)).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileFixtures.cs)

## Methods

<a id="E2E_Mobile_MobileScreenMembers_Locator_"></a>
<a id="E2E_Mobile_MobileScreenMembers_Locator_System_String_"></a>

### Locator(string)


```csharp
public Locator Locator(string selector)
```


A locator from an agent-device selector (`"id=SW_VERSION_SPECIFIER"`, `"role=text label="26.2""`), for nodes the closed
`Screen` query vocabulary cannot name. Same polling and strictness as any locator. Upstream's `locator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Mobile_MobileScreenMembers_ViewportAsync_"></a>
<a id="E2E_Mobile_MobileScreenMembers_ViewportAsync"></a>

### ViewportAsync()


```csharp
public Task<ViewportSize> ViewportAsync()
```


Reads the screen size in the coordinate space of screen taps. Upstream's `viewport`.

**Returns:** [Task&lt;ViewportSize&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
