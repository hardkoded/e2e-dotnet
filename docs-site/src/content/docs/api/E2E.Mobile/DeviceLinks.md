---
title: "DeviceLinks"
description: "The links a device opens: the link navigate (app.open(path), the agent's navigate verb) opens under app.linkBase, the scheme rule device.OpenLinkAsync applie..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceLinks"
  hidden: true
---

<a id="E2E_Mobile_DeviceLinks"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class DeviceLinks
```


The links a device opens: the link `navigate` (`app.open(path)`, the agent's `navigate` verb) opens under
`app.linkBase`, the scheme rule `device.OpenLinkAsync` applies, the label a link enters the report under, and the guard that
keeps a link out of `device.OpenAppAsync`. Upstream's `links.ts`.

&lt;p&gt;
The runner's own rule first demands an app URL, which a device engine never declares, and admits
http(s) alone, where a device link is any app's custom scheme. So the check here is a list of refused
schemes: the ones that read local content or inline a document, and the browser wrappers
(`view-source:file:...`, `blob:`, `filesystem:`) that carry one inside.
&lt;/p&gt;

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceLinks.cs)

## Methods

<a id="E2E_Mobile_DeviceLinks_AppLabel_"></a>
<a id="E2E_Mobile_DeviceLinks_AppLabel_System_String_"></a>

### AppLabel(string)


```csharp
public static string AppLabel(string app)
```


The label of an `openApp` step: the app id as it is. [AssertAppId(string)](#E2E_Mobile_DeviceLinks_AssertAppId_System_String_) refuses a link,
but the step is labeled before it runs, so a string shaped like a link gets the placeholder instead
of whatever userinfo it carries.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceLinks_AssertAppId_"></a>
<a id="E2E_Mobile_DeviceLinks_AssertAppId_System_String_"></a>

### AssertAppId(string)


```csharp
public static void AssertAppId(string app)
```


Refuses a link handed to `openApp`, which opens an app by bundle id, package, or display name.
agent-device opens any `scheme:rest` string as a URL, so the check runs before the device sees
it: a link with a forbidden scheme is `POLICY_DENIED` as it is for `openLink`, any other
link is `INVALID_ARGUMENT` pointing at `openLink`. The message never echoes the link,
whose query may carry a magic-link token.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Mobile_DeviceLinks_IsLink_"></a>
<a id="E2E_Mobile_DeviceLinks_IsLink_System_String_"></a>

### IsLink(string)


```csharp
public static bool IsLink(string value)
```


Whether agent-device would open this string as a URL rather than resolve it as an app.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceLinks_JoinLink_"></a>
<a id="E2E_Mobile_DeviceLinks_JoinLink_System_String_System_String_"></a>

### JoinLink(string, string)


```csharp
public static string JoinLink(string linkBase, string link)
```


The link a path opens under a link base: an absolute link as given, else the path joined to the base with one slash, none after a
bare scheme (`shopapp://` and `/orders/42` join to `shopapp://orders/42`). Upstream's `joinLink`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `linkBase` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `link` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceLinks_LinkLabel_"></a>
<a id="E2E_Mobile_DeviceLinks_LinkLabel_System_String_"></a>

### LinkLabel(string)


```csharp
public static string LinkLabel(string input)
```


The link as the report shows it: read as a URL parser reads it, then without its userinfo, query, or
fragment, any of which may carry a credential (a magic link's one-time token, a `user:password@`
login). A step label is kept for as long as the report is. A string that does not parse is never
echoed, as [LinkTarget(string)](#E2E_Mobile_DeviceLinks_LinkTarget_System_String_) never echoes it, and the label is a placeholder.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceLinks_LinkTarget_"></a>
<a id="E2E_Mobile_DeviceLinks_LinkTarget_System_String_"></a>

### LinkTarget(string)


```csharp
public static Uri LinkTarget(string input)
```


Parses a link a test asked to open. A string that is not an absolute URL is
`INVALID_ARGUMENT`; a `file:`, `data:`, `javascript:`, `view-source:`,
`blob:`, or `filesystem:` link is `POLICY_DENIED`, as it is for `app.open` on the
web. The message never echoes the input: a malformed link can carry a magic-link token in its query,
path, or userinfo, and nothing about a string that failed to parse says which part is safe to repeat.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Uri](https://learn.microsoft.com/dotnet/api/system.uri)

<a id="E2E_Mobile_DeviceLinks_NavigationLink_"></a>
<a id="E2E_Mobile_DeviceLinks_NavigationLink_System_String_System_String_"></a>

### NavigationLink(string, string?)


```csharp
public static Uri NavigationLink(string input, string? linkBase)
```


The link `navigate` opens for `input`, as `app.open(path)` or the agent wrote it. With a link base, a path
joins it, and a link may take http(s) or the base's own scheme; without one, a path is `APP_URL_REQUIRED` and a link may take
http(s) alone. A link with credentials is refused: they would reach the report and the cache. The agent names the link and a screen
can tell it to, so any other scheme (`tel:`, `sms:`, another app's) would let app content dial, text, or run something on
the device; a test opens one with `device.OpenLinkAsync`. Upstream's `navigationLink`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `linkBase` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Uri](https://learn.microsoft.com/dotnet/api/system.uri)

<a id="E2E_Mobile_DeviceLinks_ScreenLink_"></a>
<a id="E2E_Mobile_DeviceLinks_ScreenLink_System_String_System_String_"></a>

### ScreenLink(string, string?)


```csharp
public static Uri ScreenLink(string input, string? linkBase)
```


The link `Screen.NavigateAsync` opens for `input`: a link of any scheme but a refused one, as [LinkTarget(string)](#E2E_Mobile_DeviceLinks_LinkTarget_System_String_)
parses it, or a path joined to `app.linkBase` (`APP_URL_REQUIRED` without one). Upstream's `screenLink`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `linkBase` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Uri](https://learn.microsoft.com/dotnet/api/system.uri)
