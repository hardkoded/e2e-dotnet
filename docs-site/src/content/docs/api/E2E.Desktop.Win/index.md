---
title: "E2E.Desktop.Win"
description: "Public types in the `E2E.Desktop.Win` namespace."
editUrl: false
sidebar:
  label: "E2E.Desktop.Win"
---

[API reference](/api/)

Public types in the `E2E.Desktop.Win` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [WindowsDriver](/api/E2E.Desktop.Win/WindowsDriver/) | The Windows driver of the desktop engine: UI Automation, input, launch, and capture, called in process through P/Invoke and COM. Port of the Windows half of the e2e-desktop-napi crate (lib.rs and win), which upstream loads into Node through NAPI-RS. Every call that talks to another process runs on a thread of its own, in COM's multithreaded apartment, and answers an Envelope&lt;T&gt; ({ ok, data } or { ok, error }), never an exception, so the engine maps each failure onto its error contract. Constructing it on any other operating system throws PlatformNotSupportedException. |
