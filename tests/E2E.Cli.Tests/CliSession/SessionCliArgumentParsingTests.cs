// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using E2E.Cli.Session;
using E2E.Cli.Session.Daemon;
using E2E.Cli.SessionTools;
using E2E.Engine;

namespace E2E.Cli.Tests.CliSession;

/// <summary>Upstream's <c>describe('session CLI argument parsing')</c> of <c>tests/unit/cli-session.test.ts</c>.</summary>
public sealed class SessionCliArgumentParsingTests : IDisposable
{
    private readonly List<string> _temps = [];

    private string MakeTemp(string prefix)
    {
        var dir = Directory.CreateTempSubdirectory(prefix).FullName;
        _temps.Add(dir);
        return dir;
    }

    [SlopwatchSuppress("SW003", "Best-effort cleanup of temporary files after the test ends")]
    public void Dispose()
    {
        foreach (var dir in _temps)
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // A daemon or browser may still be closing; temp directories are not worth a failed test.
            }
        }
    }

    [Fact]
    public void Parses_engine_as_a_package_name_or_FactoryRef_JSON_and_rejects_invalid_JSON_without_echoing_excerpts()
    {
        Assert.Equal("@e2e-dev/web", SessionArgs.ParseEngineOption("@e2e-dev/web").Package);
        var parsed = SessionArgs.ParseEngineOption("""{"package":"@e2e-dev/mobile","options":{"platform":"ios"}}""");
        Assert.Equal("@e2e-dev/mobile", parsed.Package);
        Assert.NotNull(parsed.Options);
        Assert.Equal("ios", parsed.Options.Value.GetProperty("platform").GetString());

        Assert.Throws<ConfigurationException>(() => SessionArgs.ParseEngineOption(""));
        var invalid = Assert.Throws<ConfigurationException>(() => SessionArgs.ParseEngineOption("{bad-secret-excerpt"));
        Assert.Contains("must be a valid JSON object", invalid.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("bad-secret-excerpt", invalid.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Merges_app_and_url_resolves_relative_appPath_and_refuses_duplicates()
    {
        var cwd = MakeTemp("e2e-app-");
        var fromUrl = SessionArgs.ParseAppOptions(null, "http://localhost:3000", cwd);
        Assert.NotNull(fromUrl);
        Assert.Equal("http://localhost:3000", fromUrl.Value.GetProperty("url").GetString());
        var fromApp = SessionArgs.ParseAppOptions("""{"appPath":"build/App.app"}""", null, cwd);
        Assert.NotNull(fromApp);
        Assert.Equal(Path.GetFullPath("build/App.app", cwd), fromApp.Value.GetProperty("appPath").GetString());
        var duplicate = Assert.Throws<ConfigurationException>(() =>
        {
            _ = SessionArgs.ParseAppOptions("""{"url":"http://a"}""", "http://b", cwd);
        });
        Assert.Contains("both --app and --url", duplicate.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validates_mutually_exclusive_open_option_combinations_locally()
    {
        var hints = SessionHints.For(SessionGateway.Cli);
        Assert.Contains(
            "--config names part of a config file",
            Assert
                .Throws<ConfigurationException>(() =>
                    OpenSessionSchema.Validate(
                        new E2E.Cli.Session.OpenSessionOptions
                        {
                            Engine = new EngineRef("@e2e-dev/web"),
                            Config = "e2e.config.json",
                        },
                        hints
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "--test names part of a config file",
            Assert
                .Throws<ConfigurationException>(() =>
                    OpenSessionSchema.Validate(
                        new E2E.Cli.Session.OpenSessionOptions
                        {
                            Engine = new EngineRef("@e2e-dev/web"),
                            Test = "Test.Method",
                        },
                        hints
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "--app describes the session --engine opens",
            Assert
                .Throws<ConfigurationException>(() =>
                    OpenSessionSchema.Validate(
                        new E2E.Cli.Session.OpenSessionOptions
                        {
                            App = JsonSerializer.SerializeToElement(new { url = "http://localhost:3000" }),
                        },
                        hints
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "--test leaves the session",
            Assert
                .Throws<ConfigurationException>(() =>
                    OpenSessionSchema.Validate(
                        new E2E.Cli.Session.OpenSessionOptions { Path = "/x", Test = "Test.Method" },
                        hints
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Parses_call_args_from_JSON_stdin_and_file_while_refusing_duplicate_keys_or_double_stdin()
    {
        var reads = 0;
        Task<string> ReadFile(string path, CancellationToken token) => Task.FromResult("content:" + path);
        Task<string> ReadStdin(CancellationToken token)
        {
            reads++;
            return Task.FromResult("""{"a":1}""");
        }

        var fromFile = await SessionArgs.ParseCallArgsAsync(
            """{"target":"n1"}""",
            ["code=script.js"],
            ReadFile,
            ReadStdin,
            CancellationToken.None
        );
        Assert.Equal("n1", fromFile["target"]!.GetValue<string>());
        Assert.Equal("content:script.js", fromFile["code"]!.GetValue<string>());

        var fromStdin = await SessionArgs.ParseCallArgsAsync("-", [], ReadFile, ReadStdin, CancellationToken.None);
        Assert.Equal(1, fromStdin["a"]!.GetValue<int>());

        var both = await Assert.ThrowsAsync<ConfigurationException>(() =>
            SessionArgs.ParseCallArgsAsync(
                """{"code":"x"}""",
                ["code=a.js"],
                ReadFile,
                ReadStdin,
                CancellationToken.None
            )
        );
        Assert.Contains("both JSON args and --file", both.Message, StringComparison.Ordinal);

        var doubleStdin = await Assert.ThrowsAsync<ConfigurationException>(() =>
            SessionArgs.ParseCallArgsAsync("-", ["code=-"], ReadFile, ReadStdin, CancellationToken.None)
        );
        Assert.Contains("stdin", doubleStdin.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("once", doubleStdin.Message, StringComparison.OrdinalIgnoreCase);

        reads = 0;
        var badFile = await Assert.ThrowsAsync<ConfigurationException>(() =>
            SessionArgs.ParseCallArgsAsync("-", ["badentry"], ReadFile, ReadStdin, CancellationToken.None)
        );
        Assert.Contains("--file must have the form", badFile.Message, StringComparison.Ordinal);
        Assert.Equal(0, reads);
    }

    [Fact]
    public void Saves_images_with_mode_0600_and_formats_session_tables_with_optional_SCOPE_column()
    {
        var dir = MakeTemp("e2e-img-");
        var outPath = Path.Combine(dir, "shot.png");
        var bytes = Encoding.UTF8.GetBytes("pngbytes");
        var saved = SessionArgs.SaveImagePart(
            new WireContentPart("image", null, Convert.ToBase64String(bytes), "image/png"),
            outPath,
            0,
            1,
            "s1",
            null,
            dir,
            dir
        );
        Assert.Equal(outPath, saved.Path);
        Assert.Equal("image/png", saved.MimeType);
        Assert.Equal((long)bytes.Length, saved.Bytes);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(outPath));
        }

        Assert.Contains(outPath, SessionArgs.FormatSavedImageLine(saved), StringComparison.Ordinal);

        var now = DateTimeOffset.Parse("2026-01-01T00:05:00.000Z", System.Globalization.CultureInfo.InvariantCulture);
        var sessions = new ListedSession[]
        {
            new(
                new WireSessionInfo(
                    "01a2507a",
                    "standalone",
                    "web",
                    "web",
                    null,
                    false,
                    3,
                    "2026-01-01T00:00:00.000Z",
                    "2026-01-01T00:03:00.000Z",
                    null
                ),
                "/repo/e2e.config.json"
            ),
        };
        Assert.DoesNotContain("SCOPE", SessionArgs.FormatSessionTable(sessions, now), StringComparison.Ordinal);
        Assert.Contains(
            "/repo/e2e.config.json",
            SessionArgs.FormatSessionTable(sessions, now, scope: true),
            StringComparison.Ordinal
        );
    }
}
