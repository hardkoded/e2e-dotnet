// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>How much a CSS transform stretches an iframe along each axis: its drawn size over its laid-out size (upstream's <c>FrameScale</c>, <c>web/src/frame-transform.ts</c>).</summary>
internal sealed class FrameScale
{
    public double X { get; set; } = 1;

    public double Y { get; set; } = 1;
}

/// <summary>A box of an iframe element, in CSS pixels (upstream's <c>Rect</c> in <c>web/src/frame-transform.ts</c>).</summary>
internal sealed class FrameRect
{
    public double X { get; set; }

    public double Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }
}

/// <summary>
/// What <see cref="FrameTransform.ReadFrame"/> reads of an iframe element, in the document around it: its laid-out size, the box it is
/// drawn in (null when it has none), where its document's viewport sits inside that box, and the scale a CSS transform gives it, null
/// when the transform is more than a move and a positive scale (upstream's <c>FrameRead</c>).
/// </summary>
internal sealed class FrameRead
{
    public double Width { get; set; }

    public double Height { get; set; }

    public FrameRect? Box { get; set; }

    public FrameRect Inset { get; set; } = new();

    public FrameScale? Scale { get; set; }
}

/// <summary>
/// Reads an iframe CSS transform draws. A frame moved or scaled by a plain transform keeps its document axis-aligned, so a point of the
/// document maps to the page by a scale and a shift; any other transform (a mirror, a turn, a perspective, a motion path) has no such
/// map, and the frame reads no scale. Upstream's <c>web/src/frame-transform.ts</c>.
/// </summary>
internal static class FrameTransform
{
    /// <summary>
    /// Runs on an iframe element in its parent document. Upstream's <c>readFrame</c>: walks the element and everything that draws it
    /// (the slot, shadow host or parent) and reads a scale only when every transform on the way is plain.
    /// </summary>
    public const string ReadFrame = """
        (frame) => {
          const components = (value) => {
            const found = [];
            let current = '';
            let depth = 0;
            for (const char of value) {
              if (char === '(') depth += 1;
              else if (char === ')') depth -= 1;
              if (char === ' ' && depth === 0) {
                found.push(current);
                current = '';
              } else {
                current += char;
              }
            }
            return [...found, current];
          };
          const plain = (style) => {
            const matrix = /^matrix\((.*)\)$/.exec(style.transform)?.[1]?.split(',').map(Number);
            const [a = 0, b = Number.NaN, c = Number.NaN, d = 0] = matrix ?? [];
            const scales = style.scale === 'none' ? [] : components(style.scale).map(Number);
            return (
              (style.transform === 'none' || (matrix !== undefined && a > 0 && d > 0 && Math.abs(b) < 1e-6 * a && Math.abs(c) < 1e-6 * d)) &&
              (style.rotate === 'none' || Number.parseFloat(components(style.rotate).at(-1) ?? '') === 0) &&
              scales.length <= 2 &&
              scales.every((each) => each > 0) &&
              (style.translate === 'none' || components(style.translate).length <= 2) &&
              ['', 'none'].includes(style.getPropertyValue('offset-path'))
            );
          };
          const recorded = Reflect.get(globalThis, Symbol.for('e2e.closedShadowRoots'));
          const closed = recorded instanceof WeakMap ? recorded : undefined;
          const drawnParent = (node) => {
            const shadow = node.parentElement === null ? undefined : closed?.get(node.parentElement);
            const slot = node.assignedSlot ?? (shadow instanceof ShadowRoot ? ([...shadow.querySelectorAll('slot')].find((each) => each.assignedElements().includes(node)) ?? null) : null);
            return slot ?? node.parentElement ?? (node.parentNode instanceof ShadowRoot ? node.parentNode.host : null);
          };
          const drawsTransform = (node, style) =>
            style.display !== 'contents' && (style.display !== 'inline' || node === frame || node instanceof SVGElement);
          const topSelector = [':modal', ':popover-open', ':fullscreen'].filter((selector) => {
            try {
              Element.prototype.matches.call(frame, selector);
              return true;
            } catch {
              return false;
            }
          }).join(', ');
          let flat = true;
          for (let node = frame, top = false; node !== null && !top && flat; node = drawnParent(node)) {
            top = topSelector !== '' && Element.prototype.matches.call(node, topSelector);
            const style = getComputedStyle(node);
            flat = !drawsTransform(node, style) || plain(style);
          }
          const style = getComputedStyle(frame);
          const sides = (...names) => (style.boxSizing === 'border-box' ? 0 : names.reduce((sum, name) => sum + (Number.parseFloat(style.getPropertyValue(name)) || 0), 0));
          const width = (Number.parseFloat(style.width) || 0) + sides('padding-left', 'padding-right', 'border-left-width', 'border-right-width');
          const height = (Number.parseFloat(style.height) || 0) + sides('padding-top', 'padding-bottom', 'border-top-width', 'border-bottom-width');
          const ratio = (drawn, laid) => (laid > 0 && Math.abs(drawn - laid) >= 0.01 ? drawn / laid : 1);
          const rect = frame.getBoundingClientRect();
          const left = Number.parseFloat(style.paddingLeft) || 0;
          const top = Number.parseFloat(style.paddingTop) || 0;
          const right = Number.parseFloat(style.paddingRight) || 0;
          const bottom = Number.parseFloat(style.paddingBottom) || 0;
          const inset = {
            x: frame.clientLeft + left,
            y: frame.clientTop + top,
            width: Math.max(0, frame.clientWidth - left - right),
            height: Math.max(0, frame.clientHeight - top - bottom),
          };
          const box = rect.width > 0 || rect.height > 0 || frame.getClientRects().length > 0 ? { x: rect.x, y: rect.y, width: rect.width, height: rect.height } : null;
          return { width, height, box, inset, scale: flat ? { x: ratio(rect.width, width), y: ratio(rect.height, height) } : null };
        }
        """;

    /// <summary>The ratio of a drawn length to its laid-out length; 1 for a difference under a hundredth of a pixel (upstream's <c>drawnRatio</c>).</summary>
    public static double DrawnRatio(double drawn, double laid) =>
        laid > 0 && Math.Abs(drawn - laid) >= 0.01 ? drawn / laid : 1;

    /// <summary>A box scaled about the origin of the viewport it is measured in (upstream's <c>scaleRect</c>).</summary>
    public static FrameRect ScaleRect(FrameRect rect, FrameScale scale) =>
        new()
        {
            X = rect.X * scale.X,
            Y = rect.Y * scale.Y,
            Width = rect.Width * scale.X,
            Height = rect.Height * scale.Y,
        };
}
