---
title: "E2E.Bidi"
description: "The WebDriver BiDi engine: Chromium and Firefox, driven with no automation library. Experimental."
editUrl: false
sidebar:
  label: "E2E.Bidi"
---

[API reference](/api/)

The WebDriver BiDi engine: Chromium and Firefox, driven with no automation library. Experimental.

## Classes

| Type | Summary |
| --- | --- |
| [BidiContext](/api/E2E.Bidi/BidiContext/) | context on a bidi target: the context's tabs, each a screen of its own, and what the browser does, flat on it: context.GotoAsync(), context.CookiesAsync(), context.Expect.ToHaveUrlAsync(). The tab calls are left out, since ScreensAsync, WaitForScreenAsync and NewScreenAsync replace them, and so is Locator: screen.Members&lt;BidiScreenMembers&gt;().Locator() queries one tab. Each call is a context.&lt;method&gt; step. Upstream's BidiContext (fixtures.ts). |
| [BidiEngine](/api/E2E.Bidi/BidiEngine/) | The experimental WebDriver BiDi engine for e2e: a browser driven through the W3C WebDriver BiDi protocol, built with the public DefineEngine(EngineSpec), validated by the same rules and graded by the same capabilities as any other engine. Firefox speaks BiDi itself; Chromium speaks it through the chromium-bidi mapper, which this package runs in a child process over the browser's DevTools endpoint. Core imports nothing from here, and this package imports nothing from another engine and no automation library. It adds browser members on context, a subset of the web engine's with the same names, and Locator and FrameLocator on each screen. Port of upstream's engine.ts (bidi() and BidiEngine) and engine-entry.ts. .NET-only holder name: C# has no free functions, and a method cannot take the name of its namespace. |
| [BidiExpectOptions](/api/E2E.Bidi/BidiExpectOptions/) | The options of an expect(context) matcher: how long it polls. Upstream's inline { timeout } option bag. |
| [BidiKeyboard](/api/E2E.Bidi/BidiKeyboard/) | Viewport-level keyboard for the shown tab, for whatever has focus. Upstream's keyboard object of BidiBrowser. |
| [BidiMetadata](/api/E2E.Bidi/BidiMetadata/) | What context.metadata reads on a bidi target. Upstream's BidiMetadata in packages/bidi/src/fixtures.ts. |
| [BidiMouse](/api/E2E.Bidi/BidiMouse/) | Pointer input for the shown tab, in viewport CSS pixels. Upstream's mouse object of BidiBrowser. |
| [BidiOptions](/api/E2E.Bidi/BidiOptions/) | What the BiDi engine is given: its options, checked once at config load. The app under test is the target's app (url); these options only say which browser the engine launches and how it reads pages. Port of upstream's BidiOptions in packages/bidi/src/options.ts. Every optional value is null when left out, which stands for upstream's undefined. |
| [BidiScreenMembers](/api/E2E.Bidi/BidiScreenMembers/) | What a bidi target adds to each screen: url, goto, and evaluate as context has them, on that screen's tab, and selector queries: locator and frameLocator. Upstream's BidiScreenMembers (fixtures.ts), built by screenMembers in page-members.ts. Upstream's harness copies these onto the core screen; C# objects take no members at run time, so a test reads them as screen.Members&lt;BidiScreenMembers&gt;(). |
| [BidiUrlExpectOptions](/api/E2E.Bidi/BidiUrlExpectOptions/) | The options of toHaveURL. Upstream's inline { ignoreCase, timeout } option bag. |
| [Dialog](/api/E2E.Bidi/Dialog/) | A native dialog as a test's handler sees it. Upstream's Dialog in dialogs.ts. |
| [DialogHandler](/api/E2E.Bidi/DialogHandler/) | What answers dialogs: always accept, always dismiss, or a function that decides. Upstream's DialogHandler. |

## Interfaces

| Type | Summary |
| --- | --- |
| [IBidiBrowserExpectation](/api/E2E.Bidi/IBidiBrowserExpectation/) | The expect(context) matchers. Upstream's BidiBrowserExpectation in fixtures.ts; the C# name takes the interface prefix. |
