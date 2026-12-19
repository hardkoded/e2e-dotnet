// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

// The provider runs on macOS and Linux only: its shims are POSIX shell scripts and argent-cloud has no Windows build.
[assembly: UnsupportedOSPlatform("windows")]
