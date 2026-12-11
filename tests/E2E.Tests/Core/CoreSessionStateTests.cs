// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace E2E.Tests.Core;

/// <summary>Upstream's <c>describe('SessionState')</c> (<c>tests/unit/core-state.test.ts</c>).</summary>
public sealed class CoreSessionStateTests
{
    private static readonly StateIdentity Identity = new("web", "web", new string('a', 64));

    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    private static readonly byte[] StorageBytes = Encoding.UTF8.GetBytes(
        """{"cookies":[{"name":"sid","value":"cookie-value"}]}"""
    );

    private static SessionState Captured(string? expiresAt = null) =>
        SessionState.Captured(
            Identity,
            new EngineStorageData(StorageBytes, expiresAt),
            [("token", "provider-token-value")]
        );

    private static SessionState CapturedBytes(byte[] data) =>
        SessionState.Captured(Identity, new EngineStorageData(data), []);

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    private static async Task<ConfigurationException> Invalid(byte[] bytes, byte[] key) =>
        await Assert.ThrowsAsync<ConfigurationException>(() =>
            SessionState.ImportAsync(bytes, new SessionStateKeyOptions { Key = key })
        );

    [Fact]
    public async Task Exports_a_session_state_2_document_that_names_the_host_in_the_clear_and_holds_nothing_else_readable()
    {
        var bytes = await Captured("2099-01-01T00:00:00Z").ExportAsync(new SessionStateKeyOptions { Key = Key });

        var document = JsonNode.Parse(Text(bytes))!.AsObject();
        Assert.True(JsonSchemaCheck.FromFile("session-state-v2.schema.json").IsValid(document));
        Assert.Equal("web", (string?)document["engine"]);
        Assert.Equal("web", (string?)document["platform"]);
        Assert.Equal("2099-01-01T00:00:00.000Z", (string?)document["expiresAt"]);
        Assert.Equal(["token"], document["secrecy"]!["names"]!.AsArray().Select(name => (string?)name));
        Assert.DoesNotContain("cookie-value", Text(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain("provider-token-value", Text(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Round_trips_under_the_same_key_and_restores_on_a_matching_host()
    {
        var restored = await SessionState.ImportAsync(
            await Captured().ExportAsync(new SessionStateKeyOptions { Key = Key }),
            new SessionStateKeyOptions { Key = Key }
        );

        Assert.Equal("web", restored.Engine);
        var saved = SessionState.RestoredStateFor(restored, Identity);
        Assert.Null(saved.State.ExpiresAt);
        Assert.Equal(StorageBytes, saved.State.Data);
        Assert.Equal([("token", "provider-token-value")], saved.Secrets);
    }

    [Fact]
    public async Task Refuses_another_key_an_edited_document_and_something_that_is_not_one_as_SESSION_INVALID()
    {
        var bytes = await Captured().ExportAsync(new SessionStateKeyOptions { Key = Key });

        Assert.Equal("SESSION_INVALID", (await Invalid(bytes, [.. Enumerable.Repeat((byte)2, 32)])).Code);
        var edited = JsonNode.Parse(Text(bytes))!.AsObject();
        edited["platform"] = "ios";
        Assert.Equal("SESSION_INVALID", (await Invalid(Encoding.UTF8.GetBytes(edited.ToJsonString()), Key)).Code);
        Assert.Equal("SESSION_INVALID", (await Invalid(Encoding.UTF8.GetBytes("{}"), Key)).Code);
        Assert.Equal("SESSION_INVALID", (await Invalid(Encoding.UTF8.GetBytes("not json"), Key)).Code);
        // An unknown field JSON parses to Infinity, which the canonical JSON the tag covers cannot hold.
        Assert.Equal(
            "SESSION_INVALID",
            (await Invalid(Encoding.UTF8.GetBytes("{\"note\":1e400," + Text(bytes)[1..]), Key)).Code
        );
        foreach (var field in new[] { "iv", "tag" })
        {
            var malformed = JsonNode.Parse(Text(bytes))!.AsObject();
            malformed["state"]![field] = "";
            Assert.Equal(
                "SESSION_INVALID",
                (await Invalid(Encoding.UTF8.GetBytes(malformed.ToJsonString()), Key)).Code
            );
        }
    }

    [Fact]
    public async Task Refuses_an_authentic_payload_that_is_not_JSON_without_quoting_it_in_the_error()
    {
        var document = JsonNode
            .Parse(Text(await Captured().ExportAsync(new SessionStateKeyOptions { Key = Key })))!
            .AsObject();
        var clear = document["state"]!.AsObject().DeepClone().AsObject();
        clear.Remove("tag");
        clear.Remove("ciphertext");
        var authenticated = document.DeepClone().AsObject();
        authenticated["state"] = clear.DeepClone();
        var plaintext = Encoding.UTF8.GetBytes("{\"data\": plaintext-marker");
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using (var cipher = new AesGcm(Key, 16))
        {
            cipher.Encrypt(
                Convert.FromBase64String(clear["iv"]!.GetValue<string>()),
                plaintext,
                ciphertext,
                tag,
                Encoding.UTF8.GetBytes(E2E.Internal.Ids.CanonicalJson(authenticated))
            );
        }

        clear["tag"] = Convert.ToBase64String(tag);
        clear["ciphertext"] = Convert.ToBase64String(ciphertext);
        document["state"] = clear;
        var error = await Invalid(Encoding.UTF8.GetBytes(document.ToJsonString()), Key);
        Assert.Equal("SESSION_INVALID", error.Code);
        Assert.Equal("the session state has an unexpected payload", error.Message);
        Assert.DoesNotContain("plaintext-marker", error.Message, StringComparison.Ordinal);
        // A JSON syntax error quotes the text it failed on, here the decrypted payload, so none is kept as the cause.
        Assert.Null(error.InnerException);
    }

    [Fact]
    public async Task Takes_a_32_byte_key_only()
    {
        var short16 = await Assert.ThrowsAsync<TestException>(() =>
            Captured().ExportAsync(new SessionStateKeyOptions { Key = new byte[31] })
        );
        Assert.Equal("INVALID_ARGUMENT", short16.Code);
        var none = await Assert.ThrowsAsync<TestException>(() => Captured().ExportAsync(null!));
        Assert.Equal("INVALID_ARGUMENT", none.Code);
    }

    [Fact]
    public async Task Refuses_an_expired_state_and_restores_only_on_the_engine_platform_and_app_it_was_captured_on()
    {
        var expired = Captured("2001-01-01T00:00:00.000Z");

        Assert.Equal(
            "SESSION_EXPIRED",
            (await Invalid(await expired.ExportAsync(new SessionStateKeyOptions { Key = Key }), Key)).Code
        );
        Assert.Equal(
            "SESSION_EXPIRED",
            Assert.Throws<ConfigurationException>(() => SessionState.RestoredStateFor(expired, Identity)).Code
        );
        Assert.Equal(
            "SESSION_MISMATCH",
            Assert
                .Throws<ConfigurationException>(() =>
                    SessionState.RestoredStateFor(Captured(), Identity with { AppIdentity = new string('b', 64) })
                )
                .Code
        );
        Assert.Equal(
            "SESSION_MISMATCH",
            Assert
                .Throws<ConfigurationException>(() =>
                    SessionState.RestoredStateFor(Captured(), Identity with { Engine = "mobile" })
                )
                .Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            Assert
                .Throws<TestException>(() =>
                    SessionState.RestoredStateFor(new { Engine = "web", Platform = "web" }, Identity)
                )
                .Code
        );
    }

    [Fact]
    public async Task Round_trips_a_4_MiB_state()
    {
        var large = System.Security.Cryptography.RandomNumberGenerator.GetBytes(4 * 1024 * 1024);
        var state = CapturedBytes(large);

        var restored = await SessionState.ImportAsync(
            await state.ExportAsync(new SessionStateKeyOptions { Key = Key }),
            new SessionStateKeyOptions { Key = Key }
        );

        Assert.Equal(large, SessionState.RestoredStateFor(restored, Identity).State.Data);
    }

    // The payload holds the state in base64, so 48 MiB of state is the 64 MiB of ciphertext the schema admits.
    [Fact]
    public async Task Refuses_to_export_a_state_larger_than_import_reads_back_and_exports_one_just_under_it()
    {
        var over = CapturedBytes(new byte[48 * 1024 * 1024 + 1024]);
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            over.ExportAsync(new SessionStateKeyOptions { Key = Key })
        );
        Assert.Equal("SESSION_INVALID", refused.Code);
        Assert.Matches("past the 64 MiB a session-state-2 document holds", refused.Message);

        var under = CapturedBytes(new byte[48 * 1024 * 1024 - 1024]);
        var imported = await SessionState.ImportAsync(
            await under.ExportAsync(new SessionStateKeyOptions { Key = Key }),
            new SessionStateKeyOptions { Key = Key }
        );
        Assert.IsType<SessionState>(imported);
    }

    [Fact]
    public async Task Refuses_a_session_state_1_document_an_earlier_release_exported_saying_to_save_the_state_again()
    {
        var fixture = new JsonObject
        {
            ["schemaVersion"] = "session-state-1",
            ["engine"] = "web",
            ["platform"] = "web",
            ["appIdentity"] = new string('0', 64),
            ["createdAt"] = "2026-11-13T12:00:00.000Z",
            ["expiresAt"] = "2026-12-13T12:00:00.000Z",
            ["secrecy"] = new JsonObject { ["names"] = new JsonArray() },
            ["state"] = new JsonObject
            {
                ["format"] = "playwright-storage-state",
                ["version"] = 1,
                ["algorithm"] = "A256GCM",
                ["iv"] = "AAAAAAAAAAAAAAAA",
                ["tag"] = "AAAAAAAAAAAAAAAAAAAAAA==",
                ["ciphertext"] = "AQIDBA==",
            },
        };

        var refused = await Invalid(Encoding.UTF8.GetBytes(fixture.ToJsonString()), Key);

        Assert.Equal("SESSION_INVALID", refused.Code);
        Assert.Contains("is a session-state-1 document", refused.Message, StringComparison.Ordinal);
        Assert.Contains("this release reads only session-state-2", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Authenticates_before_it_reads_expiresAt_so_an_edited_expiry_is_SESSION_INVALID_not_SESSION_EXPIRED()
    {
        foreach (
            var (expiresAt, edit) in new[]
            {
                ("2099-01-01T00:00:00Z", "2001-01-01T00:00:00.000Z"),
                ("2001-01-01T00:00:00Z", "2099-01-01T00:00:00.000Z"),
            }
        )
        {
            var document = JsonNode
                .Parse(Text(await Captured(expiresAt).ExportAsync(new SessionStateKeyOptions { Key = Key })))!
                .AsObject();
            document["expiresAt"] = edit;

            var refused = await Invalid(Encoding.UTF8.GetBytes(document.ToJsonString()), Key);

            Assert.Equal("SESSION_INVALID", refused.Code);
            Assert.Contains("failed authentication", refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Refuses_an_envelope_the_schema_does_not_allow_before_it_decrypts_anything()
    {
        var bytes = await Captured("2099-01-01T00:00:00Z").ExportAsync(new SessionStateKeyOptions { Key = Key });
        var edits = new (string Label, Action<JsonObject> Edit)[]
        {
            ("ciphertext not base64", d => d["state"]!["ciphertext"] = "!!!!"),
            ("ciphertext with misplaced padding", d => d["state"]!["ciphertext"] = "ab=c"),
            ("ciphertext with three padding characters", d => d["state"]!["ciphertext"] = "a==="),
            ("ciphertext not a multiple of four", d => d["state"]!["ciphertext"] = "abcde"),
            ("ciphertext too short", d => d["state"]!["ciphertext"] = ""),
            ("an empty engine", d => d["engine"] = ""),
            ("an engine past 256 characters", d => d["engine"] = new string('w', 257)),
            ("a platform past 128 characters", d => d["platform"] = new string('w', 129)),
            ("an app identity that is no digest", d => d["appIdentity"] = "example.com"),
            ("a createdAt that is no timestamp", d => d["createdAt"] = "yesterday"),
            ("an expiresAt that is no timestamp", d => d["expiresAt"] = "2099-01-01"),
            ("a secret named twice", d => d["secrecy"]!["names"] = new JsonArray("token", "token")),
            ("an empty secret name", d => d["secrecy"]!["names"] = new JsonArray("")),
            ("an explicit null expiresAt", d => d["expiresAt"] = null),
            ("an unknown field", d => d["note"] = "x"),
            ("an unknown state field", d => d["state"]!["format"] = "web-storage"),
        };

        foreach (var (label, edit) in edits)
        {
            var document = JsonNode.Parse(Text(bytes))!.AsObject();
            edit(document);

            var refused = await Invalid(Encoding.UTF8.GetBytes(document.ToJsonString()), Key);

            Assert.True(
                refused is { Code: "SESSION_INVALID", Message: "the session state is not a session-state-2 document" },
                label + ": " + refused.Message
            );
        }
    }
}
