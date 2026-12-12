// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace DesktopTestbed.Windows.E2ETests.Fixtures;

/// <summary>.NET-only: what Slopwatch reads to accept a deliberate breach of one of its rules, with the reason for it.</summary>
/// <param name="ruleId">The rule, such as <c>SW004</c>.</param>
/// <param name="justification">Why the breach is meant.</param>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SlopwatchSuppressAttribute(string ruleId, string justification) : Attribute
{
    public string RuleId => ruleId;

    public string Justification => justification;
}
