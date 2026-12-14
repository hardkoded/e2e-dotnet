// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;

namespace MobileBenchmark.E2ETests.CapturedSnapshots;

/// <summary>Upstream's <c>describe('android')</c>.</summary>
public sealed class AndroidTests() : CapturedSnapshotsTests(MobilePlatform.Android);
