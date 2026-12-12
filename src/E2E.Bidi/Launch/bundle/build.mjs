// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

// Bundles ../mapper-process.mjs with the pinned chromium-bidi (and its mitt and zod) into ../mapper-process.bundle.mjs, the one file the
// engine runs, so a Chromium launch installs nothing. .NET-only: upstream resolves chromium-bidi from its node_modules.
import { build } from 'esbuild';
import { fileURLToPath } from 'node:url';

const here = (path) => fileURLToPath(new URL(path, import.meta.url));
await build({
  entryPoints: [here('../mapper-process.mjs')],
  outfile: here('../mapper-process.bundle.mjs'),
  nodePaths: [here('node_modules')],
  bundle: true,
  platform: 'node',
  format: 'esm',
  target: 'node22',
  legalComments: 'none',
  logLevel: 'info',
});
