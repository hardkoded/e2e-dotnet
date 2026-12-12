// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

/**
 * The `chromium-bidi` mapper in a process of its own. Port of upstream's `packages/bidi/src/launch/mapper-process.ts`: connects to the CDP
 * WebSocket URL named on its command line and speaks BiDi over stdio, one JSON message per line. The engine spawns it, as chromedriver hosts
 * the same mapper, so a fault inside the mapper (an unhandled CDP rejection when a tab closes mid-attach) stays in this process instead of
 * failing the test worker. It exits when stdin closes or the CDP connection drops. .NET-only: Node's global `WebSocket` stands in for the
 * `ws` package, and `chromium-bidi` is bundled into this file (`bundle/build.mjs` makes `mapper-process.bundle.mjs`, which `MapperProcess.EntryPath` runs).
 */

import { createInterface } from 'node:readline';

/** First line on stdout once the mapper serves, so the parent knows it can send. */
const MAPPER_READY = '{"e2e":"ready"}';

/** The rejection the mapper leaves unhandled when a tab closes while its auto-attach is in flight; nothing waits on that call. */
function isCloseRace(reason) {
  return reason instanceof Error && reason.constructor.name === 'CloseError';
}

/** `DisposableStack`, which the mapper constructs and Node 22 lacks. Only `defer` and `dispose`; installed only where the runtime has none. */
function installDisposableStack() {
  if ('DisposableStack' in globalThis) return;
  class DisposableStackPolyfill {
    #disposed = false;
    #cleanups = [];

    defer(onDispose) {
      this.#cleanups.push(onDispose);
    }

    dispose() {
      if (this.#disposed) return;
      this.#disposed = true;
      for (const cleanup of this.#cleanups.toReversed()) {
        try {
          cleanup();
        } catch {
          // One cleanup's failure does not keep the others from running.
        }
      }
      this.#cleanups = [];
    }
  }
  Object.defineProperty(globalThis, 'DisposableStack', { value: DisposableStackPolyfill, writable: true, configurable: true });
}

/** Opens the WebSocket at `url`. */
function openSocket(url) {
  return new Promise((resolve, reject) => {
    const socket = new WebSocket(url);
    socket.addEventListener('open', () => resolve(socket), { once: true });
    socket.addEventListener('error', () => reject(new Error(`the WebSocket at ${url} failed to open`)), { once: true });
  });
}

/**
 * Hands the browser's messages on one task apiece, in order, and runs `closed` after the last. The mapper is written for a tab, where each
 * CDP message arrives in a task of its own and what a message starts runs before the next.
 */
function inTasks(socket, deliver, closed) {
  const waiting = [];
  const next = () => {
    const message = waiting.shift();
    if (message === undefined) return;
    if (waiting.length > 0) setImmediate(next);
    if (typeof message === 'string') deliver(message);
    else closed(message.code, message.reason);
  };
  const queue = (item) => {
    if (waiting.push(item) === 1) setImmediate(next);
  };
  socket.addEventListener('message', (event) => queue(String(event.data)));
  socket.addEventListener('close', (event) => queue({ code: event.code, reason: event.reason ?? '' }));
}

/** Serves the CDP target at `cdpUrl` until the parent or the browser goes away. */
async function serve(cdpUrl) {
  installDisposableStack();
  process.on('unhandledRejection', (reason) => {
    if (isCloseRace(reason)) return;
    process.stderr.write(`chromium-bidi: ${reason instanceof Error ? (reason.stack ?? reason.message) : String(reason)}\n`);
    process.exit(1);
  });
  const lines = createInterface({ input: process.stdin });
  const queued = [];
  let toMapper;
  lines.on('line', (line) => {
    if (toMapper === undefined) queued.push(line);
    else toMapper(line);
  });
  lines.on('close', () => {
    process.stderr.write('chromium-bidi: the engine closed the BiDi connection\n');
    process.exit(0);
  });
  const [{ BidiServer }, { MapperCdpConnection }, socket] = await Promise.all([
    import('chromium-bidi/out/Default/gen/src/bidiMapper/BidiMapper.js'),
    import('chromium-bidi/out/Default/gen/src/cdp/CdpConnection.js'),
    openSocket(cdpUrl),
  ]);
  socket.addEventListener('error', () => {
    process.stderr.write('chromium-bidi: the CDP connection failed\n');
    process.exit(1);
  });
  let readCdp = () => undefined;
  // Set when the mapper closes the DevTools connection itself, with where it did, so the exit names the side that closed it.
  let closedBy;
  inTasks(
    socket,
    (message) => readCdp(message),
    (code, reason) => {
      const how = `(WebSocket close ${String(code)}${reason === '' ? '' : ` ${reason}`})`;
      process.stderr.write(closedBy === undefined ? `chromium-bidi: the browser closed its DevTools connection ${how}\n` : `chromium-bidi: the mapper closed the DevTools connection ${how}: ${closedBy}\n`);
      process.exit(0);
    },
  );
  const cdpConnection = new MapperCdpConnection({
    setOnMessage: (handler) => {
      readCdp = (message) => void handler(message);
    },
    sendMessage: (message) => socket.send(message),
    close: () => {
      closedBy ??= (new Error('closed here').stack ?? '').split('\n').slice(1, 6).map((line) => line.trim()).join(' < ');
      socket.close();
    },
  });
  const browserClient = await cdpConnection.createBrowserSession();
  let deliver = () => undefined;
  await BidiServer.createAndStart(
    {
      setOnMessage: (handler) => {
        deliver = (command) => void handler(JSON.parse(command));
      },
      sendMessage: (message) => {
        process.stdout.write(`${JSON.stringify(message)}\n`);
      },
      close: () => undefined,
    },
    cdpConnection,
    browserClient,
    '',
  );
  toMapper = deliver;
  for (const line of queued.splice(0)) deliver(line);
  process.stdout.write(`${MAPPER_READY}\n`);
}

const cdpUrl = process.argv[2];
if (cdpUrl === undefined) {
  process.stderr.write('chromium-bidi: no CDP URL given\n');
  process.exit(2);
}
serve(cdpUrl).catch((cause) => {
  process.stderr.write(`${cause instanceof Error ? cause.message : String(cause)}\n`);
  process.exit(1);
});
