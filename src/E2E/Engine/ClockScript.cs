// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Upstream's in-page clock controller (<c>packages/web/src/chromium/in-page/clock.ts</c>, e2e-inc/e2e#3818/#4130), used when a page
/// declares classes whose names shadow the built-ins Playwright's own clock needs. It captures every built-in from <c>globalThis</c>
/// before touching the page, so the page's class bindings cannot break it.
/// </summary>
internal static class ClockScript
{
    /// <summary>The controller as an arrow function taking the clock call (<c>method</c> and <c>ms</c>) or undefined to only install it.</summary>
    public const string Control = """
        (call) => {
          const {
            AbortController, AbortSignal, Date, DOMException, Error, Event, EventTarget, Intl, Map, Math, MessageChannel, Number, Object, Promise, Proxy, Reflect, String, Symbol,
          } = globalThis;
          const existing = Reflect.get(globalThis, "__pwClock");
          if (existing !== undefined) {
            if (call === undefined) return;
            return call.method === "resume" ? existing.controller.resume() : existing.controller[call.method](call.ms);
          }

          const NativeDate = Date;
          const nativeDateNow = NativeDate.now;
          const perfKeys = ["now", "timeOrigin", "mark", "measure", "getEntries", "getEntriesByName", "getEntriesByType"];
          const perfPrototype = Reflect.getPrototypeOf(performance);
          const onPrototype = perfPrototype !== null && Reflect.getOwnPropertyDescriptor(perfPrototype, "now") !== undefined && Reflect.isExtensible(perfPrototype)
            && perfKeys.every((key) => Reflect.getOwnPropertyDescriptor(perfPrototype, key)?.configurable !== false);
          const perfTarget = onPrototype ? perfPrototype : performance;
          const pageKeys = onPrototype ? perfKeys : [];
          const lockedKey = pageKeys.find((key) => Reflect.getOwnPropertyDescriptor(performance, key)?.configurable === false);
          if (lockedKey !== undefined) throw new Error(`Cannot redefine property: ${lockedKey}`);
          const pagePerformance = Reflect.getOwnPropertyDescriptor(globalThis, "performance")?.get;
          const currentPerformance = () => pagePerformance === undefined ? performance : Reflect.apply(pagePerformance, globalThis, []);
          const nativePerfNow = Reflect.get(perfPrototype !== null && Reflect.getOwnPropertyDescriptor(perfPrototype, "now") !== undefined ? perfPrototype : perfTarget, "now", performance);
          const nativeTimeOrigin = perfPrototype === null ? undefined : Reflect.getOwnPropertyDescriptor(perfPrototype, "timeOrigin")?.get;
          const originOf = (page) => nativeTimeOrigin === undefined ? 0 : Reflect.apply(nativeTimeOrigin, page, []);
          const firstOrigin = originOf(performance);
          const { mark: nativeMark, measure: nativeMeasure } = perfTarget;
          const realNow = () => {
            const page = currentPerformance();
            return Math.ceil(Reflect.apply(nativePerfNow, page, []) + originOf(page) - firstOrigin);
          };
          const builtins = {
            setTimeout: window.setTimeout.bind(window),
            clearTimeout: window.clearTimeout.bind(window),
            requestAnimationFrame: window.requestAnimationFrame.bind(window),
            cancelAnimationFrame: window.cancelAnimationFrame.bind(window),
          };
          const tasks = [];
          let port;
          let ping = () => {};
          let channelDocument;
          const openChannel = () => {
            port?.close();
            const channel = new MessageChannel();
            port = channel.port1;
            port.addEventListener("message", () => tasks.shift()?.());
            port.start();
            ping = channel.port2.postMessage.bind(channel.port2, null);
            channelDocument = Reflect.get(globalThis, "document");
            for (let i = 0; i < tasks.length; i++) ping();
          };
          openChannel();
          const postTask = (task) => {
            if (Reflect.get(globalThis, "document") !== channelDocument) openChannel();
            tasks.push(task);
            ping();
          };
          const timers = new Map();
          let nextId = 1_000_000_000;
          let ticks = 0;
          let anchor = realNow();
          let origin = 0;
          let timeOrigin;
          let fixed;
          let paused = false;
          let advancing = false;
          let wake;
          let draining = false;

          const elapsed = () => ticks + (paused || advancing ? 0 : realNow() - anchor);
          const now = () => fixed ?? origin + Math.floor(elapsed());
          const pin = () => {
            ticks = elapsed();
            anchor = realNow();
          };
          const next = () => {
            let first;
            for (const timer of timers.values()) if (first === undefined || timer.due < first.due) first = timer;
            return first;
          };
          const fire = (timer) => {
            if (timer.interval === undefined) {
              timers.delete(timer.id);
            } else {
              timer.due += timer.interval;
            }
            timer.fire();
          };
          const arm = () => {
            builtins.clearTimeout(wake);
            wake = undefined;
            if (paused || advancing || draining) return;
            const first = next();
            if (first === undefined) return;
            wake = builtins.setTimeout(() => {
              wake = undefined;
              pin();
              drain(ticks);
            }, Math.max(0, Math.ceil(first.due - elapsed())));
          };
          const drain = (until) => {
            pin();
            const timer = paused || advancing ? undefined : next();
            if (timer === undefined || timer.due > until) {
              draining = false;
              arm();
              return;
            }
            draining = true;
            try {
              fire(timer);
            } finally {
              postTask(() => drain(until));
            }
          };
          const schedule = (callback, delay, recurring = false, at = elapsed()) => {
            const id = nextId++;
            let ms = Number.isFinite(delay) ? Math.max(0, delay) : 0;
            if (ms > 2_147_483_647) ms = 1;
            const due = at + (ms || (advancing || draining ? 1 : 0));
            timers.set(id, { id, due, interval: recurring ? ms || 1 : undefined, fire: callback });
            arm();
            return id;
          };
          const scheduleFrame = (callback) => {
            const at = elapsed();
            return schedule(callback, 16 - at % 16, false, at);
          };
          const clear = (handle) => {
            if (handle === undefined) return;
            const id = Number(handle);
            if (timers.delete(id)) arm();
            else if (id < 1_000_000_000) builtins.clearTimeout(id);
          };

          const advance = async (span, jump) => {
            pin();
            advancing = true;
            arm();
            const end = Math.ceil(ticks + span);
            const failures = [];
            try {
              if (jump) {
                for (const timer of timers.values()) {
                  if (timer.due < end) timer.due = end;
                }
                ticks = end;
              }
              for (;;) {
                const timer = next();
                if (timer === undefined || timer.due > end) break;
                ticks = Math.max(ticks, timer.due);
                try {
                  fire(timer);
                } catch (cause) {
                  if (failures.length === 0) failures.push(cause);
                }
                await new Promise((resolve) => postTask(resolve));
              }
            } finally {
              ticks = end;
              anchor = realNow();
              advancing = false;
              arm();
            }
            if (failures.length !== 0) throw failures[0];
          };

          const shiftTimers = (ms) => {
            for (const timer of timers.values()) timer.due += ms;
          };

          const controller = {
            now,
            running: () => !paused,
            countTimers: () => timers.size,
            install(ms) {
              if (timeOrigin === undefined) {
                pin();
                shiftTimers(-ticks);
                ticks = 0;
                fixed = undefined;
                origin = ms;
                timeOrigin = ms;
              } else {
                controller.setSystemTime(ms);
              }
              controller.resume();
              arm();
            },
            fastForward: (ms) => advance(Math.trunc(ms), true),
            runFor: (ms) => advance(ms, false),
            pauseAt(ms) {
              pin();
              const current = now();
              if (ms < current) throw new Error("the time is before the clock's current time");
              paused = true;
              origin = current - Math.floor(ticks);
              timeOrigin ??= current;
              return advance(ms - current, true);
            },
            resume() {
              if (!paused) return;
              anchor = realNow();
              paused = false;
              arm();
            },
            setFixedTime(ms) {
              fixed = ms;
              timeOrigin ??= ms;
            },
            setSystemTime(ms) {
              fixed = undefined;
              origin = ms - Math.floor(elapsed());
              timeOrigin ??= ms;
            },
            shift(ms) {
              ticks += ms;
              shiftTimers(ms);
              arm();
            },
          };
          Reflect.set(globalThis, "__pwClock", { builtins, controller });
          window.Date = new Proxy(NativeDate, {
            apply: () => new NativeDate(now()).toString(),
            construct: (target, args, constructor) => Reflect.construct(target, args.length === 0 ? [now()] : args, constructor),
            get: (target, key, receiver) => {
              const value = Reflect.get(target, key, receiver);
              return key === "now" && value === nativeDateNow ? now : value;
            },
          });
          Object.defineProperties(perfTarget, {
            now: { value: elapsed, writable: true, configurable: true },
            timeOrigin: { get: () => timeOrigin ?? 0, configurable: true },
            mark: {
              value: (name, options) => nativeMark.call(performance, name, { ...options, startTime: options?.startTime ?? elapsed() }),
              writable: true,
              configurable: true,
            },
            measure: {
              value: (name, start, end) => {
                const options = typeof start === "object" && start !== null ? { ...start } : { ...(start === undefined || start === null ? {} : { start }), ...(end === undefined ? {} : { end }) };
                if (options.end === undefined && options.duration === undefined) options.end = elapsed();
                return nativeMeasure.call(performance, name, options);
              },
              writable: true,
              configurable: true,
            },
          });
          if (typeof Event === "function") {
            const eventTimeStamp = Symbol("e2eEventTimeStamp");
            Object.defineProperty(Event.prototype, "timeStamp", {
              get() {
                let stamp = Reflect.get(this, eventTimeStamp);
                if (stamp === undefined) {
                  stamp = elapsed();
                  Reflect.set(this, eventTimeStamp, stamp);
                }
                return stamp;
              },
              configurable: true,
            });
          }
          for (const key of ["getEntries", "getEntriesByName", "getEntriesByType"]) {
            Object.defineProperty(perfTarget, key, { value: () => [], writable: true, configurable: true });
          }
          for (const key of pageKeys) Reflect.deleteProperty(performance, key);
          if (typeof Intl !== "undefined" && typeof Intl.DateTimeFormat === "function") {
            const proto = Intl.DateTimeFormat.prototype;
            const nativeFormat = Object.getOwnPropertyDescriptor(proto, "format")?.get;
            const nativeFormatToParts = proto.formatToParts;
            if (nativeFormat !== undefined) {
              Object.defineProperty(proto, "format", {
                get() {
                  const fmt = nativeFormat.call(this);
                  return (date) => fmt(date === undefined ? now() : date);
                },
                configurable: true,
              });
            }
            if (typeof nativeFormatToParts === "function") {
              Object.defineProperty(proto, "formatToParts", {
                value(date) {
                  return nativeFormatToParts.call(this, date === undefined ? now() : date);
                },
                writable: true,
                configurable: true,
              });
            }
          }
          if (typeof AbortSignal === "function" && typeof AbortController === "function") {
            Object.defineProperty(AbortSignal, "timeout", {
              value(ms) {
                const timeoutController = new AbortController();
                schedule(() => timeoutController.abort(new DOMException("signal timed out", "TimeoutError")), Number(ms));
                return timeoutController.signal;
              },
              writable: true,
              configurable: true,
            });
          }
          const nativeTemporal = Reflect.get(globalThis, "Temporal");
          if (nativeTemporal !== undefined) {
            const nativeNow = nativeTemporal.Now;
            const instant = () => nativeTemporal.Instant.fromEpochMilliseconds(Math.trunc(now()));
            const zonedDateTimeISO = (timeZone) => instant().toZonedDateTimeISO(timeZone ?? nativeNow.timeZoneId());
            const overrides = {
              instant,
              zonedDateTimeISO,
              plainDateTimeISO: (timeZone) => zonedDateTimeISO(timeZone).toPlainDateTime(),
              plainDateISO: (timeZone) => zonedDateTimeISO(timeZone).toPlainDate(),
              plainTimeISO: (timeZone) => zonedDateTimeISO(timeZone).toPlainTime(),
            };
            for (const [key, value] of Object.entries(overrides)) {
              Object.defineProperty(nativeNow, key, { value, writable: true, enumerable: false, configurable: true });
            }
          }
          const callbackOf = (handler, args) =>
            typeof handler === "function" ? () => { Reflect.apply(handler, window, args); } : () => { window.eval(String(handler)); };
          const page = window;
          page.setTimeout = (handler, delay = 0, ...args) => schedule(callbackOf(handler, args), Number(delay));
          page.setInterval = (handler, delay = 0, ...args) => schedule(callbackOf(handler, args), Number(delay), true);
          page.clearTimeout = clear;
          page.clearInterval = clear;
          window.requestAnimationFrame = (callback) => scheduleFrame(() => callback(elapsed()));
          window.cancelAnimationFrame = (id) => {
            if (id < 1_000_000_000) builtins.cancelAnimationFrame(id);
            else clear(id);
          };
          window.requestIdleCallback = (callback, options) => {
            const wait = timers.size === 0 ? 0 : 50;
            const timeout = options?.timeout !== undefined && options.timeout > 0 ? options.timeout : Infinity;
            return schedule(() => {
              callback({ didTimeout: false, timeRemaining: () => 0 });
            }, Math.min(wait, timeout));
          };
          window.cancelIdleCallback = clear;
          if (call !== undefined) return call.method === "resume" ? controller.resume() : controller[call.method](call.ms);
        }
        """;

    /// <summary>
    /// Upstream's <c>CLOCK_REPLAY</c> (<c>packages/web/src/chromium/page.ts</c>): replays one logged clock call in a new document while
    /// keeping the time before the call, so a document loaded after <c>setFixedTime</c> plus <c>pauseAt</c> starts at the paused time
    /// rather than keeping the earlier fixed time.
    /// </summary>
    public static readonly string Replay = $$"""
        function (call, at) {
          const key = Symbol.for("e2e.clockReplay");
          let replay = globalThis[key];
          if (replay === undefined) {
            const NativeDate = Date;
            replay = { realNow: "__pwClock" in globalThis ? undefined : () => NativeDate.now(), at: undefined, ahead: 0, paused: false };
            Object.defineProperty(globalThis, key, { value: replay });
          }
          if (!("__pwClock" in globalThis)) ({{Control}})(undefined);
          const controller = globalThis.__pwClock.controller;
          try {
            if (!replay.paused && replay.at !== undefined) controller.shift(Math.max(0, at - replay.at) - replay.ahead);
            replay.ahead = 0;
            replay.at = at;
            if (call.method === "resume") {
              controller.resume();
              replay.paused = false;
            } else {
              if (call.method === "pauseAt") controller.setFixedTime(call.ms);
              controller[call.method](call.ms)?.catch(() => {});
              if (call.method === "pauseAt") {
                controller.setSystemTime(call.ms);
                replay.paused = true;
              }
              if (call.method === "install") replay.paused = false;
            }
            if (!replay.paused && replay.realNow !== undefined) {
              replay.ahead = Math.max(0, replay.realNow() - at);
              controller.shift(replay.ahead);
            }
          } catch {}
        }
        """;
}
