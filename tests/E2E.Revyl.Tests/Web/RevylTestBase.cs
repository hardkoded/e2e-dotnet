// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Revyl.Tests.Web.FakeRevyl;

namespace E2E.Revyl.Tests.Web;

/// <summary>The harness of upstream <c>web.test.ts</c>: a scripted Revyl API, a fresh run per test, and the helpers its <c>it</c>s share.</summary>
public abstract class RevylTestBase : IDisposable
{
    protected const string CdpUrl = "wss://backend.revyl.ai/api/v1/execution/device-proxy/run-1/cdp?ticket=rcdp_x";

    protected const string CdpRoute = "POST /api/v1/execution/device-proxy/run-1/cdp";

    protected const string StopRoute = "POST /api/v1/execution/device/sessions/";

    protected const string SessionRoute = "GET /api/v1/execution/device-sessions/";

    protected static readonly IReadOnlyDictionary<string, string?> Env = new Dictionary<string, string?>
    {
        ["REVYL_API_KEY"] = "revyl-key",
    };

    protected readonly FakeRevyl Revyl = new();

    /// <summary>A fresh run per test: the provider keeps its run's open sessions on disk, under the run id.</summary>
    protected readonly string RunId = $"run-{Guid.NewGuid()}";

    protected readonly HttpClient Http;

    protected RevylTestBase()
    {
        Http = new HttpClient(Revyl) { Timeout = Timeout.InfiniteTimeSpan };
        Revyl["POST /api/v1/apps/app-1/builds/external"] = _ => Json(new JsonObject { ["id"] = "build-1" });
        Revyl["POST /api/v1/execution/start_device"] = call =>
            Json(
                new JsonObject
                {
                    ["session_id"] = call.Body!["session_id"]!.GetValue<string>(),
                    ["workflow_run_id"] = "run-1",
                }
            );
        Revyl[SessionRoute] = _ =>
            Json(
                new JsonObject
                {
                    ["status"] = "running",
                    ["workflow_run_id"] = "run-1",
                    ["viewer_kind"] = "whep",
                    ["started_at"] = "2026-11-21T23:44:44.536193+00:00",
                }
            );
        Revyl[CdpRoute] = _ => Json(new JsonObject { ["url"] = CdpUrl, ["expires_at"] = "2026-11-21T00:01:00Z" });
        Revyl[StopRoute] = _ => Json(new JsonObject { ["ok"] = true });
    }

    protected static RevylBrowsersOptions Options => new() { App = "app-1", Url = "https://staging.example.com/" };

    protected IReadOnlyList<Call> Calls => Revyl.Calls;

    /// <summary>Where the provider keeps the run's markers for target <c>web</c>, as <c>RevylLedger</c> builds it.</summary>
    protected string MarkerDir =>
        Path.Combine(
            Path.GetTempPath(),
            "e2e-revyl",
            RunId,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("web"))).ToLowerInvariant()[..16]
        );

    protected IReadOnlyList<string> Markers =>
        Directory.Exists(MarkerDir) ? [.. Directory.GetFiles(MarkerDir).Select(Path.GetFileName).OfType<string>()] : [];

    protected IReadOnlyList<Call> Stops =>
        [.. Calls.Where(call => call.Url.EndsWith("/stop", StringComparison.Ordinal))];

    protected IReadOnlyList<string> Paths => [.. Calls.Select(call => $"{call.Method} {call.Path}")];

    protected RevylBrowsers Provider(RevylBrowsersOptions? options = null) => new(options ?? Options, Http);

    protected BrowserRequest Request(
        IReadOnlyDictionary<string, string?>? env = null,
        int slot = 0,
        Action<string>? log = null
    ) =>
        new()
        {
            RunId = RunId,
            TargetName = "web",
            Slot = slot,
            Slots = 1,
            AttemptId = "attempt-1",
            Env = env ?? Env,
            Log = log ?? (_ => { }),
        };

    protected ProviderRecordContext RecordContext() =>
        new()
        {
            RunId = RunId,
            TargetName = "web",
            AttemptId = "attempt-1",
            Env = Env,
        };

    protected BrowserReleaseContext Context(string? runId = null) =>
        new()
        {
            RunId = runId ?? RunId,
            TargetName = "web",
            Env = Env,
            Log = _ => { },
        };

    protected static BrowserLease Lease(string id) => new() { Id = id, CdpEndpoint = CdpUrl };

    protected static string SessionIdOf(Call call) => call.Body!["session_id"]!.GetValue<string>();

    public void Dispose()
    {
        Http.Dispose();
        var run = Path.Combine(Path.GetTempPath(), "e2e-revyl", RunId);
        if (Directory.Exists(run))
        {
            Directory.Delete(run, recursive: true);
        }

        GC.SuppressFinalize(this);
    }
}
