// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using E2E.Engine;

namespace E2E;

/// <summary>
/// What a storage Blob carries besides its bytes, in this process: the secrets its session knew, whose engine and app
/// read it, and when it expires. Kept by the Blob object itself, so the same Blob passed on restores with all three,
/// and bytes reloaded from disk carry none. Upstream's <c>run/storage-blob.ts</c>.
/// </summary>
internal static class StorageBlob
{
    private sealed record StorageFacts(
        IReadOnlyList<(string Name, string Value)> Secrets,
        string Identity,
        string? ExpiresAt
    );

    private static readonly ConditionalWeakTable<Blob, StorageFacts> Facts = new();

    /// <summary>
    /// Remembers, on the Blob <c>context.storage.get()</c> read, the secrets its session knew and when the storage
    /// expires (upstream's <c>rememberStorage</c>).
    /// </summary>
    public static void RememberStorage(
        Blob storage,
        IReadOnlyList<(string Name, string Value)> secrets,
        string identity,
        string? expiresAt
    )
    {
        ArgumentNullException.ThrowIfNull(storage);
        Facts.AddOrUpdate(storage, new StorageFacts(secrets, identity, expiresAt));
    }

    /// <summary>
    /// The secrets <paramref name="storage"/> restores with, after refusing a Blob read on another engine, engine
    /// version, or app (<c>SESSION_MISMATCH</c>) or one past its expiry (<c>SESSION_EXPIRED</c>). A Blob no context read
    /// in this process, such as one loaded from disk, carries no facts: it restores with no secrets, unchecked.
    /// Upstream's <c>restorableStorage</c>.
    /// </summary>
    /// <param name="api">The call restoring, as the refusal names it.</param>
    /// <param name="storage">The Blob to restore.</param>
    /// <param name="identity">Whose storage the restoring context runs on (<see cref="Sessions.StorageIdentity"/>).</param>
    /// <param name="targetName">The restoring target's name, as the mismatch names it.</param>
    /// <param name="clock">The wall clock expiry reads; the system clock by default (.NET-only: upstream reads <c>Date.now</c>).</param>
    public static IReadOnlyList<(string Name, string Value)> RestorableStorage(
        string api,
        Blob storage,
        string identity,
        string targetName,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(storage);
        if (!Facts.TryGetValue(storage, out var facts))
        {
            return [];
        }

        if (!string.Equals(facts.Identity, identity, StringComparison.Ordinal))
        {
            throw new ConfigurationException(
                "SESSION_MISMATCH",
                $"{api} storage was read on another engine, engine version, or app than target \"{targetName}\" runs; restore it into a context of the same engine version and app"
            );
        }

        if (
            facts.ExpiresAt is { } expiresAt
            && DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture, out var expiry)
            && expiry <= (clock ?? TimeProvider.System).GetUtcNow()
        )
        {
            throw new ConfigurationException(
                "SESSION_EXPIRED",
                $"{api} storage expired at {expiresAt}; read it again with context.storage.get()"
            );
        }

        return facts.Secrets;
    }

    /// <summary>
    /// The saved session <paramref name="storage"/> restores, with its facts checked (upstream's <c>restoredStorage</c>).
    /// Checked again as the engine restores it, upstream's <c>check</c>: a Blob that expires between the opening's check
    /// and the restore is refused there too, by <see cref="RestorableStorage"/> on the same Blob.
    /// </summary>
    public static async Task<SavedSession> RestoredStorageAsync(
        string api,
        Blob storage,
        string identity,
        string targetName,
        CancellationToken cancellationToken = default,
        TimeProvider? clock = null
    )
    {
        var secrets = RestorableStorage(api, storage, identity, targetName, clock);
        var data = await storage.ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var expiresAt = Facts.TryGetValue(storage, out var facts) ? facts.ExpiresAt : null;
        return new SavedSession(new EngineStorageData(data, expiresAt), secrets)
        {
            Check = () => RestorableStorage(api, storage, identity, targetName, clock),
        };
    }
}
