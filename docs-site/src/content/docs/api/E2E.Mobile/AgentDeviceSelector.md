---
title: "AgentDeviceSelector"
description: "agent-device selector support for the selector locator expression: screen.Locator(\"id=save role=button\") and the structural hint on every observed node. The..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceSelector"
  hidden: true
---

<a id="E2E_Mobile_AgentDeviceSelector"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class AgentDeviceSelector
```


agent-device selector support for the `selector` locator expression:
`screen.Locator("id=save role=button")` and the structural hint on every observed node. The
parsing and term rules are agent-device's own (`parseSelectorChain`,
`listSelectorChainMatches`); matching runs against the projected snapshot, one immediate pass,
every match returned, and strictness stays with the runner.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceSelector.cs)

## Methods

<a id="E2E_Mobile_AgentDeviceSelector_Compile_"></a>
<a id="E2E_Mobile_AgentDeviceSelector_Compile_System_String_E2E_Mobile_MobilePlatform_"></a>

### Compile(string, MobilePlatform)


```csharp
public static CompiledSelector Compile(string raw, MobilePlatform platform)
```


Compiles one selector string for a platform. Alternatives (agent-device's fallback chain) are tried
in order and the first that matches anything wins, with every node it matches returned in snapshot
order.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `raw` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |

**Returns:** [CompiledSelector](/api/E2E.Mobile/CompiledSelector/)
