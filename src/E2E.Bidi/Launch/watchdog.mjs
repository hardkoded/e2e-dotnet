// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

/**
 * Ends a browser its worker can no longer end. Port of upstream's `packages/bidi/src/launch/watchdog.ts` (its `watch`; `startWatchdog` is
 * `Watchdog.cs`). The browser leads a process group of its own and is driven over a debugging port, so nothing ties its life to the worker's.
 * This process holds a pipe from the worker on its stdin instead. When the pipe closes without a word, the worker is gone: it kills the
 * browser's process group and removes the profile. It imports nothing but Node's own modules.
 */

import { spawnSync } from 'node:child_process';
import { readFileSync, rmSync } from 'node:fs';

/** Said by the worker once it closed the browser and removed the profile: nothing is left to do. */
const RELEASED = 'released';
/** Said by the worker when the browser exited on its own: its process id may name another process later, so only the profile is left to remove. */
const EXITED = 'exited';

/**
 * When the process `pid` started, or undefined when no such process runs or its start cannot be read (on Windows, or with no `ps`).
 * Two reads that agree name the same process: a process id another process took over has another start time.
 */
function startedAt(pid) {
  if (process.platform === 'win32') return undefined;
  if (process.platform === 'linux') {
    try {
      // The fields after the command's closing parenthesis; the start time is the stat file's 22nd field.
      const stat = readFileSync(`/proc/${pid}/stat`, 'utf8');
      return stat.slice(stat.lastIndexOf(')') + 2).split(' ')[19];
    } catch {
      return undefined;
    }
  }
  const answer = spawnSync('ps', ['-o', 'lstart=', '-p', String(pid)], { encoding: 'utf8' });
  const started = answer.status === 0 ? answer.stdout.trim() : '';
  return started === '' ? undefined : started;
}

/**
 * Kills the browser's process group (on Windows, its process tree). The group is the browser's while any process in it lives: its id
 * names no other process until the whole group is gone. So the group's leader is never killed alone.
 */
function killGroup(pid) {
  if (process.platform === 'win32') {
    spawnSync('taskkill', ['/PID', String(pid), '/T', '/F'], { stdio: 'ignore', windowsHide: true });
    return;
  }
  try {
    process.kill(-pid, 'SIGKILL');
  } catch {
    // No process of the group is left.
  }
}

/** Waits on stdin, then cleans up after a worker that went away without releasing the browser. */
function watch(pid, profile) {
  // Read first, while the browser that was just spawned is surely the process at `pid`.
  const browserStarted = startedAt(pid);
  let released = false;
  let exited = false;
  let heard = '';
  process.stdin.setEncoding('utf8');
  process.stdin.on('data', (chunk) => {
    heard += chunk;
    const lines = heard.split('\n');
    heard = lines.pop() ?? '';
    for (const line of lines) {
      if (line === RELEASED) released = true;
      if (line === EXITED) exited = true;
    }
  });
  let done = false;
  const finish = () => {
    if (done) return;
    done = true;
    if (!released) {
      // The group is killed unless another process, one with another start time, took the browser's id: then its group may be that
      // process's. A start time that cannot be read is no evidence of a takeover.
      const now = startedAt(pid);
      const takenOver = browserStarted !== undefined && now !== undefined && now !== browserStarted;
      if (!exited && !takenOver) killGroup(pid);
      // The browser's helpers can hold files for a moment after the kill.
      rmSync(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 });
    }
    process.exit(0);
  };
  process.stdin.once('end', finish);
  process.stdin.once('error', finish);
  process.stdin.resume();
}

const pid = Number(process.argv[2]);
const profile = process.argv[3];
if (!Number.isInteger(pid) || pid <= 0 || profile === undefined || profile === '') process.exit(2);
watch(pid, profile);
