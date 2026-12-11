// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>What a state is bound to (upstream's <c>StateIdentity</c>, <c>core/state.ts</c>): it restores only on a host of the same engine, platform, and app.</summary>
/// <param name="Engine">The engine's name.</param>
/// <param name="Platform">The platform label.</param>
/// <param name="AppIdentity">The digest of the app's identity, as <see cref="Sessions.TargetIdentity(string, string, E2E.Engine.IEngine, ResolvedApp)"/> computes it.</param>
/// <param name="App">The app as a message names it: its URL, bundle id, or declared identity. Null on an imported state, whose document holds the digest alone.</param>
internal sealed record StateIdentity(string Engine, string Platform, string AppIdentity, string? App = null);

/// <summary>The options of <see cref="SessionState.ExportAsync"/> and <see cref="SessionState.ImportAsync"/>: the AES-256-GCM key, 32 bytes the caller keeps. Upstream's <c>SessionStateKeyOptions</c>.</summary>
public sealed record SessionStateKeyOptions
{
    /// <summary>The 32-byte AES-256-GCM key.</summary>
    public required byte[] Key { get; init; }
}

/// <summary>
/// What a session's <c>SaveStateAsync</c> captures (the engine's cookies, storage, or app data), held in memory. Upstream's <c>SessionState</c>
/// (<c>core/state.ts</c>). It leaves the process only encrypted, under a key the caller holds, as a <c>session-state-2</c> document; there is no
/// plaintext export. Pass it to <see cref="Host.NewSessionAsync"/> to start a session from it, on a host of the same engine, platform, and app.
/// </summary>
public sealed class SessionState
{
    private const int KeyBytes = 32;

    private const int IvBytes = 12;

    private const int TagBytes = 16;

    private const string SchemaVersion = "session-state-2";

    // The base64 of 64 MiB, the most ciphertext schema/session-state-v2.schema.json admits: 48 MiB of state, base64 in the payload.
    private const int CiphertextMaxChars = 89_478_488;

    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    // A 12-byte IV and a 16-byte tag in base64, as schema/session-state-v2.schema.json pins them.
    private static readonly Regex IvPattern = new(
        @"^[A-Za-z0-9+/]{16}\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly Regex TagPattern = new(
        @"^[A-Za-z0-9+/]{22}==\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly Regex AppIdentityPattern = new(
        @"^[a-f0-9]{64}\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly Regex TimestampPattern = new(
        @"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3}Z\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly HashSet<string> DocumentKeys =
    [
        "schemaVersion",
        "engine",
        "platform",
        "appIdentity",
        "createdAt",
        "expiresAt",
        "secrecy",
        "state",
    ];

    private static readonly HashSet<string> StateKeys = ["algorithm", "iv", "tag", "ciphertext"];

    private readonly StateIdentity _identity;

    private readonly SavedSession _saved;

    private SessionState(StateIdentity identity, SavedSession saved)
    {
        _identity = identity;
        _saved = saved;
        Engine = identity.Engine;
        Platform = identity.Platform;
    }

    /// <summary>The engine that captured it, by name.</summary>
    public string Engine { get; }

    /// <summary>The platform it was captured on.</summary>
    public string Platform { get; }

    internal StateIdentity Identity => _identity;

    internal SavedSession Saved => _saved;

    /// <summary>
    /// Decrypts a document <see cref="ExportAsync"/> wrote. A document that is not <c>session-state-2</c> (a <c>session-state-1</c> one an
    /// earlier version wrote included), or that fails authentication under the key (a wrong key, an edited byte), is <c>SESSION_INVALID</c>;
    /// an authentic one that expired is <c>SESSION_EXPIRED</c>. Authentication comes first, so an edited <c>expiresAt</c> reads as the edit it is.
    /// </summary>
    public static Task<SessionState> ImportAsync(byte[] data, SessionStateKeyOptions options)
    {
        try
        {
            return Task.FromResult(Import(data, options));
        }
        catch (Exception cause)
        {
            // Async so a bad key or document rejects instead of throwing, as upstream's async import does.
            return Task.FromException<SessionState>(cause);
        }
    }

    /// <summary>
    /// Encrypts the state with the key (AES-256-GCM, 32 bytes) into a <c>session-state-2</c> document, as UTF-8 bytes. The document names the
    /// engine, the platform, a digest of the app, and the names of the secrets in the clear, authenticated; everything the state holds,
    /// secret values included, is in the ciphertext.
    /// </summary>
    public Task<byte[]> ExportAsync(SessionStateKeyOptions options)
    {
        try
        {
            return Task.FromResult(Export(options));
        }
        catch (Exception cause)
        {
            return Task.FromException<byte[]>(cause);
        }
    }

    /// <summary>A state a session just captured. Upstream's <c>SessionState.captured</c>.</summary>
    internal static SessionState Captured(
        StateIdentity identity,
        EngineState state,
        IReadOnlyList<(string Name, string Value)> secrets
    ) => new(identity, new SavedSession(state, secrets));

    /// <summary>
    /// What a host restores from <paramref name="state"/>, checked against the host's own identity: another engine, platform, or app is
    /// <c>SESSION_MISMATCH</c>, an expired state <c>SESSION_EXPIRED</c>. Upstream's <c>restoredStateFor</c>.
    /// </summary>
    internal static SavedSession RestoredStateFor(object? state, StateIdentity host)
    {
        if (state is not SessionState held)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "NewSessionAsync state must be a SessionState from SaveStateAsync() or SessionState.ImportAsync()"
            );
        }

        var identity = held._identity;
        if (
            !string.Equals(identity.Engine, host.Engine, StringComparison.Ordinal)
            || !string.Equals(identity.Platform, host.Platform, StringComparison.Ordinal)
        )
        {
            throw new ConfigurationException(
                "SESSION_MISMATCH",
                $"the session state was saved on engine {identity.Engine} ({identity.Platform}), and this host runs {host.Engine} ({host.Platform}); a state restores only on the engine and platform that saved it"
            );
        }

        if (!string.Equals(identity.AppIdentity, host.AppIdentity, StringComparison.Ordinal))
        {
            throw new ConfigurationException(
                "SESSION_MISMATCH",
                $"the session state was saved for {identity.App ?? "another app"}, and this host drives {host.App ?? "an app with no URL or bundle id"}; a state restores only on the app it was saved for. "
                    + "When both are one app at two addresses, give both hosts the same app identity"
            );
        }

        if (IsExpired(held._saved.State.ExpiresAt))
        {
            throw new ConfigurationException("SESSION_EXPIRED", "the session state is expired");
        }

        return held._saved;
    }

    private static SessionState Import(byte[] data, SessionStateKeyOptions options)
    {
        var key = RequireKey(options, "SessionState.ImportAsync");
        if (data is null)
        {
            throw new TestException("INVALID_ARGUMENT", "SessionState.ImportAsync data must be a byte array");
        }

        var document = ParseDocument(Encoding.UTF8.GetString(data));
        var expiresAt = document["expiresAt"]?.GetValue<string>();
        var state = document["state"]!.AsObject();
        var tag = Convert.FromBase64String(state["tag"]!.GetValue<string>());
        var ciphertext = Convert.FromBase64String(state["ciphertext"]!.GetValue<string>());
        var iv = Convert.FromBase64String(state["iv"]!.GetValue<string>());
        var sealedDocument = document.DeepClone().AsObject();
        sealedDocument["state"]!.AsObject().Remove("tag");
        sealedDocument["state"]!.AsObject().Remove("ciphertext");
        var plaintext = new byte[ciphertext.Length];
        try
        {
            using var cipher = new AesGcm(key, TagBytes);
            cipher.Decrypt(iv, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(Ids.CanonicalJson(sealedDocument)));
        }
        catch (CryptographicException cause)
        {
            throw new ConfigurationException(
                "SESSION_INVALID",
                "the session state failed authentication: a different key, or the document was changed",
                cause
            );
        }

        var (format, version, data2, secrets) = ParsePayload(Encoding.UTF8.GetString(plaintext));
        if (IsExpired(expiresAt))
        {
            throw new ConfigurationException("SESSION_EXPIRED", "the session state is expired");
        }

        return new SessionState(
            new StateIdentity(
                document["engine"]!.GetValue<string>(),
                document["platform"]!.GetValue<string>(),
                document["appIdentity"]!.GetValue<string>()
            ),
            new SavedSession(new EngineState(format, version, data2, expiresAt), secrets)
        );
    }

    private byte[] Export(SessionStateKeyOptions options)
    {
        var key = RequireKey(options, "SessionState.ExportAsync");
        var iv = RandomNumberGenerator.GetBytes(IvBytes);
        var unsealed = new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["engine"] = _identity.Engine,
            ["platform"] = _identity.Platform,
            ["appIdentity"] = _identity.AppIdentity,
            ["createdAt"] = Ids.Timestamp(DateTimeOffset.UtcNow),
        };
        if (_saved.State.ExpiresAt is { } expiresAt)
        {
            unsealed["expiresAt"] = Ids.Timestamp(
                DateTimeOffset.Parse(expiresAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            );
        }

        unsealed["secrecy"] = new JsonObject
        {
            ["names"] = new JsonArray([
                .. _saved
                    .Secrets.Select(secret => secret.Name)
                    .Distinct(StringComparer.Ordinal)
                    .Select(name => (JsonNode)name),
            ]),
        };
        unsealed["state"] = new JsonObject { ["algorithm"] = "A256GCM", ["iv"] = Convert.ToBase64String(iv) };

        // The engine's state format and version ride inside the ciphertext, not in the document: the engine contract of this port still
        // names them (EngineState), and session-state-2 does not (tester-army/e2e#2830).
        var payload = new JsonObject
        {
            ["format"] = _saved.State.Format,
            ["version"] = _saved.State.Version,
            ["data"] = _saved.State.Data?.DeepClone(),
            ["secrets"] = new JsonArray([
                .. _saved.Secrets.Select(secret => (JsonNode)new JsonArray(secret.Name, secret.Value)),
            ]),
        };
        var plaintext = Encoding.UTF8.GetBytes(payload.ToJsonString());
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagBytes];
        using (var cipher = new AesGcm(key, TagBytes))
        {
            cipher.Encrypt(iv, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(Ids.CanonicalJson(unsealed)));
        }

        var state = unsealed["state"]!.AsObject();
        state["tag"] = Convert.ToBase64String(tag);
        state["ciphertext"] = Convert.ToBase64String(ciphertext);
        // Written only when ImportAsync reads it back: the schema caps the ciphertext, the state and its base64 inside it.
        if (state["ciphertext"]!.GetValue<string>().Length > CiphertextMaxChars)
        {
            throw new ConfigurationException(
                "SESSION_INVALID",
                $"the session state is {Mebibytes(state["ciphertext"]!.GetValue<string>().Length * 0.75)} MiB encrypted, past the {Mebibytes(CiphertextMaxChars * 0.75)} MiB a session-state-2 document holds; save less state, such as fewer or smaller cookies and storage entries"
            );
        }

        return Encoding.UTF8.GetBytes(unsealed.ToJsonString() + "\n");
    }

    private static string Mebibytes(double bytes) =>
        (bytes / 1024 / 1024).ToString("F1", CultureInfo.InvariantCulture).Replace(".0", "", StringComparison.Ordinal);

    private static bool IsExpired(string? expiresAt) =>
        expiresAt is not null
        && DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
        && at <= DateTimeOffset.UtcNow;

    private static byte[] RequireKey(SessionStateKeyOptions? options, string api)
    {
        if (options?.Key is not { Length: KeyBytes } key)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} key must be a byte array of {KeyBytes} bytes, such as RandomNumberGenerator.GetBytes({KeyBytes})"
            );
        }

        return [.. key];
    }

    // Parses a document's clear part against schema/session-state-v2.schema.json; anything ExportAsync would not have written is SESSION_INVALID.
    private static JsonObject ParseDocument(string text)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(text);
        }
        catch (JsonException cause)
        {
            throw new ConfigurationException("SESSION_INVALID", "the session state is not valid JSON", cause);
        }

        if (parsed is JsonObject { } earlier && IsText(earlier["schemaVersion"], "session-state-1"))
        {
            throw new ConfigurationException(
                "SESSION_INVALID",
                "the session state is a session-state-1 document, which an E2E release before engine contract 2 exported; this release reads only session-state-2. Save the state again with SaveStateAsync() and export it"
            );
        }

        if (
            parsed is JsonObject document
            && OnlyKeys(document, DocumentKeys)
            && IsText(document["schemaVersion"], SchemaVersion)
            && IsBoundedString(document["engine"], 1, 256)
            && IsBoundedString(document["platform"], 1, 128)
            && IsString(document["appIdentity"])
            && AppIdentityPattern.IsMatch(document["appIdentity"]!.GetValue<string>())
            && IsTimestamp(document["createdAt"])
            && (!document.ContainsKey("expiresAt") || IsTimestamp(document["expiresAt"]))
            && document["secrecy"] is JsonObject secrecy
            && OnlyKeys(secrecy, ["names"])
            && secrecy["names"] is JsonArray names
            && names.All(name => IsBoundedString(name, 1, int.MaxValue))
            && names.Select(name => name!.GetValue<string>()).Distinct(StringComparer.Ordinal).Count() == names.Count
            && document["state"] is JsonObject state
            && OnlyKeys(state, StateKeys)
            && IsText(state["algorithm"], "A256GCM")
            && IsString(state["iv"])
            && IvPattern.IsMatch(state["iv"]!.GetValue<string>())
            && IsString(state["tag"])
            && TagPattern.IsMatch(state["tag"]!.GetValue<string>())
            && IsBoundedString(state["ciphertext"], 4, CiphertextMaxChars)
            && IsBase64(state["ciphertext"]!.GetValue<string>())
        )
        {
            return document;
        }

        throw new ConfigurationException("SESSION_INVALID", "the session state is not a session-state-2 document");
    }

    // Parses an authenticated payload; one ExportAsync did not write is SESSION_INVALID.
    private static (
        string Format,
        int Version,
        JsonNode? Data,
        IReadOnlyList<(string Name, string Value)> Secrets
    ) ParsePayload(string text)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(text);
        }
        catch (JsonException cause)
        {
            throw new ConfigurationException("SESSION_INVALID", "the session state has an unexpected payload", cause);
        }

        if (
            parsed is JsonObject payload
            && IsString(payload["format"])
            && IsInteger(payload["version"])
            && payload.ContainsKey("data")
            && payload["secrets"] is JsonArray secrets
            && secrets.All(entry => entry is JsonArray { Count: 2 } pair && IsString(pair[0]) && IsString(pair[1]))
        )
        {
            return (
                payload["format"]!.GetValue<string>(),
                payload["version"]!.GetValue<int>(),
                payload["data"]?.DeepClone(),
                [.. secrets.Select(entry => (entry![0]!.GetValue<string>(), entry[1]!.GetValue<string>()))]
            );
        }

        throw new ConfigurationException("SESSION_INVALID", "the session state has an unexpected payload");
    }

    private static bool OnlyKeys(JsonObject value, IReadOnlyCollection<string> allowed) =>
        value.All(entry => allowed.Contains(entry.Key));

    private static bool IsText(JsonNode? node, string expected) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text == expected;

    private static bool IsBoundedString(JsonNode? node, int min, int max) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text.Length >= min && text.Length <= max;

    private static bool IsTimestamp(JsonNode? node) =>
        node is JsonValue value
        && value.TryGetValue<string>(out var text)
        && TimestampPattern.IsMatch(text)
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    private static bool IsString(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out _);

    private static bool IsInteger(JsonNode? node) => node is JsonValue value && value.TryGetValue<int>(out _);

    // Strict base64 with padding: no whitespace, a multiple of four, padding only at the end.
    private static bool IsBase64(string text)
    {
        if (text.Length % 4 != 0)
        {
            return false;
        }

        var pad =
            text.EndsWith("==", StringComparison.Ordinal) ? 2
            : text.EndsWith('=') ? 1
            : 0;
        for (var index = 0; index < text.Length - pad; index++)
        {
            var c = text[index];
            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '/'))
            {
                return false;
            }
        }

        return true;
    }
}
