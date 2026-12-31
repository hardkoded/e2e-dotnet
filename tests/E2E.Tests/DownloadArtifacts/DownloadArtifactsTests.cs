// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.DownloadArtifacts;

/// <summary>
/// <c>describe('download artifacts')</c> of upstream <c>download-artifacts.test.ts</c>: downloads as an attempt keeps them, routed
/// from a session to a sink with <c>routeDownloads</c> — numbered names that never repeat in a shared directory, only allow-listed
/// extensions, known values redacted in a text download before it is registered, and the step captured when the event fired.
/// </summary>
public sealed class DownloadArtifactsTests : IDisposable
{
    private readonly List<string> _scratch = [];

    public void Dispose()
    {
        foreach (var directory in _scratch)
        {
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Numbers_downloads_past_what_the_shared_directory_holds_so_neither_a_later_serial_member_nor_one_writing_at_once_overwrites_another()
    {
        var shared = NewDirectory();
        var first = Routed(shared);
        await first.Route.PushAsync(Download("first", "a.csv"));
        await first.Route.PushAsync(Download("second", "b.csv"));

        // The next member of the group routes the same session into the same directory afresh, and two write at once.
        var second = Routed(shared);
        await Task.WhenAll(
            second.Route.PushAsync(Download("third", "c.csv")),
            first.Route.PushAsync(Download("fourth", "d.csv"))
        );

        Assert.Equal(
            new[] { "001.csv", "002.csv", "003.csv", "004.csv" }.Select(name => "downloads/" + name),
            first.Sink.Registered.Concat(second.Sink.Registered).Order(StringComparer.Ordinal)
        );
        Assert.Equal("first", File.ReadAllText(Path.Combine(shared, "downloads", "001.csv")));
        Assert.Equal(
            new[] { "first", "fourth", "second", "third" },
            System
                .IO.Directory.GetFiles(Path.Combine(shared, "downloads"))
                .Select(File.ReadAllText)
                .Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Keeps_only_an_allow_listed_extension_so_a_page_cannot_put_a_secret_into_a_report_path()
    {
        string?[] suggested =
        [
            "report.CSV",
            "invoice.pdf",
            "token.sk_live_51Habc",
            "dump.ghp1234567890abcd",
            "..",
            "noextension",
            ".txt",
            "/tmp/dl/.json",
            ".sk_live_51Habc",
            null,
        ];
        var routed = Routed(NewDirectory());
        foreach (var name in suggested)
        {
            await routed.Route.PushAsync(Download("payload", name));
        }

        Assert.Equal(
            new[] { "001.csv", "002.pdf", "003", "004", "005", "006", "007.txt", "008.json", "009", "010" },
            routed.Sink.Registered.Select(relative => Path.GetFileName(relative))
        );
    }

    [Fact]
    public async Task Redacts_known_values_in_a_text_download_before_writing_it_and_keeps_other_bytes_as_served()
    {
        const string secret = "download-secret-Qx7-2718";
        var ledger = Redactor.For([("api-key", secret)]);
        var (route, artifacts) = Kept(ledger);
        string Written(string name) =>
            Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(artifacts.Dir, "downloads", name)));

        await route.PushAsync(Download($"token={secret}\n", ".txt"));
        await route.PushAsync(Download($"\ufeff{{\"token\":\"{secret}\"}}\n", "events.JSONL"));
        await route.PushAsync(Download("nothing to redact", "notes.md"));
        await route.PushAsync(Download(secret, "blob.pdf"));
        await route.PushAsync(Download([0xff, 0xfe, .. Encoding.UTF8.GetBytes(secret)], "broken.txt"));
        await route.PushAsync(
            Download([.. Encoding.UTF8.GetBytes(secret), .. new byte[16 * 1024 * 1024]], "large.txt")
        );
        await artifacts.SettleAsync();

        Assert.Equal(
            [
                ("001.txt", ArtifactRedaction.Complete),
                ("002.jsonl", ArtifactRedaction.Complete),
                ("003.md", ArtifactRedaction.Complete),
                ("004.pdf", ArtifactRedaction.Incomplete),
                ("005.txt", ArtifactRedaction.Incomplete),
                ("006.txt", ArtifactRedaction.Incomplete),
            ],
            artifacts.Records.Select(record => (Path.GetFileName(record.Path!), record.Redaction))
        );
        Assert.Equal("token=<secret:api-key>\n", Written("001.txt"));
        Assert.Equal("\ufeff{\"token\":\"<secret:api-key>\"}\n", Written("002.jsonl"));
        foreach (var served in new[] { "004.pdf", "005.txt", "006.txt" })
        {
            Assert.Contains(secret, Written(served), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Redacts_a_provider_key_but_labels_the_download_incomplete_when_no_app_secret_is_known_to_scan_for()
    {
        const string key = "sk-proj-artifact-4c9e1a7f2b6d8035";
        var ledger = Redactor.For([], [("OPENAI_API_KEY", key)]);
        var (route, artifacts) = Kept(ledger);
        await route.PushAsync(Download($"key {key}\n", "export.txt"));
        await artifacts.SettleAsync();

        Assert.Equal(ArtifactKind.Download, artifacts.Records[0].Kind);
        Assert.Equal(ArtifactRedaction.Incomplete, artifacts.Records[0].Redaction);
        Assert.Equal(
            "key <secret:OPENAI_API_KEY>\n",
            File.ReadAllText(Path.Combine(artifacts.Dir, "downloads", "001.txt"))
        );
    }

    [Fact]
    public async Task Attributes_a_late_download_to_the_step_captured_when_the_event_fired_for_both_producer_and_onDownload()
    {
        string? activeStep = "step-wait";
        var attached = new List<string>();
        var seen = new List<SessionDownload>();
        var artifacts = ArtifactPaths.CreateAttemptArtifacts(
            new AttemptArtifactsOptions
            {
                ArtifactsRoot = NewDirectory(),
                Segments = ["web", "test-1", "attempt-0"],
                AttemptId = "attempt-1",
                CurrentStepId = () => activeStep,
                OnDownload = entry => seen.Add(entry),
            }
        );
        var route = new SessionRoute();
        AttemptDownloads.RouteDownloads(
            route.Route,
            artifacts.Sink,
            () =>
            {
                var captured = activeStep;
                return new CapturedAttachment(captured, id => attached.Add(id));
            },
            static () => null
        );

        var write = route.StartPush(Download("hello", "report.csv"));
        // The step ends before the async copy finishes.
        activeStep = null;
        await write;
        await artifacts.SettleAsync();

        Assert.Single(attached);
        Assert.Equal(ArtifactProducerKind.Step, artifacts.Records[0].Producer.Kind);
        Assert.Equal("step-wait", artifacts.Records[0].Producer.StepId);
        var entry = Assert.Single(seen);
        Assert.Equal("step-wait", entry.StepId);
    }

    /// <summary>Routes a session's downloads to a recording sink over <paramref name="dir"/>; upstream's <c>routed</c>.</summary>
    private (SessionRoute Route, RecordingSink Sink) Routed(string dir)
    {
        var route = new SessionRoute();
        var sink = new RecordingSink(dir);
        AttemptDownloads.RouteDownloads(
            route.Route,
            sink,
            static () => new CapturedAttachment(null, static _ => { }),
            static () => null
        );
        return (route, sink);
    }

    /// <summary>A session's downloads routed through <paramref name="ledger"/> to an attempt's artifacts.</summary>
    private (SessionRoute Route, AttemptArtifacts Artifacts) Kept(Redactor ledger)
    {
        var artifacts = ArtifactPaths.CreateAttemptArtifacts(
            new AttemptArtifactsOptions
            {
                ArtifactsRoot = NewDirectory(),
                Segments = ["web", "test-1", "attempt-0"],
                AttemptId = "attempt-1",
            }
        );
        var route = new SessionRoute();
        AttemptDownloads.RouteDownloads(
            route.Route,
            artifacts.Sink,
            static () => new CapturedAttachment(null, static _ => { }),
            () => ledger
        );
        return (route, artifacts);
    }

    private EngineDownload Download(byte[] bytes, string suggestedFilename)
    {
        var source = Path.Combine(NewDirectory(), "saved-" + Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(source, bytes);
        return new EngineDownload(source, suggestedFilename);
    }

    /// <summary>One download the engine reported: upstream's <c>download(text, suggestedFilename)</c> over a <c>Blob</c>. The port names the engine's saved file instead.</summary>
    private EngineDownload Download(string text, string? suggestedFilename = null)
    {
        var source = Path.Combine(NewDirectory(), "saved-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(source, text);
        return new EngineDownload(source, suggestedFilename ?? "");
    }

    private string NewDirectory()
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("e2e-downloads-").FullName;
        _scratch.Add(directory);
        return directory;
    }

    /// <summary>A session whose downloads route to a sink and whose route <see cref="PushAsync"/> hands one, settling once it is written. Upstream's <c>sessionRoute</c>.</summary>
    private sealed class SessionRoute
    {
        private Func<EngineDownload, Task>? _sink;

        /// <summary>The session's download route registrar (upstream's <c>session.downloads.route</c>).</summary>
        public Action<Func<EngineDownload, Task>> Route => next => _sink = next;

        /// <summary>Hands one download to the routed sink without awaiting it: the handler runs synchronously until its first await, so a step captured at the event is already captured.</summary>
        public Task StartPush(EngineDownload download) =>
            _sink is { } sink
                ? sink(download)
                : throw new InvalidOperationException("no download route was registered");

        public Task PushAsync(EngineDownload download) => StartPush(download);
    }

    /// <summary>A sink over a directory that lists each registration it is handed, and mints ids as upstream's test sink does.</summary>
    private sealed class RecordingSink(string dir) : IArtifactSink
    {
        public List<string> Registered { get; } = [];

        public List<ArtifactRegistration?> Registrations { get; } = [];

        public string Dir { get; } = dir;

        public string Register(ArtifactKind kind, string relativePath, ArtifactRegistration? registration = null)
        {
            Registered.Add(relativePath);
            Registrations.Add(registration);
            return "a" + Registered.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string Link(string url, ArtifactLink link) => "a-link";
    }
}
