// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization;

namespace E2E.Engine;

/// <summary>What the masks cover: how many elements, and where each one is. Upstream's <c>MaskState</c>.</summary>
internal sealed record MaskState
{
    /// <summary>How many elements the masks cover.</summary>
    [JsonPropertyName("count")]
    public int Count { get; init; }

    /// <summary>The masked elements' boxes in the viewport, as one comparable string.</summary>
    [JsonPropertyName("boxes")]
    public string Boxes { get; init; } = "";

    /// <summary>
    /// Whether the masks were in place, whole, on top, and over every element: false once their document is gone, or the page took one away.
    /// </summary>
    [JsonPropertyName("placed")]
    public bool Placed { get; init; }
}

/// <summary>
/// Page-side halves of a masked screenshot: a black box painted over every element a selector matches, with the caret hidden and
/// animations stopped, and the cleanup that takes it all away again. Port of upstream's <c>dom/src/in-page/masks.ts</c>, shared by the engines as upstream's <c>@e2e-dev/dom</c> shares it. .NET-only holder: the
/// functions stay JavaScript, sent as source text, each self-contained.
/// </summary>
internal static class Masks
{
    /// <summary>
    /// Upstream's <c>placeMasks</c>: paints a black box over every element the selector matches in the document and in each open shadow
    /// root, hides the text caret, and stops animations: a finite one jumps to its end, an endless one to its start. Answers a
    /// <see cref="MaskState"/>.
    /// </summary>
    public const string PlaceMasks = """
        function placeMasks(selector) {
          const earlier = Reflect.get(globalThis, 'e2eRemoveMasks');
          if (typeof earlier === 'function') earlier();
          const elements = [];
          const visit = (root) => {
            elements.push(...root.querySelectorAll(selector));
            for (const element of root.querySelectorAll('*')) if (element.shadowRoot !== null) visit(element.shadowRoot);
          };
          visit(document);

          const resume = [];
          for (const animation of document.getAnimations()) {
            if (animation.effect === null || animation.playbackRate === 0 || animation.playState === 'paused') continue;
            const end = animation.effect.getComputedTiming().endTime;
            try {
              if (Number.isFinite(Number(end))) {
                animation.finish();
              } else {
                animation.cancel();
                resume.push(animation);
              }
            } catch {
              // An animation that cannot be finished or cancelled is left running.
            }
          }

          const important = (declarations) => declarations.map((declaration) => `${declaration} !important;`).join(' ');
          const style = document.createElement('style');
          style.textContent = '* { caret-color: transparent !important; }';
          const layer = document.createElement('div');
          const popover = typeof layer.showPopover === 'function';
          if (popover) layer.popover = 'manual';
          layer.style.cssText = important([
            'all: initial',
            'display: block',
            'position: fixed',
            'inset: 0',
            'width: 100%',
            'height: 100%',
            'margin: 0',
            'border: 0',
            'padding: 0',
            'background: transparent',
            'overflow: visible',
            'opacity: 1',
            'visibility: visible',
            'z-index: 2147483647',
            'pointer-events: none',
          ]);
          document.documentElement.append(style, layer);
          let covered = true;
          if (popover) {
            layer.showPopover();
          } else {
            try {
              covered = document.querySelector('dialog:modal, :fullscreen') === null;
            } catch {
              covered = false;
            }
          }
          const zoom = layer.currentCSSZoom ?? 1;
          const boxes = [];
          for (const element of elements) {
            const { x, y, width, height } = element.getBoundingClientRect();
            boxes.push([x, y, width, height].map(Math.round).join(','));
            const box = document.createElement('div');
            box.style.cssText = important(['all: initial', 'display: block', 'position: fixed', `left: ${x / zoom}px`, `top: ${y / zoom}px`, `width: ${width / zoom}px`, `height: ${height / zoom}px`, 'background: #000000', 'opacity: 1', 'visibility: visible']);
            layer.append(box);
            const drawn = box.getBoundingClientRect();
            covered &&= drawn.left <= x + 1 && drawn.top <= y + 1 && drawn.right >= x + width - 1 && drawn.bottom >= y + height - 1;
          }
          const painted = layer.outerHTML;
          Reflect.set(globalThis, 'e2eRemoveMasks', () => {
            const whole = layer.parentNode === document.documentElement && (!popover || layer.matches(':popover-open')) && layer.outerHTML === painted;
            style.remove();
            layer.remove();
            for (const animation of resume) {
              try {
                animation.play();
              } catch {
                // The animation's element is gone.
              }
            }
            Reflect.deleteProperty(globalThis, 'e2eRemoveMasks');
            return whole;
          });
          return { count: elements.length, boxes: boxes.join(';'), placed: covered };
        }
        """;

    /// <summary>
    /// Upstream's <c>removeMasks</c>: takes the masks away, and says what the selector matches now: an element that appeared or moved since was
    /// not under one. Answers a <see cref="MaskState"/>.
    /// </summary>
    public const string RemoveMasks = """
        function removeMasks(selector) {
          const remove = Reflect.get(globalThis, 'e2eRemoveMasks');
          const placed = typeof remove === 'function' && remove() === true;
          const boxes = [];
          const visit = (root) => {
            for (const element of root.querySelectorAll(selector)) {
              const { x, y, width, height } = element.getBoundingClientRect();
              boxes.push([x, y, width, height].map(Math.round).join(','));
            }
            for (const element of root.querySelectorAll('*')) if (element.shadowRoot !== null) visit(element.shadowRoot);
          };
          visit(document);
          return { count: boxes.length, boxes: boxes.join(';'), placed };
        }
        """;

    /// <summary>Upstream's <c>pixelRatio</c>: how many device pixels one CSS pixel covers.</summary>
    public const string PixelRatio = """
        function pixelRatio() {
          return devicePixelRatio;
        }
        """;
}
