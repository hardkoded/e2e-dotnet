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
    /// Upstream's <c>placeMasks</c>: paints a black box over every element the selector matches in the document and in each open
    /// shadow root, reaches the closed shadow roots the init script records, hides the text caret in each root, and stops animations:
    /// a finite one jumps to its end, an endless one holds before its start and delay, drawn without the animation, so a field an
    /// animation moves stays under the box measured for it. A scroll-driven one keeps the progress its scroller gives it. Removing the masks lets an endless one go on
    /// from where it was, still under the page's `animation-play-state`. A field whose inline style sets `caret-color` with `!important`
    /// gets an inline transparent caret while masks are placed, and its style attribute is restored after. Answers a <see cref="MaskState"/>.
    /// </summary>
    public const string PlaceMasks = """
        function placeMasks(selector) {
          const earlier = Reflect.get(globalThis, 'e2eRemoveMasks');
          if (typeof earlier === 'function') earlier();
          const elements = [];
          const closed = Reflect.get(globalThis, Symbol.for('e2e.closedShadowRoots'));
          // The caret is hidden by a constructed sheet in the document and every shadow root: it changes no element's style, a
          // style-src policy does not block it, and a shadow root that resets inherited styles (`:host { all: initial }`) gets it too.
          const caret = new CSSStyleSheet();
          // Every element, not only fields and editing hosts: a document in design mode has a caret anywhere. The second
          // rule carries the weight of three ids it never has to match, so the app's own `!important` caret colour loses to
          // it; a browser with no `:is()` drops that rule alone and keeps the first.
          // The same sheet takes away the backdrop of the masks' own popover, which their inline style cannot reach: an app
          // rule for every popover's backdrop would dim the whole capture.
          caret.replaceSync([
            '* { caret-color: transparent !important; } :is(*, #e2e#e2e#e2e) { caret-color: transparent !important; }',
            '[data-e2e-mask]::backdrop { display: none !important; } [data-e2e-mask]:is(*, #e2e#e2e#e2e)::backdrop { display: none !important; }',
          ].join(' '));
          const rawShadowRoot = Object.getOwnPropertyDescriptor(Element.prototype, 'shadowRoot')?.get;
          const rawRect = Element.prototype.getBoundingClientRect;
          const rawGetAttribute = Element.prototype.getAttribute;
          const rawSetAttribute = Element.prototype.setAttribute;
          const shadowOf = (el) => (rawShadowRoot !== undefined ? rawShadowRoot.call(el) : el.shadowRoot) ?? closed?.get(el) ?? null;
          // The style declaration of an element, past one the page defines on it.
          const styleOf = (el) => {
            for (let proto = Reflect.getPrototypeOf(el); proto !== null; proto = Reflect.getPrototypeOf(proto)) {
              const get = Object.getOwnPropertyDescriptor(proto, 'style')?.get;
              if (get !== undefined) return get.call(el);
            }
            return undefined;
          };
          const adopted = [];
          const visit = (root) => {
            adopted.push(root);
            elements.push(...root.querySelectorAll(selector));
            for (const element of root.querySelectorAll('*')) {
              const shadow = shadowOf(element);
              if (shadow !== null) visit(shadow);
            }
          };
          visit(document);

          const held = [];
          const inline = [];
          const layer = document.createElement('div');
          // Takes back what a placement left in the page: the sheets, the inline caret colours, the layer, and the animations it held. One it finished stays at its end.
          const undo = (measure) => {
            for (const root of adopted) root.adoptedStyleSheets = root.adoptedStyleSheets.filter((sheet) => sheet !== caret);
            for (const { element, style, value, text, written } of inline) {
              const untouched = rawGetAttribute.call(element, 'style') === written;
              if (style.getPropertyValue('caret-color') === 'transparent' && style.getPropertyPriority('caret-color') === 'important') style.setProperty('caret-color', value, 'important');
              if (untouched && rawGetAttribute.call(element, 'style') !== text) rawSetAttribute.call(element, 'style', text);
            }
            layer.remove();
            try {
              measure?.();
            } finally {
              for (const { animation, time, rate, fill } of held) {
                try {
                  if (fill !== undefined) fill.effect.updateTiming({ fill: fill.mode });
                  animation.playbackRate = rate;
                  if (time !== null) animation.currentTime = time;
                } catch {
                  // The animation's element is gone.
                }
              }
            }
          };
          // From here the page is changed, and the cleanup is kept only at the end: a placement that throws on the way takes
          // back what it did, since nothing else could.
          try {
            for (const root of adopted) root.adoptedStyleSheets = [...root.adoptedStyleSheets, caret];
            // A style sheet rule cannot beat an inline caret-color set with !important, so that declaration is replaced inline too
            // and the original style attribute is put back after.
            for (const root of adopted) {
              for (const element of root.querySelectorAll('[style]')) {
                const style = styleOf(element);
                if (style === undefined) continue;
                const value = style.getPropertyValue('caret-color');
                if (style.getPropertyPriority('caret-color') !== 'important' || value === 'transparent') continue;
                const text = rawGetAttribute.call(element, 'style') ?? '';
                style.setProperty('caret-color', 'transparent', 'important');
                inline.push({ element, style, value, text, written: rawGetAttribute.call(element, 'style') });
              }
            }
            // Animations inside shadow roots do not appear in document.getAnimations().
            const animations = new Set();
            for (const root of adopted) {
              for (const animation of root.getAnimations()) animations.add(animation);
            }
            for (const animation of animations) {
              if (animation.effect === null || animation.playbackRate === 0) continue;
              // A scroll-driven animation is not stopped: it keeps its scroller's progress.
              if (typeof ScrollTimeline === 'function' && animation.timeline instanceof ScrollTimeline) continue;
              const end = animation.effect.getComputedTiming().endTime;
              try {
                if (Number.isFinite(Number(end))) {
                  animation.finish();
                } else {
                  const time = animation.currentTime;
                  const start = animation.startTime;
                  // A paused animation is not started: setting startTime would play it.
                  if (animation.pending && start !== null && animation.playState !== 'paused') animation.startTime = start;
                  const { effect } = animation;
                  const { delay = 0, fill = 'auto' } = effect.getTiming();
                  if (fill === 'backwards' || fill === 'both') {
                    held.push({ animation, time, rate: animation.playbackRate, fill: { effect, mode: fill } });
                    effect.updateTiming({ fill: 'none' });
                  } else {
                    held.push({ animation, time, rate: animation.playbackRate });
                  }
                  animation.currentTime = Math.min(0, delay) - 1;
                  animation.playbackRate = 0;
                }
              } catch {
                // An animation that cannot be finished or cancelled is left running.
              }
            }

            const important = (declarations) => declarations.map((declaration) => `${declaration} !important;`).join(' ');
            // Every declaration is !important: the app's own rule for a div or a popover, however it is marked, loses to
            // an inline one that is.
            // A popover is in the top layer, above a modal dialog and anything else the app put there before it. An Electron
            // older than 25 has none: the layer is then the topmost of the page's own, and anything in the top layer is over it.
            // It is opened only over something to cover: an open popover matches the app's own `:popover-open` rules.
            const popover = elements.length > 0 && typeof layer.showPopover === 'function';
            if (popover) {
              layer.popover = 'manual';
              layer.setAttribute('data-e2e-mask', '');
            }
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
            document.documentElement.append(layer);
            let covered = true;
            if (popover) {
              layer.showPopover();
            } else if (elements.length > 0) {
              // What the app holds in the top layer would paint over the masks: there is no telling pixels under one are covered.
              try {
                covered = document.querySelector('dialog:modal, :fullscreen') === null;
              } catch {
                covered = false;
              }
            }
            // A zoom on the root scales the layer's own lengths, which the measured boxes already include.
            const zoom = layer.currentCSSZoom ?? 1;
            const boxes = [];
            for (const element of elements) {
              const { x, y, width, height } = rawRect.call(element);
              boxes.push([x, y, width, height].map(Math.round).join(','));
              const box = document.createElement('div');
              box.style.cssText = important(['all: initial', 'display: block', 'position: fixed', `left: ${x / zoom}px`, `top: ${y / zoom}px`, `width: ${width / zoom}px`, `height: ${height / zoom}px`, 'background: #000000', 'opacity: 1', 'visibility: visible']);
              layer.append(box);
              // Measured, not assumed: a page can lay the layer out in ways no formula here foresees.
              const drawn = box.getBoundingClientRect();
              covered &&= drawn.left <= x + 1 && drawn.top <= y + 1 && drawn.right >= x + width - 1 && drawn.bottom >= y + height - 1;
            }
            const painted = layer.outerHTML;
            Reflect.set(globalThis, 'e2eRemoveMasks', (measure) => {
              // A page script can reach the masks through the document: they count only as painted, each one, to the end.
              const whole = layer.parentNode === document.documentElement && (!popover || layer.matches(':popover-open')) && layer.outerHTML === painted;
              Reflect.deleteProperty(globalThis, 'e2eRemoveMasks');
              undo(measure);
              return whole;
            });
            return { count: elements.length, boxes: boxes.join(';'), placed: covered };
          } catch (cause) {
            undo();
            throw cause;
          }
        }
        """;

    /// <summary>
    /// Upstream's <c>removeMasks</c>: takes the masks away, and says what the selector matches now: an element that appeared or moved since was
    /// not under one. Answers a <see cref="MaskState"/>.
    /// </summary>
    public const string RemoveMasks = """
        function removeMasks(selector) {
          const remove = Reflect.get(globalThis, 'e2eRemoveMasks');
          const boxes = [];
          const closed = Reflect.get(globalThis, Symbol.for('e2e.closedShadowRoots'));
          const rawShadowRoot = Object.getOwnPropertyDescriptor(Element.prototype, 'shadowRoot')?.get;
          const rawRect = Element.prototype.getBoundingClientRect;
          const shadowOf = (el) => (rawShadowRoot !== undefined ? rawShadowRoot.call(el) : el.shadowRoot) ?? closed?.get(el) ?? null;
          const visit = (root) => {
            for (const element of root.querySelectorAll(selector)) {
              const { x, y, width, height } = rawRect.call(element);
              boxes.push([x, y, width, height].map(Math.round).join(','));
            }
            for (const element of root.querySelectorAll('*')) {
              const shadow = shadowOf(element);
              if (shadow !== null) visit(shadow);
            }
          };
          let measured = false;
          const measure = () => {
            if (measured) return;
            measured = true;
            visit(document);
          };
          const placed = typeof remove === 'function' && remove(measure) === true;
          measure();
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
