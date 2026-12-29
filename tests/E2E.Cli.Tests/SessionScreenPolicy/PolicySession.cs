// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Session;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Tests.SessionScreenPolicy;

/// <summary>
/// A session open on a fake engine, for upstream's <c>catalog()</c> of <c>session-screen-policy.test.ts</c>. .NET-only: the port's catalog
/// takes a live session, so the tools are called through a host rather than over fakes of the context and locator.
/// </summary>
internal sealed class PolicySession : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-screen-policy-").FullName;
    private readonly SessionHost _host;
    private string _id = "";

    private PolicySession(FakeEngine engine, bool fileApp)
    {
        var url = fileApp ? new Uri(Path.Combine(_dir, "site", "index.html")).AbsoluteUri : "http://127.0.0.1:4599";
        var config = $$"""{ "targets": [{ "platform": "web", "app": { "url": "{{url}}" } }] }""";
        _host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = _ => Path.Combine(_dir, "e2e.config.json"),
                LoadConfig = _ => Task.FromResult(E2EConfig.Parse(config, _dir)),
                CreateEngineDefinition = (_, _) => engine.Engine,
                Log = (_, _) => { },
            }
        );
    }

    public static async Task<PolicySession> OpenAsync(FakeEngine engine, bool fileApp)
    {
        var session = new PolicySession(engine, fileApp);
        string text = await session._host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        session._id = text.Split("Session ")[1].Split(' ')[0];
        return session;
    }

    public Task<CallResultWithMeta> CallAsync(string tool, string arguments)
    {
        using var document = System.Text.Json.JsonDocument.Parse(arguments);
        return _host.CallAsync(_id, tool, document.RootElement.Clone(), CancellationToken.None);
    }

    public static string Text(CallToolResult result) =>
        string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    public async ValueTask DisposeAsync()
    {
        await _host.CloseAllAsync("done");
        _host.Dispose();
        Directory.Delete(_dir, recursive: true);
    }
}
