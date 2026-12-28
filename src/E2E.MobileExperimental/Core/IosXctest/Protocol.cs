// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace E2E.MobileExperimental.Core.IosXctest;

// What crosses between this driver and the runner, whose half is `IosRunner/Runner/Server.swift`. Upstream's
// `ios_xctest/protocol.rs`.
//
// A request is a big-endian `u32` length and that much JSON, which names an `op` and carries the session's `token`. A
// reply is `u32 json length, u32 blob length, u8 ok, u32 zero`, the JSON, and the blob: a screenshot's own bytes.
// A client first sends `hello` with a nonce and no token, and the runner answers its HMAC under the token, so a program
// that took a dead runner's port is not sent the token. It is no defence against one that relays to the live runner.

/// <summary>What the runner answers to <c>hello</c>.</summary>
internal sealed record Proof
{
    [JsonPropertyName("proof")]
    public required string Text { get; init; }
}

/// <summary>The sizes a reply starts with.</summary>
internal readonly record struct ReplyHead(int Json, int Blob, bool Ok)
{
    /// <summary>Null when the bytes start no reply, as when something else answers on the port.</summary>
    public static ReplyHead? Parse(ReadOnlySpan<byte> bytes)
    {
        var json = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        var blob = BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]);
        return bytes[8] <= 1 && (long)json + blob <= Protocol.LargestReply
            ? new ReplyHead((int)json, (int)blob, bytes[8] == 1)
            : null;
    }

    /// <summary>The bytes that follow it.</summary>
    public int Body() => Json + Blob;

    public Reply Reply(ReadOnlySpan<byte> body) => new(body[..Json].ToArray(), body[Json..].ToArray(), Ok);
}

/// <summary>Why the runner refused or failed a request.</summary>
internal sealed record Refusal
{
    public required string Code { get; init; }

    public required string Message { get; init; }

    public required bool Delivered { get; init; }

    public bool IsBusy() => Code == "BUSY";

    public DriverFailure IntoFailure(string label)
    {
        var kind = Code switch
        {
            "INVALID_ARGUMENT" => DriverErrorCode.InvalidArgument,
            "INVALID_CONFIG" => DriverErrorCode.InvalidConfig,
            "UNSUPPORTED_CAPABILITY" => DriverErrorCode.UnsupportedCapability,
            _ => DriverErrorCode.EngineFailure,
        };
        var failure = new DriverFailure(kind, $"{label}: {Message}");
        return Delivered ? failure.AsDelivered() : failure;
    }
}

internal sealed class Reply(byte[] json, byte[] blob, bool ok)
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public byte[] Json { get; } = json;

    public byte[] Blob { get; } = blob;

    /// <summary>The refusal the runner answered with, if it did.</summary>
    [SlopwatchSuppress("SW003", "One that cannot be read says nothing about the input, as upstream takes it")]
    public Refusal? Refusal()
    {
        if (ok)
        {
            return null;
        }

        try
        {
            if (JsonSerializer.Deserialize<Refusal>(Json, s_options) is { Code: not null, Message: not null } refusal)
            {
                return refusal;
            }
        }
        catch (JsonException)
        {
            // One that cannot be read says nothing about the input.
        }

        return new Refusal
        {
            Code = "ENGINE_FAILURE",
            Message = "the XCTest runner failed and gave no reason",
            Delivered = true,
        };
    }

    public T Read<T>()
        where T : notnull
    {
        try
        {
            return JsonSerializer.Deserialize<T>(Json, s_options) ?? throw new JsonException("the answer is null");
        }
        catch (JsonException error)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"the XCTest runner's answer could not be read: {error.Message}")
            );
        }
    }
}

internal static class Protocol
{
    public const int ReplyHeadSize = 13;

    /// <summary>The runner drops a client that sends more.</summary>
    public const int LargestRequest = 1 << 20;

    public const int LargestReply = 256 << 20;

    private static readonly JsonSerializerOptions s_wire = new()
    {
        // As `serde_json` writes a text, so a request is as long as upstream's.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static byte[] RequestFrame(JsonNode request)
    {
        var body = Encoding.UTF8.GetBytes(request.ToJsonString(s_wire));
        if (body.Length > LargestRequest)
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"a request of {body.Length} bytes is more than the XCTest runner takes")
            );
        }

        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)body.Length);
        body.CopyTo(frame, 4);
        return frame;
    }

    /// <summary>A text that no <c>hello</c> had before, so an answer to an earlier one proves nothing.</summary>
    public static string Nonce() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>What only someone who knows the token can make of a nonce.</summary>
    public static string Prove(string token, string nonce) =>
        Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes($"e2e runner {nonce}"))
        );
}
