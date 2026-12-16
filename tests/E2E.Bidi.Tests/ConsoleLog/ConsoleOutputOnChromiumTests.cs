// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;
using E2E.Engine;
using WebDriverBiDi.BrowsingContext;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.ConsoleLog;

/// <summary>
/// Ported from <c>describe('console output on Chromium')</c> in upstream's <c>packages/bidi/tests/integration/console-log.test.ts</c>: what a page
/// logs on Chromium reaches the handle from a real browser, through the mapper's DevTools events: console calls whose <c>%</c> specifiers the
/// mapper's own formatter cannot fill, an object holding a secret too long for V8's preview, a service worker's line, an error nothing caught, and a
/// thrown string holding a secret with a colon. A service worker's uncaught error is left out, as <c>web()</c> leaves it out.
/// The tests read the app log of the report (<c>attempt.appLog</c>), the secret ledger's redaction (<c>&lt;secret:database&gt;</c> for the thrown
/// string) included.
/// </summary>
[Trait("TestCategory", "RealModel")]
public sealed class ConsoleOutputOnChromiumTests : IAsyncLifetime
{
    private static readonly string Secret = string.Concat(Enumerable.Repeat("k7Qp2Lx9Vm4Tz8Wc1Rb6Ny3Hd5Fj0Gs", 6));

    private const string Database = "postgres://admin:pw@db/app";

    private static readonly string Page = $$"""
        <!doctype html><title>Console</title><p role="status">Idle</p><script>
          console.warn('state', { count: 2, token: '{{Secret}}' }, [1, , 3]);
          console.log('%cstack', 'color: red', 'extra');
          console.log('https://example.com/%d0%bf');
          setTimeout(() => { throw new Error('request failed\n    at checkout line 5'); });
          setTimeout(() => { throw '{{Database}}'; });
          navigator.serviceWorker.register('/sw.js');
        </script>
        """;

    private const string ServiceWorker =
        "console.log('from the service worker'); setTimeout(() => { throw new Error('service boom'); });";

    private HttpListener _server = null!;
    private string _origin = "";
    private BidiWorker _worker = null!;
    private BidiSurface _surface = null!;
    private readonly Heard _heard = new();

    public async Task InitializeAsync()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _origin = $"http://localhost:{port}";
        _server = new HttpListener();
        _server.Prefixes.Add($"{_origin}/");
        _server.Start();
        _ = Task.Run(ServeAsync);

        var options = BidiOptionsResolver.ResolveOptions(
            new BidiOptions
            {
                Browser = BrowserName.Chromium,
                ExecutablePath = Environment.GetEnvironmentVariable("E2E_BIDI_EXECUTABLE_PATH") is { Length: > 0 } path
                    ? path
                    : null,
                Args = Environment.GetEnvironmentVariable("E2E_BIDI_NO_SANDBOX") == "1" ? ["--no-sandbox"] : null,
            }
        );
        _worker = await BidiWorker.StartAsync(options, Fake.StartOptions(false, CancellationToken.None));
        _surface = await _worker.OpenSurfaceAsync(Fake.Listening(_heard));
        await _surface.NavigateAsync(_origin + "/", ReadinessState.Complete, Fake.Operation(30_000), "goto");
        // The page logs three lines and throws two errors; the service worker adds a line, and its error is dropped.
        await Fake.WaitForAsync(() => _heard.Events.Count >= 6, 30_000);
    }

    public async Task DisposeAsync()
    {
        await _surface.DisposeAsync(Fake.Cleanup);
        await _worker.DisposeAsync(Fake.Cleanup);
        _server.Close();
    }

    private async Task ServeAsync()
    {
        while (_server.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _server.GetContextAsync();
            }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            var isWorker = context.Request.Url!.AbsolutePath == "/sw.js";
            var body = Encoding.UTF8.GetBytes(isWorker ? ServiceWorker : Page);
            context.Response.ContentType = isWorker ? "text/javascript" : "text/html";
            context.Response.ContentLength64 = body.Length;
            await context.Response.OutputStream.WriteAsync(body);
            context.Response.Close();
        }
    }

    private static string Line(EngineEvent each) =>
        each switch
        {
            EngineEvent.Console console => $"console {console.Level.ToString().ToLowerInvariant()} {console.Text}",
            EngineEvent.PageError error => $"error error {error.Text}",
            _ => "",
        };

    // The secret ledger redacts the secret in a line the report writes.
    private static string Redacted(string line) => line.Replace(Database, "<secret:database>");

    [Fact]
    public void Keeps_the_browser_open_and_puts_each_call_in_the_report_as_Playwright_writes_it_with_the_errors_nothing_caught_and_a_service_worker_line()
    {
        var logged = _heard
            .Events.Select(Line)
            .Where(line => line.Length > 0)
            .Select(Redacted)
            .Order(StringComparer.Ordinal);
        Assert.Equal(
            new[]
            {
                $"console info %cstack color: red extra (at {_origin}/:3)",
                $"console info https://example.com/%d0%bf (at {_origin}/:4)",
                $"console warning state {{count: 2, token: …}} [1, empty, 3] (at {_origin}/:2)",
                $"console info from the service worker (at {_origin}/sw.js:1)",
                // A message line that reads like a frame is taken for the top frame, as web() takes it.
                "error error Error: request failed at checkout line 5",
                // The report writes this as <secret:database>, once the ledger redacts it.
                "error error : <secret:database>",
            }.Order(StringComparer.Ordinal),
            logged
        );
    }

    [Fact]
    public void Puts_no_part_of_a_secret_V8_shortened_in_a_preview_in_the_report()
    {
        var text = string.Join("\n", _heard.Events.Select(Line).Select(Redacted));
        var secret = Secret;
        for (var start = 0; start + 8 <= secret.Length; start++)
        {
            Assert.DoesNotContain(secret.Substring(start, 8), text, StringComparison.Ordinal);
        }
    }
}
