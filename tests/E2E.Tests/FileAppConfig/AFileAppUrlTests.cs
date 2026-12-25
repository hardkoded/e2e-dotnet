// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.FileAppConfig;

/// <summary>How a target resolves when its <c>app.url</c> is a file: no host, so no site, origin, port, or readiness poll (upstream's <c>describe('a file app.url')</c>).</summary>
public sealed class AFileAppUrlTests
{
    private const string Url = "file:///tmp/e2e-file-app/site/index.html";

    /// <summary>An engine whose <c>validate</c> accepts any app, a file one included.</summary>
    private static readonly FilesEngine FileEngine = new("files");

    /// <summary>The app a target named <c>web</c> resolves to from what its config declares.</summary>
    private static ResolvedApp Resolve(AppConfig declared)
    {
        TargetApps.CheckTargetApp(Target(declared), FileEngine.Handle);
        return TargetApps.ResolveTargetApp("web", declared);
    }

    private static TargetConfig Target(AppConfig app) =>
        new()
        {
            Name = "web",
            Platform = "web",
            App = app,
        };

    [Fact]
    public void Resolves_with_no_site_or_origin_as_a_test_environment_identified_by_the_file()
    {
        var app = Resolve(new AppConfig { Url = Url });
        Assert.Equal(Url, app.Base?.Href);
        Assert.Null(app.Site);
        Assert.Equal("test", app.Environment);
        Assert.Equal(
            "site/index.html",
            TargetApps.ResolveTargetIdentity(
                "web",
                new WebEngineAdapter(),
                Path.GetDirectoryName(Path.GetDirectoryName(new Uri(Url).LocalPath))!,
                null,
                new AppConfig { Url = Url }
            )
        );
        Assert.Equal(
            new EngineAppInfo { Base = E2E.Internal.Urls.NormalizeBaseUrl(Url) },
            TargetApps.EngineAppInfoOf(app)
        );
        Assert.Null(TargetApps.EngineAppInfoOf(app).Origin);
    }

    [Fact]
    public void Keeps_the_origin_and_site_of_an_http_app()
    {
        var app = Resolve(new AppConfig { Url = "https://app.example.com/shop" });
        Assert.Equal(
            new EngineAppInfo
            {
                Base = E2E.Internal.Urls.NormalizeBaseUrl("https://app.example.com/shop"),
                Origin = "https://app.example.com",
                Site = "example.com",
            },
            TargetApps.EngineAppInfoOf(app)
        );
    }

    [Fact]
    public void Is_refused_when_the_engines_validate_refuses_a_file_app_prefixed_with_the_target()
    {
        var plain = new FilesEngine("plain", (_, options) =>
        {
            if (options.FileApp)
            {
                throw new Exception("engine \"plain\" opens no app from this machine's disk");
            }
        });
        var error = Assert.Throws<ConfigurationException>(() =>
            TargetApps.CheckTargetApp(Target(new AppConfig { Url = Url }), plain.Handle)
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("target \"web\": engine \"plain\" opens no app from this machine's disk", error.Message);
        TargetApps.CheckTargetApp(Target(new AppConfig { Url = "https://app.example.com" }), plain.Handle);
    }

    [Fact]
    public void Tells_the_engine_it_is_a_file_app_by_the_harnesss_own_reading_of_the_URL()
    {
        var seen = new List<EngineValidateOptions>();
        var engine = new FilesEngine("files", (_, info) =>
        {
            seen.Add(info);
        });
        foreach (
            var url in new[]
            {
                Url,
                "FILE:/tmp/e2e-file-app/site/index.html",
                "https://app.example.com",
                // file:8443/report is the host file on port 8443, as it was before file apps.
                "file:8443/report",
            }
        )
        {
            TargetApps.CheckTargetApp(Target(new AppConfig { Url = url }), engine.Handle);
        }

        Assert.Equal(
            [
                new EngineValidateOptions { FileApp = true },
                new EngineValidateOptions { FileApp = true },
                new EngineValidateOptions(),
                new EngineValidateOptions(),
            ],
            seen
        );
    }

    [Fact]
    public void Keeps_a_host_named_file_an_https_app_with_the_web_engines_headers()
    {
        var web = new WebEngineAdapter(
            new WebEngineOptions { Headers = new Dictionary<string, string> { ["x-preview"] = "synthetic" } }
        );
        var declared = new AppConfig { Url = "file:8443/report" };
        TargetApps.CheckTargetApp(Target(declared), web);
        var app = TargetApps.ResolveTargetApp("web", declared);
        Assert.Equal("https://file:8443/report", app.Base?.Href);
        Assert.Equal("https://file:8443", TargetApps.EngineAppInfoOf(app).Origin);
    }
}
