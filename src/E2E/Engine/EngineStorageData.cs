// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Persisted storage (upstream's <c>EngineStorageData</c>, <c>engine/index.ts</c>): opaque bytes an engine can save from a session and
/// restore into another. The harness encrypts the bytes at rest; the run's session store binds them to the engine, its version, the
/// platform, and the app. <paramref name="Data"/> is a <see cref="Engine.Blob"/> the harness never inspects: <c>context.storage.get()</c>
/// hands it to a program, and <c>storage.set()</c> and <c>launch({ storage })</c> give it back to the engine.
/// <paramref name="ExpiresAt"/> is an ISO-8601 time from which the storage is known to be invalid, when the engine declares one.
/// </summary>
public sealed record EngineStorageData(Engine.Blob Data, string? ExpiresAt = null);
