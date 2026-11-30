// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// What an executor does about the keys its agent signs in with. The run redacts the provider keys it finds in the environment on its own;
/// these are for an executor that knows of others, or that cuts or keeps text before the run sees it. Upstream's <c>agent/provider-keys.ts</c>.
/// </summary>
public static class ProviderKeys
{
    /// <summary>
    /// Makes every ledger in the process redact <paramref name="value"/> as <c>&lt;secret:name&gt;</c> from now on: a key a model provider or an
    /// agent signs in with, which is not a secret of the app. Trimmed, as a provider reads it. A value shorter than 20 or longer than 8192
    /// characters is left alone, as is a null one (an unset variable). <paramref name="name"/> is what the marker shows: letters, digits,
    /// <c>_</c>, <c>.</c>, and <c>-</c>. Upstream's <c>registerProviderKey</c>.
    /// </summary>
    public static void RegisterProviderKey(string name, string? value) => Secrecy.RegisterProviderKey(name, value);

    /// <summary>Registers the provider keys <paramref name="env"/> holds, under their variable names. Upstream's <c>registerProviderKeys</c>.</summary>
    public static void RegisterProviderKeys(IReadOnlyDictionary<string, string?> env) =>
        Secrecy.RegisterProviderKeys(env);

    /// <summary>
    /// <paramref name="text"/> with every provider key the process knows replaced by its marker, and nothing else: no value a test or a session
    /// learned, which a text built outside any one test may hold by chance. Upstream's <c>redactProviderKeys</c>.
    /// </summary>
    public static string RedactProviderKeys(string text) => Secrecy.RedactProviderKeys(text);

    /// <summary>
    /// <paramref name="text"/> with every secret and provider key the process knows replaced by its <c>&lt;secret:name&gt;</c> marker. The run
    /// redacts whatever an executor returns; an executor calls this first on text it cuts short, since half a value is no longer a match, and
    /// on text it keeps somewhere the run never reads. Upstream's <c>redactSecrets</c>.
    /// </summary>
    public static string RedactSecrets(string text) => OpenSession.Redact(text);

    /// <summary>
    /// <paramref name="text"/> redacted for the step <paramref name="context"/> runs: the run's secrets, the values this test learned, and every
    /// provider key known now, but no value an earlier test learned, which text no test built (a prompt with an executor's own <c>System</c>)
    /// may hold by chance. Call it last, right before the text leaves, so a key the agent's start made known is caught too. With a context
    /// the run did not build, provider keys only. Upstream's <c>redactStepText</c>.
    /// </summary>
    public static string RedactStepText(StepExecutorContext context, string text)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Host?.Scope.Redactor.Redact(text) ?? Secrecy.RedactProviderKeys(text);
    }
}
