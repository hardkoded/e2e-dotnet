// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Xunit;

// .NET-only: vitest runs the integration files one at a time in one worker; real Electron apps launched side by side starve each other of time
// and make the pixel tests flaky, so the suite runs one test at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
