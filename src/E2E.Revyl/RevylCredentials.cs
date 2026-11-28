// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Revyl;

/// <summary><c>REVYL_API_KEY</c>, and <c>REVYL_API_URL</c> when the run overrides it (upstream <c>RevylCredentials</c>).</summary>
internal sealed record RevylCredentials(string ApiKey, string? ApiUrl)
{
    private const string RevylApiKey = "REVYL_API_KEY";

    private const string RevylApiUrl = "REVYL_API_URL";

    /// <summary>Reads the credentials from the run's environment; throws when the key is unset or blank (upstream <c>revylCredentials</c>).</summary>
    public static RevylCredentials From(IReadOnlyDictionary<string, string?> env)
    {
        var apiKey = EnvValue(env, RevylApiKey)
            ?? throw new InvalidOperationException(
                $"{RevylApiKey} is not set; set it to a Revyl API key in the environment the tests start in"
            );
        return new RevylCredentials(apiKey, EnvValue(env, RevylApiUrl));
    }

    /// <summary>A non-empty variable from the run's environment, trimmed, or null.</summary>
    private static string? EnvValue(IReadOnlyDictionary<string, string?> env, string name) =>
        env.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
