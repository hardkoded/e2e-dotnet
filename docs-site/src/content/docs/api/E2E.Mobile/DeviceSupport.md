---
title: "DeviceSupport"
description: "Shared helpers for the device engine: error constructors, filenames, PNG headers, gestures, the screen location and size."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceSupport"
  hidden: true
---

<a id="E2E_Mobile_DeviceSupport"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class DeviceSupport
```


Shared helpers for the device engine: error constructors, filenames, PNG headers, gestures, the screen location and size.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Methods

<a id="E2E_Mobile_DeviceSupport_Cancelled_"></a>
<a id="E2E_Mobile_DeviceSupport_Cancelled_System_String_"></a>

### Cancelled(string)


```csharp
public static EngineException Cancelled(string text)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineException](/api/E2E/EngineException/)

<a id="E2E_Mobile_DeviceSupport_CentringDrags_"></a>
<a id="E2E_Mobile_DeviceSupport_CentringDrags_E2E_Mobile_Rect_E2E_Mobile_ScrollBox_E2E_Mobile_BoxUnit_"></a>

### CentringDrags(Rect, ScrollBox, BoxUnit)


```csharp
public static IReadOnlyList<Drag> CentringDrags(Rect rect, ScrollBox container, BoxUnit unit)
```


Returns vertical drags to move `rect` toward the middle of `container`, or an empty list when the
node should stay put:

&lt;ul&gt;&lt;li&gt;A node already inside its container within 1 pixel stays put. A pull-to-refresh list treats a drag on its first row as a refresh,
and row bounds can sit a fraction of a pixel past the top edge. A row flush with an edge that has hidden content past it still counts
as clipped because agent-device clips row bounds to the screen.&lt;/li&gt;&lt;li&gt;A node taller than its container moves only far enough to fill it, aligning whichever edge is closer.&lt;/li&gt;&lt;/ul&gt;

Drags are vertical only because rows in vertical lists are often off-center horizontally, and a sideways drag can trigger a row swipe
action. Moves shorter than the unit's touch slop are skipped, and no move exceeds the container's height. Upstream's
`centringDrags`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `rect` | [Rect](/api/E2E.Mobile/Rect/) |  |
| `container` | [ScrollBox](/api/E2E.Mobile/ScrollBox/) |  |
| `unit` | [BoxUnit](/api/E2E.Mobile/BoxUnit/) |  |

**Returns:** [IReadOnlyList&lt;Drag&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DeviceSupport_Contains_"></a>
<a id="E2E_Mobile_DeviceSupport_Contains_E2E_Mobile_Rect_E2E_Engine_Point_"></a>

### Contains(Rect, Point)


```csharp
public static bool Contains(Rect rect, Point point)
```


Whether a point lies inside a rect, edges included. Upstream's `contains`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `rect` | [Rect](/api/E2E.Mobile/Rect/) |  |
| `point` | [Point](/api/E2E.Engine/Point/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceSupport_DragWithin_"></a>
<a id="E2E_Mobile_DeviceSupport_DragWithin_E2E_Mobile_Rect_E2E_Engine_ScrollDirection_System_Double_"></a>

### DragWithin(Rect, ScrollDirection, double)


```csharp
public static Drag DragWithin(Rect box, ScrollDirection direction, double distance)
```


Builds one drag that scrolls `box` in `direction` by `distance`, matching
Appium's WebDriverAgent. Scrolling down reveals content below, so the finger moves up. The drag starts a quarter in from that edge,
centred on the cross axis, to stay clear of footers and tab bars. Upstream's `dragWithin`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `box` | [Rect](/api/E2E.Mobile/Rect/) |  |
| `direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `distance` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Drag](/api/E2E.Mobile/Drag/)

<a id="E2E_Mobile_DeviceSupport_InvalidState_"></a>
<a id="E2E_Mobile_DeviceSupport_InvalidState_System_String_"></a>

### InvalidState(string)


```csharp
public static EngineException InvalidState(string text)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineException](/api/E2E/EngineException/)

<a id="E2E_Mobile_DeviceSupport_LogicalScreenSize_"></a>
<a id="E2E_Mobile_DeviceSupport_LogicalScreenSize_E2E_Mobile_RawScreenshotResult_"></a>

### LogicalScreenSize(RawScreenshotResult)


```csharp
public static ViewportSize? LogicalScreenSize(RawScreenshotResult result)
```


The device's logical screen size as its screenshot reports it, in points: the logical dimensions
when given, else the pixel dimensions over the density. Null when the response carries neither.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `result` | [RawScreenshotResult](/api/E2E.Mobile/RawScreenshotResult/) |  |

**Returns:** `ViewportSize?`

<a id="E2E_Mobile_DeviceSupport_NotActionable_"></a>
<a id="E2E_Mobile_DeviceSupport_NotActionable_System_String_"></a>

### NotActionable(string)


```csharp
public static EngineException NotActionable(string text)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineException](/api/E2E/EngineException/)

<a id="E2E_Mobile_DeviceSupport_ReadPngSize_"></a>
<a id="E2E_Mobile_DeviceSupport_ReadPngSize_System_ReadOnlySpan_System_Byte__"></a>

### `ReadPngSize(ReadOnlySpan<byte>)`


```csharp
public static (int Width, int Height)? ReadPngSize(ReadOnlySpan<byte> data)
```


Reads the dimensions out of a PNG's IHDR chunk; null for anything else.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `data` | [ReadOnlySpan&lt;byte&gt;](https://learn.microsoft.com/dotnet/api/system.readonlyspan-1) |  |

**Returns:** [(int Width, int Height)?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_DeviceSupport_SanitizeFilename_"></a>
<a id="E2E_Mobile_DeviceSupport_SanitizeFilename_System_String_"></a>

### SanitizeFilename(string)


```csharp
public static string SanitizeFilename(string name)
```


Constrains a caller-supplied artifact label to a safe filename.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSupport_ScreenLocation_"></a>
<a id="E2E_Mobile_DeviceSupport_ScreenLocation_System_String_System_String_"></a>

### ScreenLocation(string?, string?)


```csharp
public static string? ScreenLocation(string? app, string? title)
```


The location a device surface reports in a snapshot: the foreground app and the screen shown,
`<app> / <screen title>`. A simulator has no address bar, so this is an opaque
address the harness shows to the model and the report and anchors trace replay on; it changes
exactly when the app or its screen changes. It is deliberately not a URL: no scheme, no colon,
so the harness never mistakes it for one and applies an origin policy to it. Null when neither
the app nor a title is known.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `title` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSupport_SwipeDrags_"></a>
<a id="E2E_Mobile_DeviceSupport_SwipeDrags_E2E_Mobile_Rect_E2E_Engine_ScrollDirection_System_Double_"></a>

### SwipeDrags(Rect, ScrollDirection, double)


```csharp
public static IReadOnlyList<Drag> SwipeDrags(Rect box, ScrollDirection direction, double distance)
```


Splits a scroll of `distance` of `box` in `direction` into equal drags, each
covering at most 0.65 of the box. Upstream's `swipeDrags`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `box` | [Rect](/api/E2E.Mobile/Rect/) |  |
| `direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `distance` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [IReadOnlyList&lt;Drag&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DeviceSupport_Unsupported_"></a>
<a id="E2E_Mobile_DeviceSupport_Unsupported_System_String_"></a>

### Unsupported(string)


```csharp
public static EngineException Unsupported(string text)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineException](/api/E2E/EngineException/)
