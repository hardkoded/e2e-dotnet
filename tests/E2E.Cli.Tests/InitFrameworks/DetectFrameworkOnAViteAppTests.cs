// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.InitFrameworks;

/// <summary>Upstream's <c>describe('detectFramework on a Vite app')</c> of <c>tests/unit/init-frameworks.test.ts</c>.</summary>
public sealed class DetectFrameworkOnAViteAppTests
{
    private const string Docs = "/reference/cli#vite-apps";

    /// <summary>The scripts <c>create vite</c> writes for its React, Vue, Svelte, Solid, Preact, and Lit templates.</summary>
    private static readonly Dictionary<string, string> ViteScripts = new()
    {
        ["dev"] = "vite",
        ["build"] = "tsc -b && vite build",
        ["preview"] = "vite preview",
    };

    private static Detection? DetectIn(FrameworkManifest manifest, Func<string, string?>? readFile = null) =>
        Frameworks.DetectFramework(new Project(manifest, readFile ?? (_ => null)));

    private static Detection? Vite(Dictionary<string, string> scripts, Func<string, string?>? readFile = null) =>
        DetectIn(new(DevDependencies: Map(("vite", "^8.3.6")), Scripts: scripts), readFile);

    private static Detection? ViteDev(string dev, Func<string, string?>? readFile = null) =>
        Vite(new() { ["dev"] = dev }, readFile);

    private static Dictionary<string, string> Map(params (string Key, string Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    private static Func<string, string?> File_(string file, string? text) => name => name == file ? text : null;

    [Fact]
    public void Starts_the_dev_server_on_5173_and_never_a_production_build_which_vite_preview_serves_elsewhere()
    {
        Assert.Equal(new FrameworkApp("Vite", Docs, "http://localhost:5173", "dev"), Vite(ViteScripts));
        Assert.Null(
            Assert
                .IsType<FrameworkApp>(
                    Vite(new Dictionary<string, string>(ViteScripts) { ["start"] = "vite preview --port 5173" })
                )
                .Production
        );
        Assert.Null(
            Frameworks.ProductionScripts(
                new(
                    DevDependencies: Map(("vite", "*")),
                    Scripts: new Dictionary<string, string>(ViteScripts) { ["start"] = "vite preview" }
                )
            )
        );
    }

    [Fact]
    public void Prefers_Next_js_in_a_project_that_lists_both()
    {
        var found = DetectIn(
            new(
                Dependencies: Map(("next", "*")),
                DevDependencies: Map(("vite", "*")),
                Scripts: Map(("dev", "next dev"), ("build", "next build"), ("start", "next start"))
            )
        );
        Assert.Equal("Next.js", Assert.IsType<FrameworkApp>(found).Framework);
    }

    [Theory]
    [InlineData("vite --port 4100", 4100)]
    [InlineData("vite --port=4100", 4100)]
    [InlineData("vite dev --port 4200", 4200)]
    [InlineData("vite serve --host", 5173)]
    [InlineData("npx vite --strictPort", 5173)]
    // Vite reads no PORT variable.
    [InlineData("PORT=4300 vite", 5173)]
    [InlineData("vite --port \"4300\"", 4300)]
    [InlineData("concurrently \"vite --port 4400\" \"tsc -b --watch\"", 4400)]
    // Vite reads only its own --port: another command's port never reaches it.
    [InlineData("node scripts/env.js --port 4000 && vite", 5173)]
    [InlineData("concurrently \"vite\" \"json-server --port 3001 db.json\"", 5173)]
    [InlineData("concurrently -n web,api \"vite --port 4500\" \"json-server -p 3001\"", 4500)]
    [InlineData("cross-env NODE_ENV=development vite --port 4600", 4600)]
    [InlineData("pnpm exec vite", 5173)]
    [InlineData("concurrently -k \"vite\" \"tsc -w\"", 5173)]
    [InlineData("bash -c \"vite --port 4300\"", 4300)]
    [InlineData("concurrently --kill-others \"vite\" \"tsc -w\"", 5173)]
    [InlineData("concurrently -r \"vite --port 4100\" \"tsc -w\"", 4100)]
    [InlineData("vite --mode \"development\" --port 4200", 4200)]
    // Vite's CLI ignores what follows `--`.
    [InlineData("vite -- --port 4100", 5173)]
    // A boolean option takes `true` or `false` as its value, which is not a root.
    [InlineData("vite --clearScreen false", 5173)]
    [InlineData("vite --strictPort true --port 4100", 4100)]
    [InlineData("vite dev --force false --cors true", 5173)]
    public void Reads_the_port_of_the_dev_script(string dev, int port)
    {
        var found = Assert.IsType<FrameworkApp>(ViteDev(dev));
        Assert.Equal($"http://localhost:{port}", found.Url);
    }

    [Theory]
    [InlineData("tsc -b --watch", "the dev script does not start the Vite dev server")]
    // Only a launcher's quoted arguments are commands.
    [InlineData("echo \"vite\"", "the dev script does not start the Vite dev server")]
    [InlineData("vite build --watch", "the dev script does not start the Vite dev server")]
    [InlineData("react-router dev", "the dev script does not start the Vite dev server")]
    [InlineData("storybook dev -p 6006", "the dev script does not start the Vite dev server")]
    [InlineData("vite --port $PORT", "init cannot read a fixed port from the dev script")]
    public void Cannot_start_an_app_whose_dev_script_is(string dev, string reason) =>
        Assert.Equal(new UnsupportedFramework("Vite", Docs, reason), ViteDev(dev));

    [Theory]
    [InlineData("export default defineConfig({ server: { port: 3000 } });")]
    [InlineData("const port = 3000;\nexport default defineConfig({ server: { port } });")]
    [InlineData("export default defineConfig({ server: { port: Number(process.env.APP_PORT) } });")]
    [InlineData("export default defineConfig({ server: { port: 5173 }, preview: { port: 4173 } });")]
    // A `//` in a string is not a comment that hides the port after it.
    [InlineData("export default defineConfig({ base: '//cdn.example.com/', server: { port: 3000 } });")]
    public void Cannot_start_an_app_whose_Vite_config_names_a_port_other_than_the_dev_port_or_one_init_cannot_read(
        string text
    )
    {
        var found = Assert.IsType<UnsupportedFramework>(Vite(ViteScripts, File_("vite.config.ts", text)));
        Assert.Equal("vite.config.ts sets a port other than 5173", found.Reason);
    }

    [Theory]
    [InlineData("export default defineConfig({ plugins: [react()] });", "vite", 5173)]
    [InlineData("export default defineConfig({ server: { port: 5173, strictPort: true } });", "vite", 5173)]
    [InlineData("export default defineConfig({ server: { port: 4100 } });", "vite --port 4100", 4100)]
    // `--port` wins over the config's port.
    [InlineData("export default defineConfig({ server: { port: 3000 } });", "vite --port 4100", 4100)]
    // Based on examples/with-vite/vite.config.ts: a comment that says "port" is not a port.
    [InlineData(
        "export default defineConfig({\n  plugins: [react()],\n  // A fixed port, so e2e.config.ts knows where the app is.\n  server: { port: 5173, strictPort: true }, /* not the preview port */\n  base: 'http://cdn.example.com//assets',\n});",
        "vite",
        5173
    )]
    public void Starts_an_app_whose_Vite_config_keeps_the_port_of_the_dev_script(string text, string dev, int port)
    {
        var found = Assert.IsType<FrameworkApp>(ViteDev(dev, File_("vite.config.mjs", text)));
        Assert.Equal($"http://localhost:{port}", found.Url);
    }

    [Theory]
    [InlineData("vite --config vite.dev.ts", "the dev script names its own Vite config")]
    [InlineData("concurrently \"vite --config vite.dev.ts\" \"tsc -w\"", "the dev script names its own Vite config")]
    [InlineData("vite web", "the dev script serves another directory")]
    [InlineData("vite serve web --port 4100", "the dev script serves another directory")]
    [InlineData("cd web && vite", "the dev script serves another directory")]
    [InlineData("vite \"web\"", "the dev script serves another directory")]
    [InlineData("vite false", "the dev script serves another directory")]
    [InlineData("vite --force web", "the dev script serves another directory")]
    [InlineData("vite -c vite.dev.ts", "the dev script names its own Vite config")]
    [InlineData("vite dev --config=vite.dev.ts", "the dev script names its own Vite config")]
    public void Cannot_read_the_config_of(string dev, string reason) =>
        Assert.Equal(reason, Assert.IsType<UnsupportedFramework>(ViteDev(dev)).Reason);

    [Fact]
    public void Reads_options_with_values_and_quoted_commands_beside_vite_as_no_root()
    {
        Assert.Equal(
            "http://localhost:4100",
            Assert.IsType<FrameworkApp>(ViteDev("vite --host 0.0.0.0 --mode staging --port 4100")).Url
        );
        Assert.Equal(
            "http://localhost:5173",
            Assert.IsType<FrameworkApp>(ViteDev("concurrently 'vite' 'tsc -b --watch'")).Url
        );
        Assert.Equal(
            "http://localhost:5173",
            Assert.IsType<FrameworkApp>(ViteDev("concurrently \"vite\" \"tailwindcss -c tw.js -w\"")).Url
        );
    }

    [Theory]
    [InlineData("laravel-vite-plugin", null, "laravel-vite-plugin")]
    [InlineData("vite-plugin-symfony", null, "vite-plugin-symfony")]
    [InlineData(null, "artisan", "artisan")]
    [InlineData(null, "manage.py", "manage.py")]
    public void Cannot_start_the_app_of_a_backend_whose_assets_Vite_serves(string? plugin, string? file, string marker)
    {
        var devDependencies = new Dictionary<string, string> { ["vite"] = "*" };
        if (plugin is not null)
        {
            devDependencies[plugin] = "*";
        }

        var found = DetectIn(new(DevDependencies: devDependencies, Scripts: Map(("dev", "vite"))), name =>
            name == file ? "" : null
        );
        Assert.Equal(
            new UnsupportedFramework(
                "Vite",
                Docs,
                $"{marker} marks a backend that serves the app, and the Vite dev server serves its assets"
            ),
            found
        );
    }

    [Fact]
    public void Cannot_start_an_app_with_no_dev_script() =>
        Assert.Equal(
            "package.json has no dev script",
            Assert.IsType<UnsupportedFramework>(Vite(new() { ["build"] = "vite build" })).Reason
        );

    [Theory]
    [InlineData("@vitejs/plugin-basic-ssl", null, "@vitejs/plugin-basic-ssl")]
    [InlineData("vite-plugin-mkcert", null, "vite-plugin-mkcert")]
    [InlineData(null, "export default defineConfig({ server: { https: { key, cert } } });", "vite.config.ts")]
    [InlineData(
        null,
        "const https = { key, cert };\nexport default defineConfig({ server: { https } });",
        "vite.config.ts"
    )]
    public void Cannot_start_an_app_whose_dev_server_serves_HTTPS(string? plugin, string? config, string source)
    {
        var devDependencies = new Dictionary<string, string> { ["vite"] = "*" };
        if (plugin is not null)
        {
            devDependencies[plugin] = "*";
        }

        var found = DetectIn(
            new(DevDependencies: devDependencies, Scripts: Map(("dev", "vite"))),
            File_("vite.config.ts", config)
        );
        Assert.Equal(
            $"{source} serves the Vite dev server over HTTPS",
            Assert.IsType<UnsupportedFramework>(found).Reason
        );
    }

    [Theory]
    [InlineData("export default defineConfig({ base: 'https://cdn.example.com/' });")]
    [InlineData("export default defineConfig({ server: { https: false } });")]
    public void Reads_a_config_as_no_HTTPS_dev_server(string config) =>
        Assert.IsType<FrameworkApp>(Vite(ViteScripts, File_("vite.config.ts", config)));
}
