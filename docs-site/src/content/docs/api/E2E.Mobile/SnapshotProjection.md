---
title: "SnapshotProjection"
description: "Projection of an agent-device accessibility snapshot onto the contract's SemanticNode tree. agent-device hands back a flat list with tree coordinates (index,..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SnapshotProjection"
  hidden: true
---

<a id="E2E_Mobile_SnapshotProjection"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class SnapshotProjection
```


Projection of an agent-device accessibility snapshot onto the contract's [SemanticNode](/api/E2E.Engine/SemanticNode/)
tree. agent-device hands back a flat list with tree coordinates (`index`, `parentIndex`,
`depth`) and platform element types; this class rebuilds the tree, maps the types onto the closed
role vocabulary `screen.GetByRole` and trace relocation speak, and mints the ids the surface owns.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/SnapshotProjection.cs)

## Fields

<a id="E2E_Mobile_SnapshotProjection_RootId"></a>

### RootId


```csharp
public const string RootId = "root"
```


The id of the root node every observation is reported under. It is the same across observations,
as the contract requires: the viewport swipe is addressed from an earlier observation.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_SnapshotProjection_IsWithin_"></a>
<a id="E2E_Mobile_SnapshotProjection_IsWithin_E2E_Mobile_ProjectedNode_E2E_Mobile_ProjectedNode_"></a>

### IsWithin(ProjectedNode, ProjectedNode)


```csharp
public static bool IsWithin(ProjectedNode entry, ProjectedNode ancestor)
```


True when `entry` is a strict descendant of `ancestor`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `entry` | [ProjectedNode](/api/E2E.Mobile/ProjectedNode/) |  |
| `ancestor` | [ProjectedNode](/api/E2E.Mobile/ProjectedNode/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_SnapshotProjection_KeyboardBand_"></a>
<a id="E2E_Mobile_SnapshotProjection_KeyboardBand_System_Collections_Generic_IReadOnlyList_E2E_Mobile_RawNode__System_String_System_Nullable_E2E_Mobile_Rect__System_Nullable_System_Boolean__System_Nullable_E2E_Mobile_ViewportSize__"></a>

### `KeyboardBand(IReadOnlyList<RawNode>, string?, Rect?, bool?, ViewportSize?)`


```csharp
public static Rect? KeyboardBand(IReadOnlyList<RawNode> nodes, string? kind, Rect? frame, bool? visible, ViewportSize? viewport)
```


The band the soft keyboard covers: the frame the capture's producer measured or derived, else the keyboard elements
in the tree (the keys and the suggestion strip above them), from the highest one's top edge to the bottom of the
screen, since the dock under the keys is the keyboard's too. agent-device's iOS simulator capture publishes no frame,
only the elements. A producer that saw no docked keyboard (`absent`, a rejected tree, a probe that says hidden)
leaves no band, whatever the tree holds. `kind`, `frame` and `visible`
are the capture's keyboard fact: its kind, its frame, and what a `visibility-only` probe says.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `nodes` | [IReadOnlyList&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `kind` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `frame` | `Rect?` |  |
| `visible` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `viewport` | `ViewportSize?` |  |

**Returns:** `Rect?`

<a id="E2E_Mobile_SnapshotProjection_KeyboardElementsTop_"></a>
<a id="E2E_Mobile_SnapshotProjection_KeyboardElementsTop_System_Collections_Generic_IReadOnlyList_E2E_Mobile_RawNode__E2E_Mobile_ViewportSize_"></a>

### `KeyboardElementsTop(IReadOnlyList<RawNode>, ViewportSize)`


```csharp
public static double? KeyboardElementsTop(IReadOnlyList<RawNode> nodes, ViewportSize viewport)
```


The top edge of the highest keyboard element drawn on `viewport`, the suggestion strip included, so a
drag that starts above it starts on neither the keys nor the strip; null when there is none.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `nodes` | [IReadOnlyList&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `viewport` | [ViewportSize](/api/E2E.Mobile/ViewportSize/) |  |

**Returns:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_SnapshotProjection_KeyboardOnScreen_"></a>
<a id="E2E_Mobile_SnapshotProjection_KeyboardOnScreen_System_Collections_Generic_IReadOnlyList_E2E_Mobile_RawNode__System_Nullable_E2E_Mobile_ViewportSize__"></a>

### `KeyboardOnScreen(IReadOnlyList<RawNode>, ViewportSize?)`


```csharp
public static bool KeyboardOnScreen(IReadOnlyList<RawNode> nodes, ViewportSize? viewport)
```


Whether the tree lists the soft keyboard drawn on screen: a keyboard or a key with a nonzero frame that overlaps the
screen. The suggestion strip alone is not one: with a hardware keyboard, XCTest lists the strip and no keys. A keyboard
left in the tree off screen after it was dismissed is not one either, and with no viewport and no window to bound the
screen nothing counts, since the tree's own extent would hold the keyboard it is asked about.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `nodes` | [IReadOnlyList&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `viewport` | `ViewportSize?` |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_SnapshotProjection_MayTakeText_"></a>
<a id="E2E_Mobile_SnapshotProjection_MayTakeText_E2E_Engine_SemanticNode_"></a>

### MayTakeText(SemanticNode)


```csharp
public static bool MayTakeText(SemanticNode node)
```


Whether a node may take typed text: a text input role, or an `other` (only iOS reports one, for an element it
did not classify) that holds a value or nothing but text. agent-device 0.21.33's simulator accessibility tree
reports a custom-drawn field (Compose Multiplatform, Flutter) that way: a filled one with its text as the value,
an empty one over the placeholder it draws. A childless, valueless `other`, such as a React Native
`Pressable`, and a container of controls stay refused.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `node` | [SemanticNode](/api/E2E.Engine/SemanticNode/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_SnapshotProjection_ProjectSnapshot_"></a>
<a id="E2E_Mobile_SnapshotProjection_ProjectSnapshot_System_Collections_Generic_IReadOnlyList_E2E_Mobile_RawNode__System_Func_System_String__System_Nullable_E2E_Mobile_ViewportSize__System_Nullable_System_Int64__System_Nullable_E2E_Mobile_Rect__"></a>

### `ProjectSnapshot(IReadOnlyList<RawNode>, Func<string>, ViewportSize?, long?, Rect?)`


```csharp
public static ProjectedSnapshot ProjectSnapshot(IReadOnlyList<RawNode> raw, Func<string> mintId, ViewportSize? publishedViewport = null, long? refsGeneration = null, Rect? keyboard = null)
```


Projects one snapshot. `mintId` is called once per node in document order, so the
surface's id space stays unique across observations. `publishedViewport` is the one
agent-device published with the snapshot; a producer that measured none leaves it to `ViewportOf`.
`refsGeneration` is the capture the refs were issued from.
Android's system bars are left out with their children, see `IsSystemBar`.
`keyboard` is the band the soft keyboard covers. A node the keyboard draws over is hidden, as one
scrolled off screen is: its centre is in the band and none of its children shows. Exempt are the keyboard's own
nodes (see `KeyboardSide`) and the focused node, the field the keyboard types into: the platform keeps
it above the keyboard, and on iOS its reported frame can lag behind where it moved to.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `raw` | [IReadOnlyList&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `mintId` | [Func&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `publishedViewport` | `ViewportSize?` |  |
| `refsGeneration` | [long?](https://learn.microsoft.com/dotnet/api/system.int64) |  |
| `keyboard` | `Rect?` |  |

**Returns:** [ProjectedSnapshot](/api/E2E.Mobile/ProjectedSnapshot/)

<a id="E2E_Mobile_SnapshotProjection_ScreenRoot_"></a>
<a id="E2E_Mobile_SnapshotProjection_ScreenRoot_System_Collections_Generic_IReadOnlyList_E2E_Engine_SemanticNode__E2E_Mobile_ViewportSize_"></a>

### `ScreenRoot(IReadOnlyList<SemanticNode>, ViewportSize)`


```csharp
public static SemanticNode ScreenRoot(IReadOnlyList<SemanticNode> roots, ViewportSize viewport)
```


The one root the contract wants over a device's several top-level elements. Its box is the
viewport; it carries no name of its own, the foreground app being reported as the snapshot's
location.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `roots` | [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `viewport` | [ViewportSize](/api/E2E.Mobile/ViewportSize/) |  |

**Returns:** [SemanticNode](/api/E2E.Engine/SemanticNode/)

<a id="E2E_Mobile_SnapshotProjection_ScreenTitle_"></a>
<a id="E2E_Mobile_SnapshotProjection_ScreenTitle_E2E_Mobile_ProjectedSnapshot_E2E_Mobile_MobilePlatform_"></a>

### ScreenTitle(ProjectedSnapshot, MobilePlatform)


```csharp
public static string? ScreenTitle(ProjectedSnapshot snapshot, MobilePlatform platform)
```


The visible screen's title. On iOS, the navigation bar's identifier when a text inside the bar shows
it: UIKit and SwiftUI put the title in both, while the bar's label is the back button on a pushed
screen and an untitled screen's identifier is a class name with no such text. On Android, the
toolbar's own label, else the first text inside it. A toolbar's resource id is never a title. An iOS tree read
through the accessibility service (IDB, as Revyl's simulators report it) has no navigation bar: there the title is
its first heading (`TitleHeading`), an element XCTest never reports. The snapshot's viewport is the
screen its frames are measured against; a caller passes none when the frames are not screen positions, and then no
heading is read. Null when the screen has no title, which is the honest answer for a launch screen, a full-screen
sheet, or Android's Settings home.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `snapshot` | [ProjectedSnapshot](/api/E2E.Mobile/ProjectedSnapshot/) |  |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SnapshotProjection_ScreenTitle_E2E_Mobile_ProjectedSnapshot_E2E_Mobile_MobilePlatform_System_Nullable_E2E_Mobile_ViewportSize__"></a>

### ScreenTitle(ProjectedSnapshot, MobilePlatform, ViewportSize?)


```csharp
public static string? ScreenTitle(ProjectedSnapshot snapshot, MobilePlatform platform, ViewportSize? viewport)
```


`ScreenTitle` with the screen its frames are measured against named by the caller, null where they are not screen positions (upstream's `{ ...projected, viewport }`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `snapshot` | [ProjectedSnapshot](/api/E2E.Mobile/ProjectedSnapshot/) |  |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |
| `viewport` | `ViewportSize?` |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SnapshotProjection_ScrollBoxAt_"></a>
<a id="E2E_Mobile_SnapshotProjection_ScrollBoxAt_System_Collections_Generic_IReadOnlyList_E2E_Mobile_ProjectedNode__E2E_Engine_Point_E2E_Engine_ScrollDirection_"></a>

### `ScrollBoxAt(IReadOnlyList<ProjectedNode>, Point, ScrollDirection)`


```csharp
public static ScrollBox? ScrollBoxAt(IReadOnlyList<ProjectedNode> index, Point point, ScrollDirection direction)
```


Returns the smallest scroll container containing `point` that can scroll in `direction`.
Upstream's `scrollBoxAt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [IReadOnlyList&lt;ProjectedNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `point` | [Point](/api/E2E.Engine/Point/) |  |
| `direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |

**Returns:** `ScrollBox?`

<a id="E2E_Mobile_SnapshotProjection_ScrollBoxOf_"></a>
<a id="E2E_Mobile_SnapshotProjection_ScrollBoxOf_E2E_Mobile_ProjectedNode_"></a>

### ScrollBoxOf(ProjectedNode?)


```csharp
public static ScrollBox? ScrollBoxOf(ProjectedNode? entry)
```


Returns the nearest vertical scroll container at or above `entry`, or null if none exists. Upstream's
`scrollBoxOf`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `entry` | [ProjectedNode](/api/E2E.Mobile/ProjectedNode/) |  |

**Returns:** `ScrollBox?`

<a id="E2E_Mobile_SnapshotProjection_ViewportOf_"></a>
<a id="E2E_Mobile_SnapshotProjection_ViewportOf_System_Collections_Generic_IReadOnlyList_E2E_Mobile_RawNode__"></a>

### `ViewportOf(IReadOnlyList<RawNode>)`


```csharp
public static ViewportSize? ViewportOf(IReadOnlyList<RawNode> raw)
```


The screen's logical size, read off the application or window node when the platform emits one,
else the extent of every rect; null for a snapshot with no geometry at all.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `raw` | [IReadOnlyList&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

**Returns:** `ViewportSize?`

<a id="E2E_Mobile_SnapshotProjection_WithEmptyState_"></a>
<a id="E2E_Mobile_SnapshotProjection_WithEmptyState_E2E_Engine_SemanticNode_"></a>

### WithEmptyState(SemanticNode)


```csharp
public static SemanticNode WithEmptyState(SemanticNode node)
```


The node a locate hands the harness, with the `empty` state `ToBeEmpty` reads: empty when it holds no content
(`HoldsContent(SemanticNode)`). A secure field gets no state, as it withholds its value. Observations leave the state out: it is
no use to the model. Maps to `withEmptyState` in `packages/mobile/src/nodes.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `node` | [SemanticNode](/api/E2E.Engine/SemanticNode/) |  |

**Returns:** [SemanticNode](/api/E2E.Engine/SemanticNode/)
