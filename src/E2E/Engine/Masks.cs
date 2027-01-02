// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Page-side halves of a screenshot held still: the caret hidden and animations stopped, and the cleanup that lets the page go again. Port of
/// upstream's <c>dom/src/in-page/masks.ts</c>, shared by the engines as upstream's <c>@e2e-dev/dom</c> shares it. .NET-only holder: the
/// functions stay JavaScript, sent as source text, each self-contained.
/// </summary>
internal static class Masks
{
    /// <summary>
    /// Upstream's <c>placeMasks</c>: holds the document and each shadow root in it still for a screenshot. It hides the text caret in each root,
    /// reaching the closed shadow roots the init script records, and stops animations: a finite one jumps to its end. An endless one is drawn
    /// without the animation: a CSS one is cancelled, so the page sees `animationcancel` and not `animationend`, and any other holds before
    /// its start and delay. A scroll-driven one keeps the progress its scroller gives it.
    /// <see cref="RemoveMasks"/> lets an endless one go on from where it was, still under the page's `animation-play-state`. A field whose
    /// inline style sets `caret-color` with `!important` gets an inline transparent caret for the hold, and its style attribute is restored after.
    /// </summary>
    public const string PlaceMasks = """
        function placeMasks() {
          const earlier = Reflect.get(globalThis, 'e2eRemoveMasks');
          if (typeof earlier === 'function') earlier();
          const closed = Reflect.get(globalThis, Symbol.for('e2e.closedShadowRoots'));
          // The caret is hidden by a constructed sheet in the document and every shadow root: it changes no element's style, a
          // style-src policy does not block it, and a shadow root that resets inherited styles (`:host { all: initial }`) gets it too.
          const caret = new CSSStyleSheet();
          // Every element, not only fields and editing hosts: a document in design mode has a caret anywhere. The second
          // rule carries the weight of three ids it never has to match, so the app's own `!important` caret colour loses to
          // it; a browser with no `:is()` drops that rule alone and keeps the first.
          caret.replaceSync('* { caret-color: transparent !important; } :is(*, #e2e#e2e#e2e) { caret-color: transparent !important; }');
          const rawShadowRoot = Object.getOwnPropertyDescriptor(Element.prototype, 'shadowRoot')?.get;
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
          // The `animation-play-state` the page's style gives a CSS animation now; undefined for one it no longer shows, or
          // for any other animation.
          const cssPlayState = (animation) => {
            const { effect } = animation;
            if (typeof CSSAnimation !== 'function' || !(animation instanceof CSSAnimation) || !(effect instanceof KeyframeEffect) || effect.target === null) return undefined;
            const style = getComputedStyle(effect.target, effect.pseudoElement);
            let box = effect.target;
            while (box !== null && getComputedStyle(box).display === 'contents') box = box.assignedSlot ?? box.parentElement ?? (box.parentNode instanceof ShadowRoot ? box.parentNode.host : null);
            if (style.display === 'none' || (box !== null && !box.checkVisibility())) return undefined;
            const index = style.animationName.split(', ').lastIndexOf(animation.animationName);
            const states = style.animationPlayState.split(', ');
            return index < 0 ? undefined : states[index % states.length];
          };
          const adopted = [];
          const visit = (root) => {
            adopted.push(root);
            for (const element of root.querySelectorAll('*')) {
              const shadow = shadowOf(element);
              if (shadow !== null) visit(shadow);
            }
          };
          visit(document);

          const held = [];
          const inline = [];
          // Takes back what a placement left in the page: the sheets, the inline caret colours, and the animations it held. One it finished stays at its end.
          const undo = () => {
            for (const root of adopted) root.adoptedStyleSheets = root.adoptedStyleSheets.filter((sheet) => sheet !== caret);
            for (const { element, style, value, text, written } of inline) {
              const untouched = rawGetAttribute.call(element, 'style') === written;
              if (style.getPropertyValue('caret-color') === 'transparent' && style.getPropertyPriority('caret-color') === 'important') style.setProperty('caret-color', value, 'important');
              if (untouched && rawGetAttribute.call(element, 'style') !== text) rawSetAttribute.call(element, 'style', text);
            }
            for (const { animation, time, rate, fill, cancelled } of held) {
              try {
                if (fill !== undefined) fill.effect.updateTiming({ fill: fill.mode });
                animation.playbackRate = rate;
                if (cancelled === undefined) {
                  if (time !== null) animation.currentTime = time;
                } else if (time !== null) {
                  const state = cssPlayState(animation);
                  if (state === undefined) continue;
                  const now = animation.timeline?.currentTime ?? null;
                  const scripted = animation.playState === 'idle' ? cancelled.paused : animation.playState === 'paused';
                  if ((state === cancelled.state ? scripted : state === 'paused') || now === null) animation.currentTime = time;
                  else animation.startTime = Number(now) - Number(time) / rate;
                }
              } catch {
                // The animation's element is gone.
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
                  // A CSS animation is cancelled, not moved before its start, which would fire `animationend` on an endless one.
                  const state = time === null ? undefined : cssPlayState(animation);
                  if (state !== undefined) {
                    held.push({ animation, time, rate: animation.playbackRate, cancelled: { state, paused: animation.playState === 'paused' } });
                    animation.cancel();
                    continue;
                  }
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

            Reflect.set(globalThis, 'e2eRemoveMasks', () => {
              Reflect.deleteProperty(globalThis, 'e2eRemoveMasks');
              undo();
            });
          } catch (cause) {
            undo();
            throw cause;
          }
        }
        """;

    /// <summary>Upstream's <c>removeMasks</c>: undoes <see cref="PlaceMasks"/>, showing the caret again and letting the held animations go on.</summary>
    public const string RemoveMasks = """
        function removeMasks() {
          Reflect.get(globalThis, 'e2eRemoveMasks')?.();
        }
        """;

    /// <summary>Upstream's <c>pixelRatio</c>: how many device pixels one CSS pixel covers.</summary>
    public const string PixelRatio = """
        function pixelRatio() {
          return devicePixelRatio;
        }
        """;
}
