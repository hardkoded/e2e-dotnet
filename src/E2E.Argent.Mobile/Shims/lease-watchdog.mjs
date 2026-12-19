// Lease watchdog: started detached, in its own process group, for every Argent lease. All of a
// lease's teardown runs in the e2e process, so a SIGKILL or crash of that process would leave the
// cloud machine held, the argent-cloud and agent-device daemons running and the lease directory
// behind (or let a pending `argent-cloud acquire` take a machine for a dead run). When the owner
// dies before releasing, or its release could not log out, this does what release does. A
// released lease has no directory, and then this exits without doing anything. The API key comes
// in the environment, as for every argent-cloud call.
//
// Upstream's lease-watchdog.ts, with the parts of cloud.ts and teardown.ts it uses (logout, stopSession,
// registeredDaemon, reap, shimRunning, identify, alive): the .NET port runs it as this script, since a
// process that must outlive the test host cannot be a thread of it.
import { execFile, spawn } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { appendFile, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { promisify } from 'node:util';

const exec = promisify(execFile);
const env = process.env;
const dir = env.ARGENT_LEASE_DIR;
const owner = Number(env.ARGENT_LEASE_OWNER);
// The owner's start time, as the provider read it: a process that later gets its pid has another one.
const ownerStart = env.ARGENT_LEASE_OWNER_START;
const UNRELEASED = 'unreleased';

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const isRecord = (value) => typeof value === 'object' && value !== null && !Array.isArray(value);

/** Whether the owner still runs. A start time that cannot be read now (no `ps`) is no sign that it exited. */
async function ownerAlive() {
  if (!alive(owner)) return false;
  const now = ownerStart ? (await identify(owner))?.start : undefined;
  return now === undefined || now === ownerStart;
}

if (dir !== undefined && Number.isInteger(owner)) {
  while (existsSync(dir) && !existsSync(path.join(dir, UNRELEASED)) && await ownerAlive()) await sleep(1000);
  if (existsSync(dir)) await takeOver(dir);
}

async function takeOver(lease) {
  // The lease's link to the client, named argent-cloud so that it runs argent-cloud's commands.
  const bin = path.join(lease, 'argent-cloud');
  // The daemon never idles out in a lease; the runner it started exits with it.
  const daemon = await registeredDaemon(path.join(lease, 'state'));
  if (daemon !== undefined) await reap(daemon, 0);
  // The runner's xcodebuild shim tears its tunnel down through the session's daemon, and an argent-cloud
  // call after `daemon stop` would start another one: wait while the shim or its janitor still runs.
  for (const deadline = Date.now() + 10_000; Date.now() < deadline && await shimRunning(lease);) await sleep(250);
  // As release: from here on the shim's teardown makes no argent-cloud call.
  await writeFile(path.join(lease, 'released'), '').catch(() => {});
  let loggedOut = false;
  for (let attempt = 1; attempt <= 3 && !loggedOut; attempt++) {
    if (attempt > 1) await sleep(2000);
    loggedOut = await argentCloud(bin, ['logout'], 70_000).then(() => true, () => false);
  }
  if (!loggedOut && env.ARGENT_SHIM_LOG) {
    await appendFile(env.ARGENT_SHIM_LOG, `${new Date().toISOString()} lease-watchdog: argent-cloud logout failed 3 times; session ${env.ARGENT_CLOUD_SESSION} may still hold a machine; lease directory ${lease} kept\n`).catch(() => {});
  }
  // Stops the session's daemon, which logout leaves running, and removes its socket.
  await argentCloud(bin, ['daemon', 'stop'], 10_000).catch(() => {});
  await rm(path.join(env.HOME || '/tmp', `.sim-remote-daemon-${env.ARGENT_CLOUD_SESSION}.sock`), { force: true }).catch(() => {});
  // As release: kept when logout failed, as a sign that the session may still hold a machine.
  if (loggedOut) await rm(lease, { recursive: true, force: true });
}

/** Runs the client, stopped by SIGTERM and then SIGKILL 5 s later once `timeout` has passed; settles once it has exited. */
function argentCloud(bin, args, timeout) {
  return new Promise((resolve, reject) => {
    const child = spawn(bin, args, { env, stdio: 'ignore' });
    let failure;
    let escalation;
    const timer = setTimeout(() => {
      failure = new Error(`timed out after ${timeout / 1000} s`);
      child.kill('SIGTERM');
      escalation = setTimeout(() => child.kill('SIGKILL'), 5000);
    }, timeout);
    const settle = (error) => {
      clearTimeout(timer);
      clearTimeout(escalation);
      error === undefined ? resolve() : reject(error);
    };
    child.on('error', (error) => { if (child.pid === undefined) settle(error); else failure ??= error; });
    child.on('close', (code, killed) => settle(failure ?? (code === 0 ? undefined : new Error(`exited with ${code ?? killed}`))));
  });
}

async function registeredDaemon(stateDir) {
  for (const deadline = Date.now() + 5000; daemonPid(stateDir) === undefined && existsSync(stateDir) && Date.now() < deadline;) await sleep(200);
  const pid = daemonPid(stateDir);
  if (pid === undefined) return undefined;
  const identity = await identify(pid);
  if (identity === undefined || !await startedFor(pid, stateDir)) return undefined;
  const read = identity.group === pid ? await members(pid) : [];
  if (!await same(pid, identity)) return undefined;
  return { pid, identity, others: read };
}

async function reap({ pid, identity, others }, graceMs) {
  if (!await exited(pid, graceMs) && await same(pid, identity)) {
    try { process.kill(pid, 'SIGTERM'); } catch { /* gone meanwhile */ }
    if (!await exited(pid, 5000) && await same(pid, identity)) try { process.kill(pid, 'SIGKILL'); } catch { /* gone meanwhile */ }
  }
  if (identity.group !== pid) return;
  const ours = async () => (await Promise.all([[pid, identity], ...others].map(([member, then]) => same(member, then)))).includes(true);
  if (!await ours()) return;
  // SIGINT first: a recorder then stops its remote recording, which would otherwise keep the simulator busy.
  try { process.kill(-pid, 'SIGINT'); } catch { return; }
  if (!await exited(-pid, 5000) && await ours()) try { process.kill(-pid, 'SIGKILL'); } catch { /* gone meanwhile */ }
}

async function shimRunning(directory) {
  for (const entry of (await readdir(directory).catch(() => [])).filter((name) => name.startsWith('argent-xcodebuild-'))) {
    const state = await readFile(path.join(directory, entry, 'state.json'), 'utf8').then(JSON.parse).catch(() => undefined);
    for (const pid of isRecord(state) ? [state.pid, state.janitor] : []) {
      if (typeof pid === 'number' && alive(pid)) return true;
    }
  }
  return false;
}

async function identify(pid) {
  try {
    if (process.platform === 'linux') {
      const fields = procStat(await readFile(`/proc/${pid}/stat`, 'utf8'));
      if (fields[0] === 'Z') return undefined;
      return { group: Number(fields[2]), start: fields[19] ?? '', command: (await readFile(`/proc/${pid}/cmdline`, 'utf8')).replaceAll('\0', ' ') };
    }
    // In the C locale, lstart is always 24 characters: "Fri Dec  4 12:39:54 2026".
    const { stdout } = await exec('ps', ['-o', 'pgid=,lstart=,command=', '-p', String(pid)], { env: { ...process.env, LC_ALL: 'C' } });
    const match = /^\s*(\d+)\s+(.{24})\s+(.*)$/s.exec(stdout);
    return match ? { group: Number(match[1]), start: match[2], command: match[3] } : undefined;
  } catch {
    return undefined;
  }
}

function alive(pid) {
  try {
    process.kill(pid, 0);
  } catch {
    return false;
  }
  if (pid <= 0 || process.platform !== 'linux') return true;
  try {
    return procStat(readFileSync(`/proc/${pid}/stat`, 'utf8'))[0] !== 'Z';
  } catch {
    return true;
  }
}

function procStat(stat) {
  return stat.slice(stat.lastIndexOf(')') + 2).split(' ');
}

async function startedFor(pid, stateDir) {
  const variable = `AGENT_DEVICE_STATE_DIR=${stateDir}`;
  try {
    if (process.platform === 'linux') return (await readFile(`/proc/${pid}/environ`, 'utf8')).split('\0').includes(variable);
    const { stdout } = await exec('ps', ['-ww', '-E', '-o', 'command=', '-p', String(pid)], { env: { ...process.env, LC_ALL: 'C' } });
    return ` ${stdout.trim()} `.includes(` ${variable} `);
  } catch {
    return false;
  }
}

async function members(group) {
  try {
    if (process.platform === 'linux') {
      const found = [];
      for (const entry of await readdir('/proc')) {
        const pid = Number(entry);
        if (!Number.isInteger(pid) || pid === group) continue;
        try {
          const fields = procStat(await readFile(`/proc/${pid}/stat`, 'utf8'));
          if (Number(fields[2]) === group) found.push([pid, { group, start: fields[19] ?? '' }]);
        } catch { /* exited meanwhile */ }
      }
      return found;
    }
    const { stdout } = await exec('ps', ['-A', '-o', 'pid=,pgid=,lstart='], { env: { ...process.env, LC_ALL: 'C' } });
    return stdout.split('\n').flatMap((line) => {
      const match = /^\s*(\d+)\s+(\d+)\s+(.{24})/.exec(line);
      return match && Number(match[2]) === group && Number(match[1]) !== group ? [[Number(match[1]), { group, start: match[3] }]] : [];
    });
  } catch {
    return [];
  }
}

async function same(pid, then) {
  const now = await identify(pid);
  return now?.start === then.start && now.group === then.group;
}

function daemonPid(stateDir) {
  try {
    const info = JSON.parse(readFileSync(path.join(stateDir, 'daemon.json'), 'utf8'));
    return isRecord(info) && typeof info.pid === 'number' ? info.pid : undefined;
  } catch {
    return undefined;
  }
}

async function exited(pid, withinMs) {
  for (const deadline = Date.now() + withinMs; ; await sleep(200)) {
    if (!alive(pid)) return true;
    if (Date.now() >= deadline) return false;
  }
}
