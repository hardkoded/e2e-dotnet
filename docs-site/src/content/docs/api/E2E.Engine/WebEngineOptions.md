---
title: "WebEngineOptions"
description: "Options of the browser engine: how it drives the app."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebEngineOptions"
  hidden: true
---

<a id="E2E_Engine_WebEngineOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebEngineOptions
```


Options of the browser engine: how it drives the app.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebEngine.cs)

## Properties

<a id="E2E_Engine_WebEngineOptions_Browser_"></a>
<a id="E2E_Engine_WebEngineOptions_Browser"></a>

### Browser


```csharp
public IBrowserProvider? Browser { get; init; }
```


Leases hosted browsers from a provider instead of launching one: the engine attaches over CDP the way
[Connect](#E2E_Engine_WebEngineOptions_Connect) does, and adds the lifecycle [Connect](#E2E_Engine_WebEngineOptions_Connect) lacks. It asks the provider for a browser
when one is needed and gives it back when its scope ends, on every exit path. A provider implies Chromium and
cannot be combined with [Connect](#E2E_Engine_WebEngineOptions_Connect). With [Attempt](/api/E2E.Engine/BrowserProviderScope/#E2E_Engine_BrowserProviderScope_Attempt) scope the attempt
rides a persistent context, with the limits of [ReconnectEndpoint](/api/E2E.Engine/WebConnectOptions/#E2E_Engine_WebConnectOptions_ReconnectEndpoint).

**Value:** [IBrowserProvider](/api/E2E.Engine/IBrowserProvider/)

<a id="E2E_Engine_WebEngineOptions_BrowserName_"></a>
<a id="E2E_Engine_WebEngineOptions_BrowserName"></a>

### BrowserName


```csharp
public BrowserName BrowserName { get; init; }
```


The browser the engine launches: Chromium (the default), Firefox, or WebKit. .NET-only split of upstream's
`browser` option, which is a name or a provider: the name is here and the provider is [Browser](#E2E_Engine_WebEngineOptions_Browser).
[Connect](#E2E_Engine_WebEngineOptions_Connect) and a provider attach over CDP, so they need Chromium. A value the enum does not define is `INVALID_CONFIG`.

**Value:** [BrowserName](/api/E2E.Engine/BrowserName/)

<a id="E2E_Engine_WebEngineOptions_ChromiumSandbox_"></a>
<a id="E2E_Engine_WebEngineOptions_ChromiumSandbox"></a>

### ChromiumSandbox


```csharp
public bool? ChromiumSandbox { get; init; }
```


Whether a locally launched Chromium runs with its OS sandbox on; default true on macOS and Windows,
false on Linux. A browser reached through [Connect](#E2E_Engine_WebEngineOptions_Connect) or [Browser](#E2E_Engine_WebEngineOptions_Browser) is launched by its host,
and Firefox and WebKit have no such option, so none of them read it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebEngineOptions_ColorScheme_"></a>
<a id="E2E_Engine_WebEngineOptions_ColorScheme"></a>

### ColorScheme


```csharp
public WebColorScheme? ColorScheme { get; init; }
```


The `prefers-color-scheme` every page reports from its first paint, to its `@media` rules and
to `matchMedia`, as Playwright's own `colorScheme` context option sets it. Defaults to the
browser's own. `Browser.EmulateMediaAsync` changes it for the rest of one attempt.

**Value:** `WebColorScheme?`

<a id="E2E_Engine_WebEngineOptions_Connect_"></a>
<a id="E2E_Engine_WebEngineOptions_Connect"></a>

### Connect


```csharp
public WebConnectOptions? Connect { get; init; }
```


Attach to a remote Chromium over CDP instead of launching a local one. The engine cannot set the window scale of a Chromium it
connects to, so a window at another scale than [DeviceScaleFactor](#E2E_Engine_WebEngineOptions_DeviceScaleFactor) (default 1) can make actions inside nested
cross-site iframes miss their target. Start that Chromium with `--force-device-scale-factor` set to the same value.

**Value:** [WebConnectOptions](/api/E2E.Engine/WebConnectOptions/)

<a id="E2E_Engine_WebEngineOptions_CredentialOrigins_"></a>
<a id="E2E_Engine_WebEngineOptions_CredentialOrigins"></a>

### CredentialOrigins


```csharp
public IReadOnlyList<string>? CredentialOrigins { get; init; }
```


More origins that receive [Headers](#E2E_Engine_WebEngineOptions_Headers) and the app's `basicAuth` (see [BasicAuth](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_BasicAuth)),
beyond the app's own: an API host or a redirect target behind the same gate. Exact origins, such as
`https://api.example.com`; requires [Headers](#E2E_Engine_WebEngineOptions_Headers), or `basicAuth` on the target's `app`.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_WebEngineOptions_DedicatedProcess_"></a>
<a id="E2E_Engine_WebEngineOptions_DedicatedProcess"></a>

### DedicatedProcess


```csharp
public bool DedicatedProcess { get; init; }
```


Whether every client launches a browser of its own instead of sharing the worker's, closed with its client; default
false. A client can ask for the opposite for itself with [DedicatedProcess](/api/E2E.Engine/WebLaunchOptions/#E2E_Engine_WebLaunchOptions_DedicatedProcess). Needs a browser the
engine launches: [Connect](#E2E_Engine_WebEngineOptions_Connect) and [Browser](#E2E_Engine_WebEngineOptions_Browser) refuse it (`INVALID_CONFIG`). Upstream's `dedicatedProcess`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebEngineOptions_DeviceScaleFactor_"></a>
<a id="E2E_Engine_WebEngineOptions_DeviceScaleFactor"></a>

### DeviceScaleFactor


```csharp
public double? DeviceScaleFactor { get; init; }
```


How many device pixels draw one CSS pixel, such as `2` for a Retina display; default `1`. `screen.screenshot()`
is then that many times the viewport on each side, while an observation's pixels stay in CSS pixels. The factor outlives a
state reset and a session restore. Must be a number above 0 and needs a [Viewport](#E2E_Engine_WebEngineOptions_Viewport) size: `Viewport = null` leaves
the window at its own scale. A persistent context
(`Connect.ReconnectEndpoint`, or a provider with `Scope = Attempt`) refuses it. A headed Chromium window the engine
launches for a set viewport opens at this factor, so the default `1` looks less sharp on a high-density display such as
Retina; `2` makes it sharp and doubles each side of saved screenshots.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_WebEngineOptions_Headers_"></a>
<a id="E2E_Engine_WebEngineOptions_Headers"></a>

### Headers


```csharp
public IReadOnlyDictionary<string, string>? Headers { get; init; }
```


Headers added to every request the browser sends to the app's origin (the
scheme, host, and port of the session's base URL) or one in
[CredentialOrigins](#E2E_Engine_WebEngineOptions_CredentialOrigins). A request to any other origin (another port
on the same host, a sibling subdomain, a CDN) goes without them. Each redirect is
checked again, so a redirect from the app to an identity provider does not carry
them there; add a redirect target that needs them to [CredentialOrigins](#E2E_Engine_WebEngineOptions_CredentialOrigins).
The check is enforced on Chromium; Firefox and WebKit cannot enforce it.
Names are case-insensitive and replace a header the page already sends under the same name.
Routing every request turns the browser's HTTP cache off.
A header the browser sets itself, such as Cookie, Referer, Origin, Host, Proxy-*, or Sec-*, is rejected
(`INVALID_CONFIG`); Sec-GPC and Accept-Encoding are allowed.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_WebEngineOptions_Headless_"></a>
<a id="E2E_Engine_WebEngineOptions_Headless"></a>

### Headless


```csharp
public bool? Headless { get; init; }
```


Runs Chromium without a window. When unset, `E2E_HEADLESS=0` or `false` shows the window; headless otherwise.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebEngineOptions_InitScripts_"></a>
<a id="E2E_Engine_WebEngineOptions_InitScripts"></a>

### InitScripts


```csharp
public IReadOnlyList<WebInitScript>? InitScripts { get; init; }
```


Scripts every document runs before the page's own, in every tab and frame, in order.

**Value:** [IReadOnlyList&lt;WebInitScript&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_WebEngineOptions_Locale_"></a>
<a id="E2E_Engine_WebEngineOptions_Locale"></a>

### Locale


```csharp
public string? Locale { get; init; }
```


The locale every attempt's context runs in, a BCP 47 tag such as `de-DE`:
what `navigator.language`, `Intl` formatting, and the `Accept-Language`
header report. Defaults to the browser's own. An `accept-language` entry in
[Headers](#E2E_Engine_WebEngineOptions_Headers) beside it is `INVALID_CONFIG`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebEngineOptions_ReducedMotion_"></a>
<a id="E2E_Engine_WebEngineOptions_ReducedMotion"></a>

### ReducedMotion


```csharp
public WebReducedMotion? ReducedMotion { get; init; }
```


The `prefers-reduced-motion` every page reports from its first paint, as Playwright's own
`reducedMotion` context option sets it: [Reduce](/api/E2E.Engine/WebReducedMotion/#E2E_Engine_WebReducedMotion_Reduce) lets an app's own rule
turn its animations off, so none races an assertion. Defaults to the browser's own.
`Browser.EmulateMediaAsync` changes it for the rest of one attempt.

**Value:** `WebReducedMotion?`

<a id="E2E_Engine_WebEngineOptions_Screencast_"></a>
<a id="E2E_Engine_WebEngineOptions_Screencast"></a>

### Screencast


```csharp
public WebScreencastOptions? Screencast { get; init; }
```


How the engine's own screencast records an attempt that records video, when the browser provider does not record
it. Which attempts record is the config's `video`.

**Value:** [WebScreencastOptions](/api/E2E.Engine/WebScreencastOptions/)

<a id="E2E_Engine_WebEngineOptions_TestIdAttribute_"></a>
<a id="E2E_Engine_WebEngineOptions_TestIdAttribute"></a>

### TestIdAttribute


```csharp
public string TestIdAttribute { get; init; }
```


The attribute that carries an element's test id: what `GetByTestId` resolves and [TestId](/api/E2E.Engine/SemanticNode/#E2E_Engine_SemanticNode_TestId) reports.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebEngineOptions_TimezoneId_"></a>
<a id="E2E_Engine_WebEngineOptions_TimezoneId"></a>

### TimezoneId


```csharp
public string? TimezoneId { get; init; }
```


The IANA time zone every attempt's context runs in, such as `Europe/Berlin`:
what `Date` and `Intl` resolve local time against. Defaults to the machine's.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebEngineOptions_Touchscreen_"></a>
<a id="E2E_Engine_WebEngineOptions_Touchscreen"></a>

### Touchscreen


```csharp
public bool? Touchscreen { get; init; }
```


Emulates a touchscreen in every attempt's context. Defaults to false.

&lt;p&gt;
Touch operations (`tap()`, `doubleTap()`, `check()`, `uncheck()`, `longPress()`, `dragTo()`, `swipe()`,
`screen.tapAt()`, `screen.doubleTapAt()`, `screen.swipe()`, and file-chooser taps) dispatch touch input. `click()`,
`dblclick()`, `hover()`, `secondaryTap()`, and `screen.mouse` stay mouse input.
&lt;/p&gt;
&lt;p&gt;
Chromium only: on Firefox or WebKit the config fails to load with `UNSUPPORTED_CAPABILITY`. true throws
`INVALID_CONFIG` on a persistent context ([ReconnectEndpoint](/api/E2E.Engine/WebConnectOptions/#E2E_Engine_WebConnectOptions_ReconnectEndpoint), or a provider with
[Attempt](/api/E2E.Engine/BrowserProviderScope/#E2E_Engine_BrowserProviderScope_Attempt)). Upstream's `touchscreen`.
&lt;/p&gt;

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebEngineOptions_UserAgent_"></a>
<a id="E2E_Engine_WebEngineOptions_UserAgent"></a>

### UserAgent


```csharp
public string? UserAgent { get; init; }
```


The `User-Agent` the browser sends and `navigator.userAgent` reports. Defaults to the browser's own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebEngineOptions_Viewport_"></a>
<a id="E2E_Engine_WebEngineOptions_Viewport"></a>

### Viewport


```csharp
public WebViewport? Viewport { get; init; }
```


Initial viewport of every attempt's page; default 1280 by 720. null
emulates no size: the page fills the browser window, whatever size it has. A side below 1 is `INVALID_CONFIG`.
On a high-density display, giving a headed null-viewport Chromium window a size later, through
`SetViewportAsync` or a shared browser's [Viewport](/api/E2E.Engine/WebLaunchOptions/#E2E_Engine_WebLaunchOptions_Viewport),
can make actions inside nested cross-site iframes miss their target. Set the size here instead, or launch the client with
[DedicatedProcess](/api/E2E.Engine/WebLaunchOptions/#E2E_Engine_WebLaunchOptions_DedicatedProcess) and a size.

**Value:** [WebViewport](/api/E2E.Engine/WebViewport/)

<a id="E2E_Engine_WebEngineOptions_WebMcp_"></a>
<a id="E2E_Engine_WebEngineOptions_WebMcp"></a>

### WebMcp


```csharp
public bool WebMcp { get; init; }
```


Launches the browser with WebMCP, the experimental browser API a page registers tools through (`--enable-features=WebMCP` on
Chromium, two `dom.modelcontext` preferences on Firefox), so [WebMcp](#E2E_Engine_WebEngineOptions_WebMcp) can list and call them. Off by default:
the API is experimental, and a page that finds it may behave differently. A launch setting, so it is refused with
[Connect](#E2E_Engine_WebEngineOptions_Connect) or a [Browser](#E2E_Engine_WebEngineOptions_Browser) provider, which start the browser elsewhere (start it with
`--enable-features=WebMCP` instead), and on WebKit, which has no WebMCP.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
