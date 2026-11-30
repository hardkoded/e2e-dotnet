// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using TelemetryClient = global::E2E.Cli.Telemetry;

namespace E2E.Cli.Tests.Helpers;

/// <summary>One request the recording handler saw (upstream's <c>SentBatch</c>).</summary>
internal sealed record SentBatch(string Url, JsonObject Body)
{
    public string ApiKey => (string)Body["api_key"]!;

    public IReadOnlyList<JsonObject> Batch => [.. Body["batch"]!.AsArray().Select(item => item!.AsObject())];
}

/// <summary>A handler that records every request and answers with <c>status</c>; like the real one, it refuses a token that has fired (upstream's <c>recordingFetch</c>).</summary>
internal sealed class RecordingHandler(int status = 200) : HttpMessageHandler
{
    public List<SentBatch> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        Calls.Add(new SentBatch(request.RequestUri!.ToString(), (JsonObject)JsonNode.Parse(text)!));
        return new HttpResponseMessage((System.Net.HttpStatusCode)status);
    }
}

/// <summary>A handler whose request never answers until its token fires.</summary>
internal sealed class HangingHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        return new HttpResponseMessage();
    }
}

/// <summary>A handler whose request throws, as a connection that is down does.</summary>
internal sealed class ThrowingHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    ) => throw new HttpRequestException("offline");
}

/// <summary>Throwaway directories and a <see cref="TelemetryClient"/> wired to a recording handler (upstream's <c>tempDir</c> and <c>create</c>).</summary>
internal sealed class TelemetryHarness : IDisposable
{
    private readonly List<string> _temporaries = [];

    public static Func<string, string?> EnvOf(params (string Name, string Value)[] values)
    {
        var map = values.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal);
        return name => map.GetValueOrDefault(name);
    }

    public string TempDir()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-telemetry-").FullName;
        _temporaries.Add(dir);
        return dir;
    }

    /// <summary>A path whose parent is a file, so no directory can be created there.</summary>
    public string UnwritableDir()
    {
        var blocker = Path.Combine(TempDir(), "blocker");
        File.WriteAllText(blocker, "");
        return Path.Combine(blocker, "e2e");
    }

    public Created Create(
        Func<string, string?>? env = null,
        bool checkout = false,
        string? cwd = null,
        string? configDir = null,
        HttpMessageHandler? handler = null,
        Func<string, Task<string?>>? projectId = null
    )
    {
        var output = new List<string>();
        var sent = handler as RecordingHandler ?? (handler is null ? new RecordingHandler() : null);
        var dir = configDir ?? TempDir();
        var telemetry = new TelemetryClient(
            new TelemetryOptions
            {
                Version = "1.2.3",
                Env = env ?? EnvOf(),
                Checkout = checkout,
                Cwd = cwd ?? TempDir(),
                ConfigDir = dir,
                Handler = handler ?? sent,
                Write = output.Add,
                ProjectId = projectId,
            }
        );
        return new Created(telemetry, output, sent, dir);
    }

    public void Dispose()
    {
        foreach (var dir in _temporaries)
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException cause)
            {
                // A temporary directory that stays is the machine's to clean.
                System.Diagnostics.Debug.WriteLine(cause.Message);
            }
        }
    }

    internal sealed record Created(
        TelemetryClient Telemetry,
        List<string> Output,
        RecordingHandler? Sent,
        string ConfigDir
    );
}
