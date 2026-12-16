// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// A context's persisted storage, as one opaque <see cref="Blob"/> a context of the same engine and app restores.
/// Upstream's <c>ContextStorage</c> (<c>types/context.ts</c>), which only a context <c>launch()</c> opened carries.
/// </summary>
public sealed class ContextStorage
{
    private readonly E2ESession _session;
    private readonly string _identity;
    private readonly string _targetName;
    private readonly string _engineName;

    internal ContextStorage(E2ESession session, string identity, string targetName, string engineName)
    {
        _session = session;
        _identity = identity;
        _targetName = targetName;
        _engineName = engineName;
    }

    /// <summary>
    /// Reads the storage: cookies and local storage on a browser. The Blob holds credentials in plaintext: keep it out
    /// of logs and version control. Fails with <c>UNSUPPORTED_CAPABILITY</c> on an engine with no storage capability.
    /// </summary>
    public Task<Blob> GetAsync(CancellationToken cancellationToken = default) =>
        OpeningRedaction.RedactOpening(() => _session.RunStorageStepAsync("context.storage.get", async () =>
            {
                Capability("context.storage.get");
                var saved = await _session.CaptureStateAsync(cancellationToken).ConfigureAwait(false);
                var blob = Blob.FromBytes(saved.State.Data);
                StorageBlob.RememberStorage(blob, _session.LedgerEntries(), _identity, saved.State.ExpiresAt);
                return blob;
            }));

    /// <summary>
    /// Replaces the whole storage with a Blob <see cref="GetAsync"/> returned, refusing one read on another engine,
    /// engine version, or app (<c>SESSION_MISMATCH</c>) or past its expiry (<c>SESSION_EXPIRED</c>). Open the app again
    /// with <c>App.OpenAsync()</c> to load it.
    /// </summary>
    public Task SetAsync(Blob storage, CancellationToken cancellationToken = default) =>
        OpeningRedaction.RedactOpening<bool>(async () =>
        {
            await _session
                .RunStorageStepAsync("context.storage.set", async () =>
                {
                    if (storage is null)
                    {
                        throw new TestException(
                            "INVALID_ARGUMENT",
                            "context.storage.set() takes the Blob context.storage.get() returned"
                        );
                    }

                    // Before the engine has the Blob: its facts are checked, and its secrets are adopted by the restore below.
                    var saved = await StorageBlob
                        .RestoredStorageAsync(
                            "context.storage.set()",
                            storage,
                            _identity,
                            _targetName,
                            cancellationToken,
                            _session.Clock
                        )
                        .ConfigureAwait(false);
                    Capability("context.storage.set");
                    await _session.RestoreStateAsync(saved, cancellationToken).ConfigureAwait(false);
                })
                .ConfigureAwait(false);
            return true;
        });

    /// <summary>Clears the storage. Open the app again with <c>App.OpenAsync()</c>.</summary>
    public Task ClearAsync(CancellationToken cancellationToken = default) =>
        OpeningRedaction.RedactOpening<bool>(async () =>
        {
            await _session
                .RunStorageStepAsync("context.storage.clear", () => _session.ResetStorageAsync(cancellationToken))
                .ConfigureAwait(false);
            return true;
        });

    /// <summary>The engine's storage capability, or <c>UNSUPPORTED_CAPABILITY</c> naming <paramref name="api"/>.</summary>
    private void Capability(string api)
    {
        if (!_session.HasStorageCapability)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"{api}() cannot run on target \"{_targetName}\": engine {_engineName} has no storage capability"
            );
        }
    }
}
