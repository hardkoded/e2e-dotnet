// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Revyl;

/// <summary><c>REVYL_API_KEY</c>, and <c>REVYL_API_URL</c> when the run overrides it (upstream <c>RevylCredentials</c>).</summary>
internal sealed record RevylCredentials(string ApiKey, string? ApiUrl)
{
    private const string RevylApiKey = "REVYL_API_KEY";

    private const string RevylApiUrl = "REVYL_API_URL";

    /// <summary>The API key is a secret: a record would print it. (.NET-only: a TypeScript object prints nothing by itself.)</summary>
    public override string ToString() => $"RevylCredentials {{ ApiKey = *****, ApiUrl = {ApiUrl} }}";

    /// <summary>Reads the credentials from the run's environment; throws when the key is unset or blank (upstream <c>revylCredentials</c>).</summary>
    public static RevylCredentials From(IReadOnlyDictionary<string, string?> env)
    {
        var apiKey = EnvValue(env, RevylApiKey)
            ?? throw new InvalidOperationException(
                $"{RevylApiKey} is not set; set it to a Revyl API key in the environment the tests start in"
            );
        return new RevylCredentials(apiKey, EnvValue(env, RevylApiUrl));
    }

    /// <summary>The credentials as the variables the plugin reads, set on the daemon's environment (upstream <c>credentialsEnv</c>).</summary>
    public IReadOnlyDictionary<string, string> ToEnvironment() =>
        ApiUrl is null
            ? new Dictionary<string, string> { [RevylApiKey] = ApiKey }
            : new Dictionary<string, string> { [RevylApiKey] = ApiKey, [RevylApiUrl] = ApiUrl };

    /// <summary>A non-empty variable from the run's environment, trimmed, or null.</summary>
    private static string? EnvValue(IReadOnlyDictionary<string, string?> env, string name) =>
        env.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
