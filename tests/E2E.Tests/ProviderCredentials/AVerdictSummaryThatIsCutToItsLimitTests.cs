// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('a verdict summary that is cut to its limit')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class AVerdictSummaryThatIsCutToItsLimitTests : ProviderEnvironment
{
    [Fact]
    public void Is_redacted_before_the_cut_so_a_key_across_the_limit_leaves_no_part_of_itself()
    {
        var key = FakeKey();
        ProviderKeys.RegisterProviderKey("agent.key", key);

        // The key starts 10 characters before the 2000-character limit.
        var summary = $"  {new string('x', 1990)}{key} and more  ";
        var verdict = global::E2E.Agent.ValidateVerdict(
            new StepVerdict(StepVerdictStatus.Failed, summary),
            "probe",
            ProviderKeys.RedactSecrets
        );
        Assert.Equal($"{new string('x', 1990)}<secret:ag", verdict.Summary);
        Assert.DoesNotContain(key[..10], verdict.Summary, StringComparison.Ordinal);
    }
}
