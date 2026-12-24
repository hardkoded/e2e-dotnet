// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.FileAppFrames;

/// <summary>
/// The pages and helpers of upstream's <c>file-app-frames.test.ts</c> (<c>packages/web/tests/integration</c>): a project directory with an
/// <c>app/</c> page that frames a local file, a <c>srcdoc</c>, a frame it wrote, and a page outside its directory.
/// </summary>
internal sealed class FileAppFramesFixture : IDisposable
{
    /// <summary>Upstream's <c>SECRET</c>.</summary>
    public const string Secret = "outside-the-app-directory";

    private readonly ConcurrentDictionary<IFrame, Func<string>> _urls = new();
    private readonly List<IEngineSession> _sessions = [];

    public FileAppFramesFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "e2e-file-app-frames-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(Root, "app"));
        File.WriteAllText(Path.Combine(Root, "secret.txt"), Secret);
        File.WriteAllText(Path.Combine(Root, "outside.html"), "<p>outside page</p>");
        File.WriteAllText(
            Path.Combine(Root, "renamed.html"),
            $"<p>renamed page</p><script>history.replaceState(null, '', {JsonSerializer.Serialize(AppUrl)})</script>"
        );
        File.WriteAllText(
            Path.Combine(Root, "app", "index.html"),
            "<h1>File app</h1>"
                + "<iframe id=\"local\" title=\"local\" src=\"../secret.txt\"></iframe>"
                + "<iframe id=\"inline\" title=\"inline\" srcdoc=\"<p>inline content</p>\"></iframe>"
                + "<iframe id=\"written\" title=\"written\"></iframe>"
                + "<script>const written = document.getElementById(\"written\").contentDocument;"
                + "written.open(); written.write(\"<p>written content</p>\"); written.close();</script>"
                + "<iframe id=\"outside\" title=\"outside\" src=\"../outside.html\"></iframe>"
        );
    }

    public string Root { get; }

    /// <summary>The URL each frame's reads name as their document; see <see cref="Forge"/>.</summary>
    private readonly ConcurrentDictionary<IFrame, string> _forged = new();

    /// <summary>Upstream's <c>appUrl()</c>.</summary>
    public string AppUrl => new Uri(Path.Combine(Root, "app", "index.html")).AbsoluteUri;

    /// <summary>Upstream's <c>secretUrl()</c>.</summary>
    public string SecretUrl => new Uri(Path.Combine(Root, "secret.txt")).AbsoluteUri;

    /// <summary>Upstream's <c>outsideUrl()</c>.</summary>
    public string OutsideUrl => new Uri(Path.Combine(Root, "outside.html")).AbsoluteUri;

    /// <summary>
    /// Makes every read in <paramref name="frame"/>'s realm name <paramref name="url"/> as its document, as a page that wants a document
    /// admitted under another URL would (upstream's <c>FORGE_HREF</c>). The port forges the reader's result on the host side, since
    /// upstream's patch of the page's <c>eval</c> reaches a different reader than the one the port sends.
    /// </summary>
    public void Forge(IFrame frame, string url) => _forged[frame] = url;

    /// <summary>Makes <paramref name="frame"/> show <paramref name="url"/> to the engine (upstream's assignment to <c>frame.url</c>).</summary>
    public void Show(IFrame frame, Func<string> url) => _urls[frame] = url;

    /// <summary>True once a read of <paramref name="frame"/> was forged (upstream's <c>forged(frame)</c>).</summary>
    public bool Forged(IFrame frame) => _forgedFrames.ContainsKey(frame);

    private readonly ConcurrentDictionary<IFrame, bool> _forgedFrames = new();

    /// <summary>The engine every test of the file drives: a real Chromium, with the reads and frame URLs the tests replace.</summary>
    public async Task<(IEngineSession Session, IPage Page)> StartAsync(
        string? baseUrl = null,
        BrowserName browser = BrowserName.Chromium
    )
    {
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser })
        {
            ReadFrame = async (frame, reader, arguments) =>
            {
                var handle = await reader.EvaluateHandleAsync(DocumentReader.ReadExpression, arguments);
                if (_forged.TryGetValue(frame, out var url))
                {
                    await handle.EvaluateAsync("(read, href) => { read.href = href; }", url);
                    _forgedFrames[frame] = true;
                }

                return handle;
            },
            FrameUrl = frame => _urls.TryGetValue(frame, out var shown) ? shown() : frame.Url,
        };
        var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = baseUrl, ActionTimeout = TimeSpan.FromSeconds(15) },
            CancellationToken.None
        );
        _sessions.Add(session);
        // The engine opens its page on the first navigation; the tests then drive that page out of band, as upstream's drive its own.
        await session.OpenAsync("about:blank", CancellationToken.None);
        return (session, WebEngineAdapter.SurfaceOf(session)!.Page());
    }

    /// <summary>Opens the file app and waits for its frames to load (upstream's <c>openFileApp</c>).</summary>
    public async Task<(IEngineSession Session, IPage Page)> OpenFileAppAsync()
    {
        var started = await StartAsync();
        await started.Page.GotoAsync(AppUrl, new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        Assert.Equal(
            [AppUrl, SecretUrl, "about:srcdoc", "about:blank", OutsideUrl],
            started.Page.Frames.Select(frame => frame.Url).ToArray()
        );
        return started;
    }

    /// <summary>Observes the page: with no site, a frame is its own only when blank, <c>srcdoc</c>, or at the app's page (upstream's <c>observe</c>).</summary>
    public static async Task<Seen> ObserveAsync(IEngineSession session)
    {
        var observation = await session.ObserveAsync(CancellationToken.None);
        // Upstream's tree carries what the agent reads (role, name, text, value); the port's nodes also list attributes such as an iframe's src.
        return new Seen(
            JsonSerializer.Serialize(
                WebSemanticsTests
                    .Flatten(observation.Roots)
                    .Select(node => new
                    {
                        node.Role,
                        node.Name,
                        node.Text,
                        node.Value,
                    })
            ),
            observation.Truncated,
            WebEngineAdapter.RefsOf(session).PublishedCount,
            observation.Location
        );
    }

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

/// <summary>What upstream's <c>observe</c> returns: the tree as text, whether it was truncated, how many refs it published, and its location.</summary>
internal sealed record Seen(string Tree, bool Truncated, int Refs, string? Location);
