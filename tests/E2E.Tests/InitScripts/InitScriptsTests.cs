// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;

namespace E2E.Tests.InitScripts;

/// <summary>
/// Init scripts: the configured <c>InitScripts</c> and <c>Browser.AddInitScriptAsync</c>
/// run in every document before its own scripts, in order, in new tabs and
/// frames, and again on each context the attempt replaces. Each page here
/// records, from its first inline script, the trail the init scripts left.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class InitScriptsTests : IDisposable
{
    private const string Boot = "<script>window.seenAtBoot = [...(window.trail ?? [])];</script>";

    private readonly string _directory = Directory.CreateTempSubdirectory("e2e-init-scripts-").FullName;

    public InitScriptsTests()
    {
        File.WriteAllText(
            FromFile,
            "const step = 'file';\nif (window.trail?.includes(step)) return;\n(window.trail ??= []).push(step);\n"
        );
    }

    private string FromFile => Path.Combine(_directory, "from-file.js");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Runs_the_configured_scripts_in_order_before_the_page_in_frames_new_tabs_and_replaced_contexts()
    {
        using var site = await StartSiteAsync();
        var initScripts = new WebInitScript[]
        {
            "const step = 'source'; (window.trail ??= []).push(step);",
            WebInitScript.FromPath(FromFile),
            WebInitScript.FromFunction(
                "(...args) => { (window.trail ??= []).push(`function:${args.length} ${navigator.language} ${matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'}`); }"
            ),
            WebInitScript.FromFunction("function method() { (window.trail ??= []).push('method'); }"),
        };
        await AttemptAsync(
            site,
            initScripts,
            async session =>
            {
                string[] expected = ["source", "file", "function:1 de-DE dark", "method"];
                await session.Screen.NavigateAsync("/framed");
                Assert.Equal(expected, await SeenAtBootAsync(session));
                Assert.Equal(
                    expected,
                    await PollAsync(session, "document.querySelector('iframe').contentWindow.seenAtBoot ?? null")
                );

                await session
                    .Web()
                    .EvaluateAsync<object>("(target) => { window.tab = window.open(target); return null; }", site.Url);
                Assert.Equal(expected, await PollAsync(session, "window.tab.seenAtBoot ?? null"));

                await session.Context.Storage.ClearAsync();

                await session.App.OpenAsync();
                await session.Screen.NavigateAsync("/");
                Assert.Equal(expected, await SeenAtBootAsync(session));
            },
            locale: "de-DE",
            colorScheme: WebColorScheme.Dark
        );
    }

    [Fact]
    public async Task Adds_a_test_script_after_the_configured_ones_from_the_next_document_on_for_the_rest_of_the_attempt()
    {
        using var site = await StartSiteAsync();
        await AttemptAsync(site, ["(window.trail ??= []).push('config');"], async session =>
        {
            await session.Screen.NavigateAsync("/");
            var wallet = new CountingWallet();
            await session
                .Web()
                .AddInitScriptAsync(
                    WebInitScript.FromFunction(
                        "(wallet) => { (window.trail ??= []).push(`wallet:${wallet.address}`); }"
                    ),
                    wallet
                );
            Assert.Equal(["config"], await SeenAtBootAsync(session));
            await session.Web().ReloadAsync();
            Assert.Equal(["config", "wallet:0xab1"], await SeenAtBootAsync(session));

            await session.Web().AddInitScriptAsync(WebInitScript.FromFunction("() => { JSON.parse = () => ({}); }"));
            var arg = System.Text.Json.JsonDocument.Parse("""{"__proto__":{"own":true}}""").RootElement;
            await session
                .Web()
                .AddInitScriptAsync(
                    WebInitScript.FromFunction(
                        "(value) => { (window.trail ??= []).push(`own __proto__:${String(Object.hasOwn(value, '__proto__'))}`); }"
                    ),
                    arg
                );
            await session.Web().AddInitScriptAsync(WebInitScript.FromPath(FromFile));
            await session.Context.Storage.ClearAsync();
            await session.App.OpenAsync();
            await session.Screen.NavigateAsync("/");
            Assert.Equal(["config", "wallet:0xab1", "own __proto__:true", "file"], await SeenAtBootAsync(session));
        });
        await AttemptAsync(site, null, async session =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Empty(await SeenAtBootAsync(session));
        });
    }

    [Fact]
    public async Task Refuses_a_script_it_cannot_run_and_a_secret_argument()
    {
        using var site = await StartSiteAsync();
        await AttemptAsync(site, null, async session =>
        {
            var argument = await Assert.ThrowsAsync<TestException>(() =>
                session.Web().AddInitScriptAsync("window.x = 1", 3)
            );
            Assert.Equal("INVALID_ARGUMENT", argument.Code);
            Assert.Matches("only with a function", argument.Message);
            var missing = await Assert.ThrowsAsync<TestException>(() =>
                session.Web().AddInitScriptAsync(WebInitScript.FromPath("missing.js"))
            );
            Assert.Equal("INVALID_ARGUMENT", missing.Code);
            Assert.Matches(@"missing\.js \(ENOENT\)", missing.Message);
            var secret = await Assert.ThrowsAsync<TestException>(() =>
                session
                    .Web()
                    .AddInitScriptAsync(
                        WebInitScript.FromFunction("() => undefined"),
                        Secret.Create("key", "s3cret-value")
                    )
            );
            Assert.Equal("POLICY_DENIED", secret.Code);
        });
    }

    [Fact]
    public async Task Fails_the_run_and_a_worker_with_INVALID_CONFIG_when_a_configured_file_cannot_be_read()
    {
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Headless = true,
                InitScripts = [WebInitScript.FromPath(Path.Combine(_directory, "nope.js"))],
            }
        );
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            engine.StartAsync(new EngineStartOptions(), CancellationToken.None)
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Matches(@"^initScripts\[0\] path cannot be read: .*nope\.js \(ENOENT\)$", error.Message);
    }

    /// <summary>An argument whose getter counts its reads, as upstream's <c>get address()</c> does.</summary>
    private sealed class CountingWallet
    {
        private int _issued;

        [System.Text.Json.Serialization.JsonPropertyName("address")]
        public string Address => "0xab" + ++_issued;
    }

    // .NET-only: no upstream it. A JavaScript string may hold a lone surrogate, which upstream's JSON.stringify passes through.
    [Fact]
    public async Task Passes_an_argument_that_holds_a_lone_surrogate()
    {
        using var site = await StartSiteAsync();
        await AttemptAsync(site, null, async session =>
        {
            await session
                .Web()
                .AddInitScriptAsync(
                    WebInitScript.FromFunction("(value) => { (window.trail ??= []).push(JSON.stringify(value)); }"),
                    System.Text.Json.JsonElement.Parse("""["a\ud800"]""")
                );
            await session.Screen.NavigateAsync("/");
            Assert.Equal(["""["a\ud800"]"""], await SeenAtBootAsync(session));
        });
    }

    // .NET-only: no upstream it. A C# string may hold a lone surrogate too.
    [Fact]
    public async Task Passes_a_string_argument_that_holds_a_lone_surrogate()
    {
        using var site = await StartSiteAsync();
        await AttemptAsync(site, null, async session =>
        {
            await session
                .Web()
                .AddInitScriptAsync(
                    WebInitScript.FromFunction("(value) => { (window.trail ??= []).push(JSON.stringify(value)); }"),
                    new[] { "a\ud800" }
                );
            await session.Screen.NavigateAsync("/");
            Assert.Equal(["""["a\ud800"]"""], await SeenAtBootAsync(session));
        });
    }

    // .NET-only: no upstream it. A parsed JsonNode cannot write a lone surrogate by itself.
    [Fact]
    public async Task Passes_a_parsed_node_argument_that_holds_a_lone_surrogate()
    {
        using var site = await StartSiteAsync();
        await AttemptAsync(site, null, async session =>
        {
            await session
                .Web()
                .AddInitScriptAsync(
                    WebInitScript.FromFunction("(value) => { (window.trail ??= []).push(JSON.stringify(value)); }"),
                    System.Text.Json.Nodes.JsonNode.Parse("""{"\ud800":"a\ud800"}""")
                );
            await session.Screen.NavigateAsync("/");
            Assert.Equal(["""{"\ud800":"a\ud800"}"""], await SeenAtBootAsync(session));
        });
    }

    private static Task<TinySite> StartSiteAsync()
    {
        return TinySite.StartAsync(context =>
            TinySite.RespondAsync(
                context,
                context.Request.Url!.AbsolutePath == "/framed"
                    ? "<!doctype html><html><head>" + Boot + "</head><body><iframe src=\"/\"></iframe></body></html>"
                    : "<!doctype html><html><head>" + Boot + "</head><body><h1>Home</h1></body></html>"
            )
        );
    }

    private static async Task<string[]> SeenAtBootAsync(E2ESession session) =>
        await session.Web().EvaluateAsync<string[]>("window.seenAtBoot ?? null")
        ?? throw new InvalidOperationException("The boot script did not run.");

    // A frame or tab loads on its own schedule; read it once its boot script ran.
    private static async Task<string[]> PollAsync(E2ESession session, string expression)
    {
        for (var tries = 0; tries < 50; tries++)
        {
            if (await session.Web().EvaluateAsync<string[]>(expression) is { } seen)
            {
                return seen;
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException("The boot script did not run: " + expression);
    }

    private static async Task AttemptAsync(
        TinySite site,
        IReadOnlyList<WebInitScript>? initScripts,
        Func<E2ESession, Task> body,
        string? locale = null,
        WebColorScheme? colorScheme = null
    )
    {
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(
                        new WebEngineOptions
                        {
                            Headless = true,
                            InitScripts = initScripts,
                            Locale = locale,
                            ColorScheme = colorScheme,
                        }
                    )
                ),
                HookApp = HookApps.At(site.Url),
                BaseUrl = site.Url,
                TestTitle = "web > init scripts",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await using (session)
        {
            Exception? error = null;
            try
            {
                await body(session);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            session.Complete(error);
            Assert.Null(error);
        }
    }
}
