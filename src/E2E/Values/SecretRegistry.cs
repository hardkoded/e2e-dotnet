// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// The accounts and secrets <see cref="Credentials.User"/> and <see cref="Secrets.Current"/> resolve against while a session or a service
/// runs (upstream's <c>SecretRegistry</c> and <c>holdSecretRegistry</c>, <c>secrets.ts</c>; a <see cref="Secrets"/> carries both halves). Several sessions may hold one at once: releasing one leaves
/// the newest registry still held, and releasing the last clears it. Upstream's <c>live</c> option is not ported: every session of the
/// run holds the same config's accounts.
/// </summary>
internal static class SecretRegistry
{
    private static readonly Lock Gate = new();
    private static readonly List<Secrets> Holds = [];

    /// <summary>Installs <paramref name="registry"/> until the returned release is disposed.</summary>
    public static IDisposable Hold(Secrets registry)
    {
        lock (Gate)
        {
            Holds.Add(registry);
        }

        return new Release(registry);
    }

    /// <summary>Installs <paramref name="credentials"/> alone, with no secrets, until the returned release is disposed.</summary>
    public static IDisposable Hold(IReadOnlyDictionary<string, ResolvedCredential> credentials) =>
        Hold(
            new Secrets(new Dictionary<string, Secret>(StringComparer.Ordinal), credentials)
        );

    /// <summary>The newest registry held, or null when none is held.</summary>
    public static Secrets? Current()
    {
        lock (Gate)
        {
            return Holds.Count > 0 ? Holds[^1] : null;
        }
    }

    /// <summary>The named account of the newest registry held, or null when none is held or it has no such account.</summary>
    public static ResolvedCredential? Credential(string name)
    {
        return Current()?.Credential(name);
    }

    private sealed class Release(Secrets registry) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            lock (Gate)
            {
                var index = Holds.LastIndexOf(registry);
                if (index >= 0)
                {
                    Holds.RemoveAt(index);
                }
            }
        }
    }
}
