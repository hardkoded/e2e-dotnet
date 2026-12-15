// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using InPageNodeOps = E2E.Bidi.InPage.NodeOps;

namespace E2E.Bidi.Tests;

/// <summary>
/// The fake DOM at the top of upstream's <c>node-ops.test.ts</c>: the few DOM classes and members each case reaches, given to the page
/// functions as the globals a browser would. The classes are the test's own JavaScript, run in <see cref="JsPage"/>.
/// </summary>
internal static class FakeDom
{
    private const string Prelude = """
        class FakeDocument {
          activeElement = null;
          /** The node whose contents each range the selection holds covers. */
          selected = [];
          createElement(tag) {
            return tag === 'input' ? new FakeInput(this) : new FakeHTMLElement(tag, this);
          }
          createRange() {
            return {
              contents: undefined,
              selectNodeContents(node) {
                this.contents = node;
              },
            };
          }
          getSelection() {
            return {
              removeAllRanges: () => {
                this.selected = [];
              },
              addRange: (range) => {
                this.selected.push(range.contents);
              },
            };
          }
        }

        class FakeShadowRoot {
          activeElement = null;
        }

        class FakeElement {
          parentElement = null;
          isConnected = true;
          shadowRoot = null;
          attributes = new Map();
          constructor(tagName, ownerDocument) {
            this.tagName = tagName;
            this.ownerDocument = ownerDocument;
          }
          getAttribute(name) {
            return this.attributes.get(name) ?? null;
          }
          getRootNode() {
            return this.ownerDocument;
          }
          dispatchEvent() {
            return true;
          }
        }

        class FakeHTMLElement extends FakeElement {
          isContentEditable = false;
          /** Whether focus() gives the element focus: a span takes none. */
          focusable = true;
          /** The app's focus handler. */
          onFocus = undefined;
          focus() {
            if (this.focusable) this.ownerDocument.activeElement = this;
            this.onFocus?.();
          }
        }

        class FakeInput extends FakeHTMLElement {
          type = 'text';
          value = '';
          checked = false;
          constructor(owner) {
            super('INPUT', owner);
          }
        }

        class FakeOption {
          constructor(label, value = label) {
            this.label = label;
            this.value = value;
          }
          get text() {
            return this.label;
          }
          hasAttribute() {
            return false;
          }
          matches() {
            return false;
          }
        }

        class FakeSelect extends FakeHTMLElement {
          options = [];
          selectedIndex = -1;
          constructor(owner) {
            super('SELECT', owner);
          }
        }

        /** An element with a box, its computed style, and a scroll range of [min, min + max] on each axis. */
        class FakeBox extends FakeHTMLElement {
          computed = { position: 'static', overflowX: 'visible', overflowY: 'visible' };
          rect = { left: 0, top: 0, width: 0, height: 0 };
          clientLeft = 0;
          clientTop = 0;
          clientWidth = 0;
          clientHeight = 0;
          scrollWidth = 0;
          scrollHeight = 0;
          /** The lowest scroll offset: negative for content that overflows leftward or upward. */
          min = 0;
          /** Whether a plain assignment starts an animation, as scroll-behavior: smooth makes it, rather than moving now. */
          smooth = false;
          scrolledIntoView = false;
          /** Whether the element lays out a box, as display: none makes it not. */
          rendered = true;
          _left = 0;
          _top = 0;
          constructor(owner) {
            super('DIV', owner);
          }
          getBoundingClientRect() {
            const { left, top, width, height } = this.rect;
            return { left, top, right: left + width, bottom: top + height, width, height };
          }
          getClientRects() {
            return this.rendered ? [this.getBoundingClientRect()] : [];
          }
          get scrollLeft() {
            return this._left;
          }
          set scrollLeft(value) {
            if (!this.smooth) this._left = this._clamp(value, this.scrollWidth - this.clientWidth);
          }
          get scrollTop() {
            return this._top;
          }
          set scrollTop(value) {
            if (!this.smooth) this._top = this._clamp(value, this.scrollHeight - this.clientHeight);
          }
          scrollTo(options) {
            if (this.smooth && options.behavior !== 'instant') return;
            if (options.left !== undefined) this._left = this._clamp(options.left, this.scrollWidth - this.clientWidth);
            if (options.top !== undefined) this._top = this._clamp(options.top, this.scrollHeight - this.clientHeight);
          }
          scrollIntoView() {
            this.scrolledIntoView = true;
          }
          _clamp(value, max) {
            return Math.min(this.min + max, Math.max(this.min, value));
          }
        }

        class FakeTextArea extends FakeHTMLElement {}
        class FakeSVGElement extends FakeElement {}
        class FakeLabelElement extends FakeBox {
          control = null;
          matches() {
            return false;
          }
        }
        class FakeSlotElement extends FakeBox {
          assigned = [];
          assignedElements() {
            return this.assigned;
          }
        }

        /** A checkbox of no size that its labels draw, as a styled checkbox's hidden input is. */
        class FakeCheckbox extends FakeInput {
          type = 'checkbox';
          labels = [];
          /** No size until a test lays one out. */
          rect = { left: 0, top: 0, width: 0, height: 0 };
          getBoundingClientRect() {
            const { left, top, width, height } = this.rect;
            return { left, top, right: left + width, bottom: top + height, width, height };
          }
          getClientRects() {
            return this.rect.width > 0 && this.rect.height > 0 ? [this.getBoundingClientRect()] : [];
          }
        }

        /** A label with a box, shown unless a test hides it. */
        class FakeLabel extends FakeBox {
          visible = true;
          checkVisibility() {
            return this.visible;
          }
        }

        /** A link over two lines: its first line holds still while the second grows, which only the bounding rect shows. */
        class FakeWrappedLink extends FakeBox {
          line = { x: 0, y: 0, width: 100, height: 20 };
          getClientRects() {
            const { x, y, width, height } = this.line;
            return [{ x, y, left: x, top: y, right: x + width, bottom: y + height, width, height }];
          }
        }

        /** Node's own Event, which the fake's dispatchEvent takes and ignores. */
        globalThis.Event = class Event {
          constructor(type, init) {
            this.type = type;
            Object.assign(this, init);
          }
        };
        globalThis.doc = new FakeDocument();
        globalThis.Document = FakeDocument;
        globalThis.ShadowRoot = FakeShadowRoot;
        globalThis.Element = FakeElement;
        globalThis.HTMLElement = FakeHTMLElement;
        globalThis.HTMLInputElement = FakeInput;
        globalThis.HTMLSelectElement = FakeSelect;
        globalThis.HTMLTextAreaElement = FakeTextArea;
        globalThis.HTMLLabelElement = FakeLabelElement;
        globalThis.HTMLSlotElement = FakeSlotElement;
        globalThis.SVGElement = FakeSVGElement;
        globalThis.document = globalThis.doc;
        globalThis.innerWidth = 800;
        globalThis.innerHeight = 600;
        globalThis.getComputedStyle = (element) =>
          element instanceof FakeBox ? element.computed : { position: 'static', overflowX: 'visible', overflowY: 'visible' };
        globalThis.__requested = 0;
        /** Renders each frame soon after it is asked for, running between first, as the page changes from one frame to the next. */
        globalThis.frames = (between = () => undefined) => {
          globalThis.requestAnimationFrame = (callback) => {
            globalThis.__requested += 1;
            return setTimeout(() => {
              between();
              callback();
            }, 0);
          };
          globalThis.cancelAnimationFrame = (id) => clearTimeout(id);
        };
        """;

    /// <summary>A realm with the fake DOM and the engine's page functions in place. Upstream's <c>beforeEach</c>.</summary>
    public static JsPage Open()
    {
        var page = new JsPage();
        page.Run(Prelude);
        page.Run($"globalThis.nodeOp = {InPageNodeOps.NodeOp}; globalThis.activeUnder = {InPageNodeOps.ActiveUnder};");
        return page;
    }
}
