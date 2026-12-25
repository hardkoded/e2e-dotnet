// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.DownloadArtifacts;

/// <summary>
/// <c>describe('download artifacts')</c> of upstream <c>download-artifacts.test.ts</c>: downloads as an attempt keeps them, routed
/// from a session to a sink with <c>routeDownloads</c> — numbered names that never repeat in a shared directory, only allow-listed
/// extensions, a text download scanned before it is written and handed to the sink under the label that scan earned, a producer's
/// own label kept unread, and the step captured when the event fired.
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
    public async Task Scans_a_download_whose_name_is_only_a_kept_text_extension_for_secrets_before_it_writes_it()
    {
        const string secret = "dotfile-download-secret-7731";
        var ledger = Redactor.For([("api-key", secret)]);
        var artifacts = ArtifactPaths.CreateAttemptArtifacts(
            new AttemptArtifactsOptions
            {
                ArtifactsRoot = NewDirectory(),
                Segments = ["web", "test-1", "attempt-0"],
                AttemptId = "attempt-1",
                Ledger = () => ledger,
            }
        );
        var route = new SessionRoute();
        AttemptDownloads.RouteDownloads(
            route.Route,
            artifacts.Sink,
            static () => new CapturedAttachment(null, static _ => { }),
            () => ledger
        );
        await route.PushAsync(Download($"token={secret}\n", ".txt"));
        await artifacts.SettleAsync();

        var record = artifacts.Records[0];
        Assert.Equal(ArtifactKind.Download, record.Kind);
        Assert.Equal("text/plain", record.MediaType);
        Assert.Equal("web/test-1/attempt-0/downloads/001.txt", record.Path);
        Assert.Equal(ArtifactRedaction.Complete, record.Redaction);
        Assert.DoesNotContain(secret, File.ReadAllText(Path.Combine(artifacts.Dir, "downloads", "001.txt")));
    }

    [Fact]
    public async Task Redacts_kept_text_downloads_that_have_their_own_media_type()
    {
        const string secret = "markdown-download-secret-4482";
        var ledger = Redactor.For([("api-key", secret)]);
        var artifacts = ArtifactPaths.CreateAttemptArtifacts(
            new AttemptArtifactsOptions
            {
                ArtifactsRoot = NewDirectory(),
                Segments = ["web", "test-1", "attempt-0"],
                AttemptId = "attempt-1",
                Ledger = () => ledger,
            }
        );
        var route = new SessionRoute();
        AttemptDownloads.RouteDownloads(
            route.Route,
            artifacts.Sink,
            static () => new CapturedAttachment(null, static _ => { }),
            () => ledger
        );
        await route.PushAsync(Download($"token={secret}\n", "notes.md"));
        await route.PushAsync(Download($"{{\"token\":\"{secret}\"}}\n", "events.jsonl"));
        await artifacts.SettleAsync();

        Assert.Equal(2, artifacts.Records.Count);
        Assert.Equal(ArtifactKind.Download, artifacts.Records[0].Kind);
        Assert.Equal("text/markdown", artifacts.Records[0].MediaType);
        Assert.Equal("web/test-1/attempt-0/downloads/001.md", artifacts.Records[0].Path);
        Assert.Equal(ArtifactRedaction.Complete, artifacts.Records[0].Redaction);
        Assert.Equal(ArtifactKind.Download, artifacts.Records[1].Kind);
        Assert.Equal("application/x-ndjson", artifacts.Records[1].MediaType);
        Assert.Equal("web/test-1/attempt-0/downloads/002.jsonl", artifacts.Records[1].Path);
        Assert.Equal(ArtifactRedaction.Complete, artifacts.Records[1].Redaction);
        Assert.Equal("token=<secret:api-key>\n", File.ReadAllText(Path.Combine(artifacts.Dir, "downloads", "001.md")));
        Assert.Equal(
            "{\"token\":\"<secret:api-key>\"}\n",
            File.ReadAllText(Path.Combine(artifacts.Dir, "downloads", "002.jsonl"))
        );
    }

    [Fact]
    public async Task Hands_the_sink_the_label_its_own_scan_earned_so_the_sink_never_scans_the_written_file_again()
    {
        const string secret = "prescanned-download-secret-5521";
        var ledger = Redactor.For([("api-key", secret)]);
        var dir = NewDirectory();
        var route = new SessionRoute();
        var sink = new RecordingSink(dir);
        AttemptDownloads.RouteDownloads(
            route.Route,
            sink,
            static () => new CapturedAttachment(null, static _ => { }),
            () => ledger
        );
        await route.PushAsync(Download($"token={secret}\n", "export.csv"));
        await route.PushAsync(Download("binary", "archive.zip"));

        Assert.Equal(
            [ArtifactRedaction.Complete, null],
            sink.Registrations.Select(registration => registration?.Redaction)
        );
        Assert.DoesNotContain(secret, File.ReadAllText(Path.Combine(dir, "downloads", "001.csv")));
    }

    [Fact]
    public async Task Keeps_the_label_a_producer_registers_a_download_with_and_leaves_its_file_unread()
    {
        const string secret = "unscanned-download-secret-9014";
        var ledger = Redactor.For([("api-key", secret)]);
        var artifacts = ArtifactPaths.CreateAttemptArtifacts(
            new AttemptArtifactsOptions
            {
                ArtifactsRoot = NewDirectory(),
                Segments = ["web", "test-1", "attempt-0"],
                AttemptId = "attempt-1",
                Ledger = () => ledger,
            }
        );
        Directory.CreateDirectory(Path.Combine(artifacts.Dir, "downloads"));
        await File.WriteAllTextAsync(Path.Combine(artifacts.Dir, "downloads", "001.txt"), $"token={secret}\n");
        artifacts.Sink.Register(
            ArtifactKind.Download,
            "downloads/001.txt",
            new ArtifactRegistration { Redaction = ArtifactRedaction.Incomplete }
        );
        await artifacts.SettleAsync();

        Assert.Equal(ArtifactKind.Download, artifacts.Records[0].Kind);
        Assert.Equal(ArtifactRedaction.Incomplete, artifacts.Records[0].Redaction);
        // Unscanned: the sink trusted the label and never rewrote the file.
        Assert.Contains(secret, File.ReadAllText(Path.Combine(artifacts.Dir, "downloads", "001.txt")));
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
