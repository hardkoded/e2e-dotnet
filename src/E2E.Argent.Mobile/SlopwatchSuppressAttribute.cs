// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile;

/// <summary>Marks a member whose empty or silent catch is meant, for the repo's slopwatch check. .NET-only.</summary>
/// <param name="ruleId">The slopwatch rule the member breaches.</param>
/// <param name="justification">Why the breach is meant.</param>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor)]
internal sealed class SlopwatchSuppressAttribute(string ruleId, string justification) : Attribute
{
    public string RuleId => ruleId;

    public string Justification => justification;
}
