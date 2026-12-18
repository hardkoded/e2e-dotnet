// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.DomConformance;

/// <summary>
/// Every intake the suite reads the pages through (upstream's <c>INTAKES</c> of <c>intakes.ts</c>). The first is the reference: its
/// semantics are the golden files, and every other intake is listed by how it differs from them. A new engine is one more entry. Upstream
/// has no BiDi intake, so the port has none either (#3784).
/// </summary>
public static class Intakes
{
    public static readonly IIntake Reference = new WebIntake();

    public static readonly IIntake Electron = new ElectronIntake();

    public static readonly IReadOnlyList<IIntake> All = [Reference, Electron];
}
