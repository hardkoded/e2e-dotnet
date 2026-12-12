// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.DomConformance;

namespace E2E.Tests.Goldens;

/// <summary><c>describe('electron')</c> of upstream's <c>goldens.test.ts</c>: the Electron intake, compared with the reference's reads.</summary>
// Like every Electron test, it needs a display (xvfb on a headless host) and an installed Electron, so CI leaves it to the real-model run.
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection(BrowserCollection.Name)]
public sealed class ElectronTests(ElectronFixture fixture)
    : ComparedIntakeGoldensTests(fixture),
        IClassFixture<ElectronFixture>;
