// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using E2E.Tests.BrowserProvider;
using Microsoft.Playwright;

namespace E2E.Tests.TargetApp;

/// <summary>The app under test is the target's: <c>web()</c> checks the target's <c>app</c> for what a browser needs.</summary>
public sealed class WebAndTheTargetAppTests
{
    // Partial: upstream also refuses `app.identity` in web(), which moves to the target in e2e-inc/e2e#3168's identity part (#4275).
    [Fact]
    public void Partial_Needs_a_destination_on_the_target_and_refuses_the_fields_of_an_installed_device_app()
    {
        var web = new WebEngine();
        ValidateWeb(web, new AppConfig { Url = "http://localhost:3000" });
        var missing = Assert.Throws<ConfigurationException>(() => ValidateWeb(web, new AppConfig()));
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains("needs app.url", missing.Message, StringComparison.Ordinal);
        foreach (var key in new[] { "bundleId", "appPath", "launchArguments", "linkBase" })
        {
            var app = key switch
            {
                "bundleId" => new AppConfig { Url = "http://localhost:3000", BundleId = "x" },
                "appPath" => new AppConfig { Url = "http://localhost:3000", AppPath = "x" },
                "linkBase" => new AppConfig { Url = "http://localhost:3000", LinkBase = "x" },
                _ => new AppConfig { Url = "http://localhost:3000", LaunchArguments = ["-x"] },
            };
            var error = Assert.Throws<ConfigurationException>(() => ValidateWeb(web, app));
            Assert.Equal(
                $"declares app.{key}, which describes an installed device app; a web() target opens app.url",
                error.Message
            );
        }
    }

    [Fact]
    public void Identifies_a_fixed_app_by_its_normalized_URL_and_a_service_by_name()
    {
        Assert.Equal("https://shop.test/store", Identity(new AppConfig { Url = "https://SHOP.test:443/a/../store" }));
        Assert.Null(TargetApps.Validate("web", new WebEngine(), new AppConfig { Url = "file:///tmp/site/index.html" }));
        Assert.Equal("service:frontend", Identity(new AppConfig { Service = "frontend" }));

        static string? Identity(AppConfig app) => TargetApps.ResolveTargetApp("web", app, Path.GetTempPath()).Identity;
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "")]
    [InlineData(null, "  ")]
    [InlineData("https://shop.test", "frontend")]
    public void Refuses_an_invalid_destination(string? url, string? service)
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            ValidateWeb(new WebEngine(), new AppConfig { Url = url, Service = service })
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    // `service: 7` is a config file's to write: the property is a string in code.
    [Fact]
    public void Refuses_an_invalid_destination_a_service_that_is_not_a_string()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            E2EConfig.Parse(
                """{ "targets": [{ "name": "web", "platform": "web", "app": { "service": 7 } }] }""",
                Path.GetTempPath(),
                _ => null
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    // .NET-only: upstream removed `app.command`, which the port keeps until its engine factories take `app` (#4276).
    [Fact]
    public void Refuses_app_command_beside_app_service()
    {
        var app = new AppConfig
        {
            Service = "frontend",
            Command = new CommandConfig { Executable = "node" },
        };
        var error = Assert.Throws<ConfigurationException>(() =>
            TargetApps.ResolveTargetApp("web", app, Path.GetTempPath())
        );
        Assert.Contains("takes no app.command beside it", error.Message, StringComparison.Ordinal);
    }

    // Partial: upstream also reads the started worker's credential scope, which the port's engine keeps to itself (#4276).
    [Fact]
    public async Task Partial_Resolves_each_service_URL_at_startup_and_scopes_credentials_to_its_origin()
    {
        var config = ServedConfig();
        foreach (var port in new[] { 3000, 4000 })
        {
            var origin = $"http://localhost:{port}";
            var served = await StartAsync(config, Services(new { url = $"{origin}/store" }));
            var app = TargetApps.EngineAppInfoOf(TargetApps.ResolveTargetApp("web", served.App, Path.GetTempPath()));
            Assert.Equal(origin, app.Origin);
            Assert.Equal("localhost", app.Site);
            Assert.Equal($"{origin}/store", app.Base?.Href);
            Assert.Equal(["frontend"], served.Needs);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"url\"")]
    [InlineData("{}")]
    [InlineData("""{ "url": 12 }""")]
    [InlineData("""{ "url": " " }""")]
    [InlineData("""{ "url": "ftp://shop.test" }""")]
    [InlineData("""{ "url": "file:///tmp/index.html" }""")]
    public async Task Rejects_service_result_when_the_worker_starts(string? frontend)
    {
        var services = frontend is null
            ? ServiceValues.Empty
            : Services(System.Text.Json.Nodes.JsonNode.Parse(frontend)!);
        var error = await Assert.ThrowsAsync<ConfigurationException>(() => StartAsync(ServedConfig(), services));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("frontend", error.Message, StringComparison.Ordinal);
    }

    private static E2EConfig ServedConfig() =>
        E2EConfig.Parse(
            """{ "targets": [{ "name": "web", "platform": "web", "app": { "service": "frontend" } }] }""",
            Path.GetTempPath(),
            _ => null
        );

    // The run's start of the target over services that already run, where upstream starts the engine's worker over them.
    private static Task<TargetConfig> StartAsync(E2EConfig config, ServiceValues services) =>
        E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None, services: services);

    private static ServiceValues Services(object frontend) =>
        new(new Dictionary<string, object>(StringComparer.Ordinal) { ["frontend"] = frontend });

    [Fact]
    public void Declares_that_it_opens_a_file_app_in_a_browser_it_launches_itself_and_with_no_credentials_to_scope()
    {
        // The harness reads the URL and says so; the engine never parses the scheme itself.
        var info = new EngineValidateOptions { FileApp = true };
        var app = new EngineAppDeclaration { Url = "file:///tmp/site/index.html" };
        static ConfigurationException Refused(IEngine engine, EngineAppDeclaration app, EngineValidateOptions info)
        {
            var error = Assert.Throws<ConfigurationException>(() => engine.Validate(app, info));
            Assert.Equal("INVALID_CONFIG", error.Code);
            return error;
        }

        foreach (var browser in new[] { BrowserName.Chromium, BrowserName.Firefox, BrowserName.Webkit })
        {
            var engine = new WebEngine(new WebEngineOptions { BrowserName = browser });
            ((IEngine)engine).Validate(app, info);
        }

        var hosted = new InlineProvider("hosted", _ =>
            Task.FromResult(new BrowserLease { Id = "s", CdpEndpoint = "ws://localhost:9222" })
        );
        Assert.Contains(
            "opens a file app.url, which browser provider \"hosted\" cannot read",
            Refused(new WebEngine(new WebEngineOptions { Browser = hosted }), app, info).Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "web({ connect }) attaches to a browser that may run on another machine",
            Refused(
                new WebEngine(
                    new WebEngineOptions
                    {
                        Connect = new WebConnectOptions
                        {
                            CdpEndpoint = _ => Task.FromResult(new CdpTarget { Endpoint = "ws://localhost:9222" }),
                        },
                    }
                ),
                app,
                info
            ).Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "web({ headers }) always goes to the app's origin, which a file does not have",
            Refused(
                new WebEngine(
                    new WebEngineOptions { Headers = new Dictionary<string, string> { ["x-preview"] = "synthetic" } }
                ),
                app,
                info
            ).Message,
            StringComparison.Ordinal
        );
        // app.basicAuth beside a file url is core's refusal, before validate (AppDeclaration's basicAuth tests).
        // A host named file is not a file app: the harness says nothing, and the options stand.
        (
            (IEngine)
                new WebEngine(
                    new WebEngineOptions
                    {
                        Browser = hosted,
                        Headers = new Dictionary<string, string> { ["x-preview"] = "synthetic" },
                    }
                )
        ).Validate(new EngineAppDeclaration { Url = "file:8443/report" }, new EngineValidateOptions());
    }

    [Fact]
    public void Takes_the_permissions_its_browser_grants_and_grants_only()
    {
        const string url = "http://localhost:3000";
        static AppConfig Of(string name, AppPermissionState state) =>
            new()
            {
                Url = url,
                Permissions = new Dictionary<string, AppPermissionState> { [name] = state },
            };
        static ConfigurationException Refused(WebEngine engine, AppConfig app)
        {
            var error = Assert.Throws<ConfigurationException>(() => ValidateWeb(engine, app));
            Assert.Equal("INVALID_CONFIG", error.Code);
            return error;
        }

        ValidateWeb(
            new WebEngine(),
            new AppConfig
            {
                Url = url,
                Permissions = new Dictionary<string, AppPermissionState>
                {
                    ["clipboard-read"] = AppPermissionState.Grant,
                    ["clipboard-write"] = AppPermissionState.Grant,
                },
            }
        );
        ValidateWeb(
            new WebEngine(new WebEngineOptions { BrowserName = BrowserName.Webkit }),
            Of("clipboard-read", AppPermissionState.Grant)
        );
        Assert.Contains(
            "app.permissions on firefox has unknown key \"clipboard-read\"",
            Refused(
                new WebEngine(new WebEngineOptions { BrowserName = BrowserName.Firefox }),
                Of("clipboard-read", AppPermissionState.Grant)
            ).Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "did you mean \"clipboard-write\"",
            Refused(new WebEngine(), Of("clipboard-wirte", AppPermissionState.Grant)).Message,
            StringComparison.Ordinal
        );
        foreach (var state in new[] { AppPermissionState.Deny, AppPermissionState.Reset })
        {
            Assert.Equal(
                $"app.permissions.camera is {state.ToString().ToLowerInvariant()}, but a web() target only grants; leave the permission out instead",
                Refused(new WebEngine(), Of("camera", state)).Message
            );
        }
    }

    [Fact]
    public void Takes_all_on_every_browser_granting_each_permission_that_browser_grants()
    {
        foreach (var browser in new[] { BrowserName.Chromium, BrowserName.Firefox, BrowserName.Webkit })
        {
            ValidateWeb(
                new WebEngine(new WebEngineOptions { BrowserName = browser }),
                new AppConfig { Url = "http://localhost:3000", AllPermissions = true }
            );
        }

        Assert.Equal(
            ["geolocation", "local-network-access", "notifications", "persistent-storage", "push", "screen-wake-lock"],
            WebPermissions.GrantedPermissions(BrowserName.Firefox, null, allPermissions: true)
        );
        Assert.Contains("clipboard-read", WebPermissions.GrantedPermissions(BrowserName.Chromium, null, true));
        Assert.Equal(
            ["camera"],
            WebPermissions.GrantedPermissions(
                BrowserName.Webkit,
                new Dictionary<string, AppPermissionState> { ["camera"] = AppPermissionState.Grant },
                false
            )
        );
        Assert.Empty(
            WebPermissions.GrantedPermissions(BrowserName.Webkit, new Dictionary<string, AppPermissionState>(), false)
        );
        Assert.True(((IEngine)new WebEngine()).GrantsAllPermissions);
    }

    [Fact]
    public async Task Leaves_out_for_all_only_a_permission_an_older_browser_refuses_as_unknown_and_grants_the_rest()
    {
        // An older Chrome over CDP does not know localNetworkAccess, and refuses the whole call over it.
        var held = new List<string>();
        var context = OlderChrome(held);
        var all = WebPermissions.GrantedPermissions(BrowserName.Chromium, null, allPermissions: true);
        await WebPermissions.GrantPermissionsAsync(context, all, skipUnknown: true);
        Assert.Contains("clipboard-read", held);
        Assert.DoesNotContain("local-network-access", held);
        Assert.Equal(all.Count - 1, held.Count);

        // A named grant keeps the refusal, since the user can drop the name.
        var error = await Assert.ThrowsAsync<PlaywrightException>(() =>
            WebPermissions.GrantPermissionsAsync(
                OlderChrome([]),
                ["geolocation", "local-network-access"],
                skipUnknown: false
            )
        );
        Assert.Contains("Unknown permission type: localNetworkAccess", error.Message, StringComparison.Ordinal);

        // Any other failure is not an unknown name: it propagates, whatever the list.
        var broken = BrowserContextDouble.Create(_ =>
            throw new PlaywrightException("Target page, context or browser has been closed")
        );
        var closed = await Assert.ThrowsAsync<PlaywrightException>(() =>
            WebPermissions.GrantPermissionsAsync(broken, all, skipUnknown: true)
        );
        Assert.Contains("has been closed", closed.Message, StringComparison.Ordinal);
    }

    private static IBrowserContext OlderChrome(List<string> held) =>
        BrowserContextDouble.Create(
            names =>
            {
                held.AddRange(names);
                if (held.Contains("local-network-access"))
                {
                    throw new PlaywrightException(
                        "browserContext.grantPermissions: Unknown permission type: localNetworkAccess"
                    );
                }
            },
            held.Clear
        );

    private static void ValidateWeb(WebEngine engine, AppConfig app) =>
        ((IEngine)engine).Validate(TargetApps.EngineAppDeclarationOf("web", app), new EngineValidateOptions());

    /// <summary>A browser context holding only <c>grantPermissions</c> and <c>clearPermissions</c>, the two calls upstream's fake context has.</summary>
    private class BrowserContextDouble : DispatchProxy
    {
        private Action<IReadOnlyList<string>> _grant = _ => { };
        private Action _clear = () => { };

        public static IBrowserContext Create(Action<IReadOnlyList<string>> grant, Action? clear = null)
        {
            var context = Create<IBrowserContext, BrowserContextDouble>();
            var double_ = (BrowserContextDouble)(object)context;
            double_._grant = grant;
            double_._clear = clear ?? (() => { });
            return context;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IBrowserContext.GrantPermissionsAsync):
                    _grant([.. (IEnumerable<string>)args![0]!]);
                    return Task.CompletedTask;
                case nameof(IBrowserContext.ClearPermissionsAsync):
                    _clear();
                    return Task.CompletedTask;
                default:
                    throw new NotSupportedException(targetMethod?.Name);
            }
        }
    }
}
