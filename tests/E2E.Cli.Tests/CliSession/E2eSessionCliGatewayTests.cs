// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Cli.Session.Daemon;
using E2E.Cli.Tests.Helpers;

namespace E2E.Cli.Tests.CliSession;

/// <summary>
/// Upstream's <c>describe('e2e session CLI gateway')</c> of <c>tests/integration/cli-session.test.ts</c>, end to end against the
/// built CLI, the local fixture app, and a JSON project config. Skipped/adapted upstream cases are named in the PR and tracked
/// in #4146: <c>run_code</c> is not in the port, config code cannot schedule a slow engine dispose or late crash writes, and
/// telemetry/attach are out of scope.
/// </summary>
public sealed class E2eSessionCliGatewayTests : IAsyncLifetime
{
    private const string SecretValue = "sk-cli-session-SUPERSECRET-9999";

    private const string ToolSecret = "zq9toolsecretvalue";

    // A CLI invocation that waits for a session's web target to start can outlast the daemon's own request budget on a busy runner.
    private static readonly TimeSpan CliInvocationTimeout = TimeSpan.FromSeconds(60);

    private FixtureApp _app = null!;
    private FixtureProject _project = null!;
    private readonly List<string> _sessionDirs = [];

    public Task InitializeAsync()
    {
        _app = FixtureApp.Start();
        _project = new FixtureProject(
            new Dictionary<string, string>
            {
                ["e2e.config.json"] = FixtureProject.Config(
                    _app.Url,
                    secrets: $"\"apiKey\": \"{SecretValue}\"",
                    credentials: "\"admin\": { \"username\": \"admin\", \"password\": \"admin-pass\" }"
                ),
                ["secret-target.config.json"] =
                    "{ \"targets\": [{ \"name\": \"target-"
                    + SecretValue
                    + "\", \"platform\": \"web\", \"app\": { \"url\": \""
                    + _app.Url
                    + "\" } }], \"secrets\": { \"apiKey\": \""
                    + SecretValue
                    + "\", \"protocolWord\": \"opened\" }, \"output\": \".e2e-out-"
                    + SecretValue
                    + "\" }",
                ["failed-secret.config.json"] =
                    "{ \"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \""
                    + _app.Url
                    + "\" } }], \"secrets\": { \"word\": \"failed\" } }",
                ["slow-tool.config.json"] =
                    "{ \"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \""
                    + _app.Url
                    + "\" } }], \"agents\": { \"default\": { \"tools\": { \"wait\": { \"description\": \"Wait until cancelled.\", \"mutates\": false, \"inputSchema\": { \"type\": \"object\", \"properties\": {}, \"additionalProperties\": false }, \"command\": [\"sleep\", \"30\"] } } } } }",
                ["secret-tool.config.json"] =
                    "{ \"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \""
                    + _app.Url
                    + "\" } }], \"secrets\": { \"toolKey\": \""
                    + ToolSecret
                    + "\" }, \"agents\": { \"default\": { \"tools\": { \"lookup_"
                    + ToolSecret
                    + "\": { \"description\": \"Look up one record.\", \"mutates\": false, \"inputSchema\": { \"type\": \"object\", \"properties\": { \"query_"
                    + ToolSecret
                    + "\": { \"type\": \"string\", \"description\": \"the "
                    + ToolSecret
                    + " value\" } }, \"required\": [\"query_"
                    + ToolSecret
                    + "\"], \"additionalProperties\": false }, \"command\": [\"echo\", \"found\"] } } } } }",
                ["nested/dir/placeholder.txt"] = "ok\n",
            }
        );
        return Task.CompletedTask;
    }

    [SlopwatchSuppress("SW003", "Best-effort cleanup of daemons and temp projects after the test ends")]
    public async Task DisposeAsync()
    {
        foreach (var dir in _sessionDirs)
        {
            try
            {
                foreach (var file in Directory.Exists(dir) ? Directory.GetFiles(dir, "*.meta.json") : [])
                {
                    try
                    {
                        using var document = JsonDocument.Parse(File.ReadAllText(file));
                        if (document.RootElement.TryGetProperty("pid", out var pidValue))
                        {
                            KillPid(pidValue.GetInt32(), 15);
                        }
                    }
                    catch (Exception cause) when (cause is IOException or JsonException or ArgumentException)
                    {
                        // Already exited.
                    }
                }
            }
            catch (IOException)
            {
                // Temp directory already removed.
            }
        }

        await Task.Delay(50);
        _project.Dispose();
        _app.Dispose();
    }

    private sealed record CliResult(int Status, string Stdout, string Stderr);

    private sealed record Meta(int Pid, string Socket, string Token, string Log);

    private string MakeSessionDir()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-cli-sess-").FullName;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _sessionDirs.Add(dir);
        return dir;
    }

    private Dictionary<string, string?> BaseEnv(string sessionDir) =>
        new()
        {
            ["APP_URL"] = _app.Url,
            ["E2E_SESSION_DIR"] = sessionDir,
            ["E2E_TELEMETRY_DISABLED"] = "1",
            ["E2E_UPDATE_CHECK_DISABLED"] = "1",
        };

    private static async Task<CliResult> RunSessionAsync(
        string cwd,
        Dictionary<string, string?> env,
        string[] args,
        string? input = null,
        TimeSpan? timeout = null
    )
    {
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = cwd,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "E2E.Cli.dll"));
        info.ArgumentList.Add("session");
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        foreach (var (key, value) in env)
        {
            if (value is null)
            {
                info.Environment.Remove(key);
            }
            else
            {
                info.Environment[key] = value;
            }
        }

        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (input is not null)
        {
            await process.StandardInput.WriteAsync(input);
        }

        process.StandardInput.Close();
        var exitTask = process.WaitForExitAsync();
        if (timeout is not null)
        {
            var delayTask = Task.Delay(timeout.Value);
            var finished = await Task.WhenAny(exitTask, delayTask).ConfigureAwait(false);
            if (finished == delayTask)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // The process already exited.
                }

                throw new TimeoutException($"The CLI invocation did not exit within {timeout}.");
            }
        }

        await exitTask.ConfigureAwait(false);
        return new CliResult(process.ExitCode, await stdout, await stderr);
    }

    private static Process StartSessionProcess(
        string cwd,
        Dictionary<string, string?> env,
        string[] args,
        string? input = null
    )
    {
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = cwd,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "E2E.Cli.dll"));
        info.ArgumentList.Add("session");
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        foreach (var (key, value) in env)
        {
            if (value is null)
            {
                info.Environment.Remove(key);
            }
            else
            {
                info.Environment[key] = value;
            }
        }

        var process = Process.Start(info)!;
        if (input is not null)
        {
            process.StandardInput.Write(input);
        }

        process.StandardInput.Close();
        return process;
    }

    private static Meta DaemonMeta(string sessionDir)
    {
        var files = Directory.GetFiles(sessionDir, "*.meta.json");
        var file = Assert.Single(files);
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var root = document.RootElement;
        return new Meta(
            root.GetProperty("pid").GetInt32(),
            root.GetProperty("socket").GetString()!,
            root.GetProperty("token").GetString()!,
            root.GetProperty("log").GetString()!
        );
    }

    private static async Task WaitForAsync(Func<bool> condition, TimeSpan? limit = null)
    {
        var deadline = DateTime.UtcNow + (limit ?? TimeSpan.FromSeconds(10));
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out waiting for the condition");
            await Task.Delay(50);
        }
    }

    private static async Task WaitForDaemonExitAsync(string sessionDir, TimeSpan? limit = null)
    {
        var deadline = DateTime.UtcNow + (limit ?? TimeSpan.FromSeconds(6));
        while (Directory.GetFiles(sessionDir, "*.meta.json").Length > 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "the session daemon did not exit within its limit");
            await Task.Delay(50);
        }
    }

    private static JsonElement ParseJson(CliResult result)
    {
        using var document = JsonDocument.Parse(result.Stdout);
        return document.RootElement.Clone();
    }

    private static string[] KeysOf(JsonElement obj) =>
        [.. obj.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];

    private static string TextOf(CliResult result) => result.Stdout + result.Stderr;

    [Fact]
    public async Task Partial_Runs_a_full_session_lifecycle_open_list_tools_observe_screenshot_close_and_auto_exits_the_daemon()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);

        var opened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(opened.Status == 0, opened.Stderr);
        var openData = ParseJson(opened);
        Assert.True(openData.GetProperty("ok").GetBoolean());
        Assert.Equal("web", openData.GetProperty("target").GetString());
        Assert.Equal("web", openData.GetProperty("platform").GetString());
        Assert.False(openData.TryGetProperty("pid", out _));
        Assert.False(openData.TryGetProperty("reusedDaemon", out _));
        var sessionId = openData.GetProperty("sessionId").GetString()!;
        var openText = openData.GetProperty("text").GetString()!;
        Assert.Contains("e2e session call observe", openText, StringComparison.Ordinal);
        Assert.DoesNotContain("open_session", openText, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretValue, openText, StringComparison.Ordinal);

        var toolsJson = await RunSessionAsync(_project.Directory, env, ["tools", "--json"]);
        Assert.True(toolsJson.Status == 0, toolsJson.Stderr);
        var catalog = ParseJson(toolsJson);
        Assert.Equal(["ok", "sessionId", "target", "tools"], KeysOf(catalog));
        var toolNames = catalog
            .GetProperty("tools")
            .EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()!)
            .ToList();
        Assert.Contains("observe", toolNames);
        Assert.Contains("tap", toolNames);
        Assert.Contains("screenshot", toolNames);
        Assert.DoesNotContain("run_code", toolNames);

        var tapJson = await RunSessionAsync(_project.Directory, env, ["tools", "tap", "--json"]);
        Assert.True(tapJson.Status == 0, tapJson.Stderr);
        var tapContract = ParseJson(tapJson);
        Assert.Equal(["ok", "sessionId", "target", "tool"], KeysOf(tapContract));
        Assert.Equal("tap", tapContract.GetProperty("tool").GetProperty("name").GetString());
        Assert.True(
            tapContract
                .GetProperty("tool")
                .GetProperty("inputSchema")
                .GetProperty("properties")
                .TryGetProperty("target", out _)
        );

        var tapDetail = await RunSessionAsync(_project.Directory, env, ["tools", "tap"]);
        Assert.True(tapDetail.Status == 0, tapDetail.Stderr);
        Assert.Contains("Arguments (JSON Schema):", tapDetail.Stdout, StringComparison.Ordinal);
        Assert.Contains("\"target\"", tapDetail.Stdout, StringComparison.Ordinal);

        var shotPath = Path.Combine(_project.Directory, "saved-shot.png");
        var shot = await RunSessionAsync(_project.Directory, env, ["call", "screenshot", "--out", shotPath]);
        Assert.True(shot.Status == 0, shot.Stderr);
        Assert.Contains($"Saved screenshot: {shotPath}", shot.Stdout, StringComparison.Ordinal);
        Assert.True(new FileInfo(shotPath).Length > 100);

        var unsaved = await RunSessionAsync(
            _project.Directory,
            env,
            ["call", "screenshot", "--out", _project.Directory, "--json"]
        );
        Assert.Equal(3, unsaved.Status);
        var unsavedData = ParseJson(unsaved);
        Assert.False(unsavedData.GetProperty("ok").GetBoolean());
        Assert.Equal("ARTIFACT_WRITE_FAILED", unsavedData.GetProperty("code").GetString());
        Assert.Equal("infrastructure", unsavedData.GetProperty("category").GetString());
        Assert.Equal(sessionId, unsavedData.GetProperty("sessionId").GetString());

        var liveLog = File.ReadAllText(DaemonMeta(sessionDir).Log);
        Assert.Contains("e2e session:", liveLog, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretValue, liveLog, StringComparison.Ordinal);

        var closed = await RunSessionAsync(_project.Directory, env, ["close", "--json"]);
        Assert.True(closed.Status == 0, closed.Stderr);
        var closeData = ParseJson(closed);
        Assert.True(closeData.GetProperty("ok").GetBoolean());
        Assert.True(closeData.GetProperty("closed").GetBoolean());
        Assert.Contains(
            $"Session {sessionId} closed",
            closeData.GetProperty("text").GetString(),
            StringComparison.Ordinal
        );

        await WaitForAsync(() => Directory.GetFileSystemEntries(sessionDir).Length == 0);

        var afterClose = await RunSessionAsync(_project.Directory, env, ["call", "observe"]);
        Assert.Equal(2, afterClose.Status);
        Assert.Contains("NO_SESSION", afterClose.Stderr, StringComparison.Ordinal);

        var closeAgain = await RunSessionAsync(_project.Directory, env, ["close", "--all", "--json"]);
        Assert.True(closeAgain.Status == 0, closeAgain.Stderr);
        var closeAgainData = ParseJson(closeAgain);
        Assert.True(closeAgainData.GetProperty("ok").GetBoolean());
        Assert.False(closeAgainData.GetProperty("closed").GetBoolean());
    }

    [Fact]
    public async Task Routes_subdirectory_calls_relative_config_paths_on_a_reused_daemon_and_session_from_another_directory()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var nestedDir = Path.Combine(_project.Directory, "nested", "dir");

        var first = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(first.Status == 0, first.Stderr);
        var firstData = ParseJson(first);
        var firstId = firstData.GetProperty("sessionId").GetString()!;
        var pid = DaemonMeta(sessionDir).Pid;

        var second = await RunSessionAsync(nestedDir, env, ["open", "--config", "../../e2e.config.json", "--json"]);
        Assert.True(second.Status == 0, second.Stderr);
        var secondId = ParseJson(second).GetProperty("sessionId").GetString()!;
        Assert.Equal(pid, DaemonMeta(sessionDir).Pid);

        var listed = await RunSessionAsync(nestedDir, env, ["list", "--json"]);
        Assert.True(listed.Status == 0, listed.Stderr);
        var listData = ParseJson(listed);
        var sessions = listData.GetProperty("sessions").EnumerateArray().ToList();
        Assert.Equal([firstId, secondId], sessions.Select(session => session.GetProperty("id").GetString()));
        Assert.False(sessions[0].TryGetProperty("pid", out _));
        var expectedScope = DaemonSocket.CanonicalPath(Path.Combine(_project.Directory, "e2e.config.json"));
        Assert.Equal(expectedScope, sessions[0].GetProperty("scope").GetString());

        var all = await RunSessionAsync(nestedDir, env, ["list", "--all"]);
        Assert.True(all.Status == 0, all.Stderr);
        Assert.Matches(new Regex(@"IDLE\s+SCOPE$"), all.Stdout.Split('\n')[0]);
        Assert.Contains(expectedScope, all.Stdout, StringComparison.Ordinal);

        var elsewhere = MakeSessionDir();
        var obs = await RunSessionAsync(elsewhere, env, ["call", "observe", "--session", firstId]);
        Assert.True(obs.Status == 0, obs.Stderr);
        Assert.Contains("Current screen", obs.Stdout, StringComparison.Ordinal);

        var closed = await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
        Assert.True(closed.Status == 0, closed.Stderr);
    }

    [Fact]
    public async Task Maps_error_categories_to_cli_exit_codes_POLICY_DENIED_2_UNKNOWN_TOOL_2_INVALID_ARGUMENT_2_LOCATOR_NOT_FOUND_1()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var opened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(opened.Status == 0, opened.Stderr);
        try
        {
            var denied = await RunSessionAsync(
                _project.Directory,
                env,
                ["call", "navigate", """{"url":"file:///etc/passwd"}"""]
            );
            Assert.Equal(2, denied.Status);
            Assert.Contains("POLICY_DENIED", denied.Stderr, StringComparison.Ordinal);

            var unknown = await RunSessionAsync(_project.Directory, env, ["call", "not_a_real_tool"]);
            Assert.Equal(2, unknown.Status);
            Assert.Contains("UNKNOWN_TOOL", unknown.Stderr, StringComparison.Ordinal);

            var badArgs = await RunSessionAsync(_project.Directory, env, ["call", "tap", """{"wrong":1}"""]);
            Assert.Equal(2, badArgs.Status);
            Assert.Contains("INVALID_ARGUMENT", badArgs.Stderr, StringComparison.Ordinal);
            Assert.Contains("e2e session tools tap", badArgs.Stderr, StringComparison.Ordinal);

            var badNode = await RunSessionAsync(_project.Directory, env, ["call", "tap", """{"target":"n99999"}"""]);
            Assert.Equal(1, badNode.Status);
            Assert.Contains("LOCATOR_NOT_FOUND", badNode.Stderr, StringComparison.Ordinal);

            var badNodeJson = await RunSessionAsync(
                _project.Directory,
                env,
                ["call", "tap", """{"target":"n99999"}""", "--json"]
            );
            Assert.Equal(1, badNodeJson.Status);
            var toolFailure = ParseJson(badNodeJson);
            Assert.False(toolFailure.GetProperty("ok").GetBoolean());
            Assert.Equal("LOCATOR_NOT_FOUND", toolFailure.GetProperty("code").GetString());
            Assert.Equal("test", toolFailure.GetProperty("category").GetString());
            Assert.Contains(
                "LOCATOR_NOT_FOUND",
                toolFailure.GetProperty("message").GetString(),
                StringComparison.Ordinal
            );
            Assert.True(toolFailure.TryGetProperty("sessionId", out _));
            Assert.True(toolFailure.TryGetProperty("content", out _));
            Assert.False(toolFailure.TryGetProperty("errorCode", out _));

            var unknownJson = await RunSessionAsync(_project.Directory, env, ["call", "not_a_real_tool", "--json"]);
            Assert.Equal(2, unknownJson.Status);
            var unknownData = ParseJson(unknownJson);
            Assert.False(unknownData.GetProperty("ok").GetBoolean());
            Assert.Equal("UNKNOWN_TOOL", unknownData.GetProperty("code").GetString());
            Assert.Equal("configuration", unknownData.GetProperty("category").GetString());
            Assert.Contains(
                "UNKNOWN_TOOL: tool \"not_a_real_tool\"",
                unknownData.GetProperty("message").GetString(),
                StringComparison.Ordinal
            );
            Assert.False(string.IsNullOrEmpty(unknownData.GetProperty("sessionId").GetString()));
            var content = unknownData.GetProperty("content");
            Assert.Equal(JsonValueKind.Array, content.ValueKind);
            Assert.Equal("text", content[0].GetProperty("type").GetString());
            Assert.Contains("not_a_real_tool", content[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
        }
    }

    [Fact]
    public async Task Redacts_secrets_from_structured_metadata_without_corrupting_protocol_discriminators()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);

        var opened = await RunSessionAsync(
            _project.Directory,
            env,
            ["open", "--config", "secret-target.config.json", "--json"]
        );
        Assert.True(opened.Status == 0, opened.Stderr);
        Assert.DoesNotContain(SecretValue, opened.Stdout, StringComparison.Ordinal);
        Assert.Contains("<secret:apiKey>", opened.Stdout, StringComparison.Ordinal);
        var openData = ParseJson(opened);
        Assert.False(openData.TryGetProperty("outputDir", out _));

        var listed = await RunSessionAsync(
            _project.Directory,
            env,
            ["list", "--config", "secret-target.config.json", "--json"]
        );
        Assert.True(listed.Status == 0, listed.Stderr);
        Assert.DoesNotContain(SecretValue, listed.Stdout, StringComparison.Ordinal);
        Assert.Contains("<secret:apiKey>", listed.Stdout, StringComparison.Ordinal);

        var shot = await RunSessionAsync(
            _project.Directory,
            env,
            ["call", "screenshot", "--config", "secret-target.config.json", "--json"]
        );
        Assert.True(shot.Status == 0, shot.Stderr);
        Assert.DoesNotContain(SecretValue, shot.Stdout, StringComparison.Ordinal);
        var content = ParseJson(shot).GetProperty("content").EnumerateArray().ToList();
        var saved = content.First(part => part.GetProperty("type").GetString() == "image");
        var savedPath = saved.GetProperty("path").GetString()!;
        Assert.StartsWith(sessionDir, savedPath, StringComparison.Ordinal);
        Assert.True(File.Exists(savedPath));

        await RunSessionAsync(_project.Directory, env, ["close", "--config", "secret-target.config.json", "--all"]);
    }

    [Fact]
    public async Task Redacts_a_secret_in_a_project_tool_name_and_schema_strings_from_tools_json()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        string[] config = ["--config", "secret-tool.config.json"];
        var opened = await RunSessionAsync(_project.Directory, env, ["open", .. config, "--json"]);
        Assert.True(opened.Status == 0, opened.Stderr);
        try
        {
            var listed = await RunSessionAsync(_project.Directory, env, ["tools", .. config, "--json"]);
            Assert.True(listed.Status == 0, listed.Stderr);
            Assert.DoesNotContain(ToolSecret, listed.Stdout, StringComparison.Ordinal);
            var tools = ParseJson(listed).GetProperty("tools").EnumerateArray().ToList();
            var lookup = tools.Single(tool => tool.GetProperty("project").GetBoolean());
            Assert.Equal("lookup_<secret:toolKey>", lookup.GetProperty("name").GetString());
            var property = lookup
                .GetProperty("inputSchema")
                .GetProperty("properties")
                .GetProperty("query_<secret:toolKey>");
            Assert.Equal("string", property.GetProperty("type").GetString());
            Assert.Equal("the <secret:toolKey> value", property.GetProperty("description").GetString());

            var detail = await RunSessionAsync(
                _project.Directory,
                env,
                ["tools", $"lookup_{ToolSecret}", .. config, "--json"]
            );
            Assert.True(detail.Status == 0, detail.Stderr);
            Assert.DoesNotContain(ToolSecret, detail.Stdout, StringComparison.Ordinal);
            var contract = ParseJson(detail).GetProperty("tool");
            Assert.Equal("lookup_<secret:toolKey>", contract.GetProperty("name").GetString());
            var schema = contract.GetProperty("inputSchema");
            Assert.Equal("query_<secret:toolKey>", schema.GetProperty("required")[0].GetString());
            Assert.Equal(
                "the <secret:toolKey> value",
                schema
                    .GetProperty("properties")
                    .GetProperty("query_<secret:toolKey>")
                    .GetProperty("description")
                    .GetString()
            );

            var called = await RunSessionAsync(
                _project.Directory,
                env,
                [
                    "call",
                    $"lookup_{ToolSecret}",
                    JsonSerializer.Serialize(new Dictionary<string, string> { [$"query_{ToolSecret}"] = "x" }),
                    .. config,
                    "--json",
                ]
            );
            Assert.True(called.Status == 0, called.Stderr);
            Assert.DoesNotContain(ToolSecret, called.Stdout, StringComparison.Ordinal);
            Assert.True(ParseJson(called).GetProperty("ok").GetBoolean());

            var failed = await RunSessionAsync(
                _project.Directory,
                env,
                ["call", $"lookup_{ToolSecret}", "{}", .. config, "--json"]
            );
            Assert.Equal(2, failed.Status);
            Assert.DoesNotContain(ToolSecret, failed.Stdout, StringComparison.Ordinal);
            Assert.Equal("INVALID_ARGUMENT", ParseJson(failed).GetProperty("code").GetString());
        }
        finally
        {
            await RunSessionAsync(_project.Directory, env, ["close", .. config, "--all"]);
        }
    }

    [Fact]
    public async Task Handles_concurrent_e2e_session_open_calls_without_failing_or_orphaning_the_winning_daemon()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);

        var both = await Task.WhenAll(
            RunSessionAsync(_project.Directory, env, ["open", "--json"]),
            RunSessionAsync(_project.Directory, env, ["open", "--json"])
        );
        Assert.True(both[0].Status == 0, both[0].Stderr);
        Assert.True(both[1].Status == 0, both[1].Stderr);
        var idA = ParseJson(both[0]).GetProperty("sessionId").GetString()!;
        var idB = ParseJson(both[1]).GetProperty("sessionId").GetString()!;
        Assert.Single(Directory.GetFiles(sessionDir, "*.meta.json"));
        Assert.NotEqual(idA, idB);

        var listed = await RunSessionAsync(_project.Directory, env, ["list", "--json"]);
        Assert.True(listed.Status == 0, listed.Stderr);
        var ids = ParseJson(listed)
            .GetProperty("sessions")
            .EnumerateArray()
            .Select(session => session.GetProperty("id").GetString()!)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { idA, idB }.Order(StringComparer.Ordinal).ToArray(), ids);
        var closed = await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
        Assert.True(closed.Status == 0, closed.Stderr);
    }

    [Fact]
    public async Task Opens_a_valid_session_every_time_beside_a_concurrent_open_that_fails_starting_with_no_daemon()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        for (var round = 0; round < 3; round++)
        {
            var pair = await Task.WhenAll(
                RunSessionAsync(_project.Directory, env, ["open", "--target", "web", "--json"]),
                RunSessionAsync(_project.Directory, env, ["open", "--target", "nope", "--json"])
            );
            Assert.True(pair[0].Status == 0, $"round {round}: {TextOf(pair[0])}");
            Assert.True(ParseJson(pair[0]).GetProperty("ok").GetBoolean());
            Assert.Equal("web", ParseJson(pair[0]).GetProperty("target").GetString());
            Assert.Equal(2, pair[1].Status);
            Assert.False(ParseJson(pair[1]).GetProperty("ok").GetBoolean());
            Assert.Equal("UNKNOWN_TARGET", ParseJson(pair[1]).GetProperty("code").GetString());

            var closed = await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
            Assert.True(closed.Status == 0, closed.Stderr);
            await WaitForDaemonExitAsync(sessionDir);
        }
    }

    [Fact]
    public async Task Opens_a_config_and_a_symlink_to_it_on_one_daemon()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var alias = Path.Combine(_project.Directory, "alias.config.json");
        File.CreateSymbolicLink(alias, Path.Combine(_project.Directory, "e2e.config.json"));
        try
        {
            var first = await RunSessionAsync(
                _project.Directory,
                env,
                ["open", "--config", "e2e.config.json", "--json"]
            );
            Assert.True(first.Status == 0, TextOf(first));
            var pid = DaemonMeta(sessionDir).Pid;

            var second = await RunSessionAsync(
                _project.Directory,
                env,
                ["open", "--config", "alias.config.json", "--json"]
            );
            Assert.True(second.Status == 0, TextOf(second));
            Assert.DoesNotContain("CONFIG_IN_USE", second.Stdout, StringComparison.Ordinal);
            Assert.Equal(pid, DaemonMeta(sessionDir).Pid);
        }
        finally
        {
            await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
            File.Delete(alias);
        }
    }

    [Fact]
    public async Task Never_deletes_the_winning_daemon_socket_or_metadata_when_a_second_daemon_is_refused()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var opened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(opened.Status == 0, opened.Stderr);
        var sessionId = ParseJson(opened).GetProperty("sessionId").GetString()!;

        var dup = await RunSessionAsync(
            _project.Directory,
            env,
            ["__serve", "--scope", DaemonSocket.CanonicalPath(Path.Combine(_project.Directory, "e2e.config.json"))]
        );
        Assert.Equal(2, dup.Status);

        var listed = await RunSessionAsync(_project.Directory, env, ["list", "--json"]);
        Assert.True(listed.Status == 0, listed.Stderr);
        Assert.Equal(
            [sessionId],
            ParseJson(listed)
                .GetProperty("sessions")
                .EnumerateArray()
                .Select(session => session.GetProperty("id").GetString())
        );
        await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
    }

    [Fact]
    public async Task Refuses_invalid_CLI_usage_conflicting_flags_empty_args_and_unwritable_session_dir_before_starting_a_daemon()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);

        var refused = new (string[] Args, string Message)[]
        {
            (["open", "--url", "http://localhost:3000"], "e2e session open: --url requires --engine"),
            (
                ["open", "--engine", "@e2e-dev/web", "--url", "http://localhost:3000"],
                "e2e session open: --engine opens a session where there is no config file"
            ),
            (
                ["list", "--all", "--config", "e2e.config.json"],
                "option '--config <path>' cannot be used with option '--all'"
            ),
            (["close", "--all", "--session", "abc"], "option '--session <id>' cannot be used with option '--all'"),
            (["call"], "missing required argument 'tool'"),
            (["call", "--bogus", "observe"], "unknown option '--bogus'"),
            (["call", ""], "tool name must not be empty"),
            (["call", "screenshot", "--out", ""], "--out must not be empty"),
        };
        foreach (var (args, message) in refused)
        {
            var result = await RunSessionAsync(_project.Directory, env, [.. args, "--json"]);
            Assert.True(result.Status == 2, string.Join(' ', args) + "\n" + TextOf(result));
            Assert.Equal(string.Empty, result.Stderr);
            var data = ParseJson(result);
            Assert.False(data.GetProperty("ok").GetBoolean());
            Assert.Equal("INVALID_ARGUMENT", data.GetProperty("code").GetString());
            Assert.Equal("configuration", data.GetProperty("category").GetString());
            Assert.Contains(message, data.GetProperty("message").GetString(), StringComparison.Ordinal);
        }

        var help = await RunSessionAsync(_project.Directory, env, ["call", "--help", "--json"]);
        Assert.True(help.Status == 0, help.Stderr);
        Assert.Contains("Usage: e2e session call", help.Stdout, StringComparison.Ordinal);

        const string fakeKey = "sk-proj-usage-secret-9876543210";
        var leaked = await RunSessionAsync(
            _project.Directory,
            new Dictionary<string, string?>(env) { ["OPENAI_API_KEY"] = fakeKey },
            ["call", "--" + fakeKey, "observe", "--json"]
        );
        Assert.Equal(2, leaked.Status);
        Assert.DoesNotContain(fakeKey, leaked.Stdout, StringComparison.Ordinal);
        Assert.False(ParseJson(leaked).GetProperty("ok").GetBoolean());
        Assert.Equal("INVALID_ARGUMENT", ParseJson(leaked).GetProperty("code").GetString());

        if (!OperatingSystem.IsWindows())
        {
            var roDir = Directory.CreateTempSubdirectory("e2e-cli-ro-").FullName;
            _sessionDirs.Add(roDir);
            File.SetUnixFileMode(roDir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                var ro = await RunSessionAsync(
                    _project.Directory,
                    new Dictionary<string, string?>(env) { ["E2E_SESSION_DIR"] = roDir },
                    ["open", "--json"]
                );
                Assert.Equal(3, ro.Status);
                var roData = ParseJson(ro);
                Assert.False(roData.GetProperty("ok").GetBoolean());
                Assert.Equal("SESSION_DAEMON_FAILED", roData.GetProperty("code").GetString());
                Assert.Equal("infrastructure", roData.GetProperty("category").GetString());
            }
            finally
            {
                File.SetUnixFileMode(roDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Assert.Empty(Directory.GetFileSystemEntries(sessionDir));
    }

    [Fact]
    public async Task Refuses_a_wrong_token_and_anything_sent_before_hello_without_running_it()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var opened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(opened.Status == 0, opened.Stderr);
        var sessionId = ParseJson(opened).GetProperty("sessionId").GetString()!;
        var meta = DaemonMeta(sessionDir);

        try
        {
            var wrongToken = await RawExchangeAsync(
                meta.Socket,
                [
                    JsonSerializer.Serialize(
                        new
                        {
                            protocol = 1,
                            version = "test",
                            token = new string('f', meta.Token.Length),
                            request = new { type = "close", all = true },
                        }
                    ),
                ]
            );
            Assert.True(wrongToken.ClosedByDaemon);
            using var wrongDocument = JsonDocument.Parse(wrongToken.Received.Trim());
            var reply = wrongDocument.RootElement;
            Assert.Equal("error", reply.GetProperty("type").GetString());
            Assert.Equal("configuration", reply.GetProperty("category").GetString());
            Assert.Equal("POLICY_DENIED", reply.GetProperty("code").GetString());
            Assert.Equal(JsonValueKind.String, reply.GetProperty("message").ValueKind);
            Assert.False(reply.TryGetProperty("stopping", out _));

            var unauthenticated = await RawExchangeAsync(
                meta.Socket,
                [JsonSerializer.Serialize(new { type = "close", all = true })]
            );
            Assert.Equal(string.Empty, unauthenticated.Received);
            Assert.True(unauthenticated.ClosedByDaemon);

            var malformed = await RawExchangeAsync(meta.Socket, ["not json"]);
            Assert.Equal(string.Empty, malformed.Received);
            Assert.True(malformed.ClosedByDaemon);

            var listed = await RunSessionAsync(_project.Directory, env, ["list", "--json"]);
            Assert.True(listed.Status == 0, listed.Stderr);
            Assert.Equal(
                [sessionId],
                ParseJson(listed)
                    .GetProperty("sessions")
                    .EnumerateArray()
                    .Select(session => session.GetProperty("id").GetString())
            );
            Assert.Equal(meta.Pid, DaemonMeta(sessionDir).Pid);
        }
        finally
        {
            await RunSessionAsync(_project.Directory, env, ["close", "--all"]);
        }
    }

    [Fact]
    public async Task Opens_again_right_after_a_close_while_the_old_daemon_is_still_shutting_down()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);

        var first = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(first.Status == 0, first.Stderr);
        var pid = DaemonMeta(sessionDir).Pid;
        var closed = await RunSessionAsync(_project.Directory, env, ["close"]);
        Assert.True(closed.Status == 0, closed.Stderr);

        var reopened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(reopened.Status == 0, TextOf(reopened));
        Assert.True(ParseJson(reopened).GetProperty("ok").GetBoolean());
        Assert.NotEqual(pid, DaemonMeta(sessionDir).Pid);
        Assert.True((await RunSessionAsync(_project.Directory, env, ["close"])).Status == 0);
    }

    [Fact]
    public async Task Exits_a_daemon_that_never_opened_a_session_once_close_all_disconnects()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);

        var serving = RunSessionAsync(
            _project.Directory,
            env,
            ["__serve", "--scope", DaemonSocket.CanonicalPath(Path.Combine(_project.Directory, "e2e.config.json"))]
        );
        await WaitForAsync(() => Directory.GetFiles(sessionDir, "*.meta.json").Length == 1);
        DaemonMeta(sessionDir);
        var closeAll = await RunSessionAsync(_project.Directory, env, ["close", "--all", "--json"]);
        Assert.True(closeAll.Status == 0, closeAll.Stderr);
        Assert.False(ParseJson(closeAll).GetProperty("closed").GetBoolean());
        await WaitForDaemonExitAsync(sessionDir, TimeSpan.FromSeconds(4));
        Assert.Equal(0, (await serving).Status);
    }

    [Fact]
    public async Task Opens_a_configless_session_with_engine_and_url_in_a_directory_without_a_config()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var bareDir = Directory.CreateTempSubdirectory("e2e-cli-bare-").FullName;
        _sessionDirs.Add(bareDir);

        var opened = await RunSessionAsync(
            bareDir,
            env,
            ["open", "--engine", "@e2e-dev/web", "--url", _app.Url],
            timeout: CliInvocationTimeout
        );
        Assert.True(opened.Status == 0, opened.Stderr);
        Assert.Contains("no config file: one target on @e2e-dev/web", opened.Stdout, StringComparison.Ordinal);

        var obs = await RunSessionAsync(bareDir, env, ["call", "observe"], timeout: CliInvocationTimeout);
        Assert.True(obs.Status == 0, obs.Stderr);
        Assert.Contains("Current screen", obs.Stdout, StringComparison.Ordinal);

        var closed = await RunSessionAsync(bareDir, env, ["close"], timeout: CliInvocationTimeout);
        Assert.True(closed.Status == 0, closed.Stderr);
    }

    [Fact]
    public async Task Recovers_from_stale_metadata_and_socket_files_left_behind_by_a_killed_daemon()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var opened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(opened.Status == 0, opened.Stderr);
        var pid = DaemonMeta(sessionDir).Pid;
        KillPid(pid, 9);
        for (var i = 0; i < 100 && IsPidAlive(pid); i++)
        {
            await Task.Delay(20);
        }

        Assert.False(IsPidAlive(pid));
        var reopened = await RunSessionAsync(_project.Directory, env, ["open", "--json"]);
        Assert.True(reopened.Status == 0, reopened.Stderr);
        Assert.True(ParseJson(reopened).GetProperty("ok").GetBoolean());
        Assert.NotEqual(pid, DaemonMeta(sessionDir).Pid);
        var closed = await RunSessionAsync(_project.Directory, env, ["close"]);
        Assert.True(closed.Status == 0, closed.Stderr);
    }

    [Fact]
    public async Task Still_exits_1_and_marks_a_failed_grammar_action_as_isError_even_when_failed_is_a_registered_secret()
    {
        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var opened = await RunSessionAsync(
            _project.Directory,
            env,
            ["open", "--config", "failed-secret.config.json", "--json"]
        );
        Assert.True(opened.Status == 0, opened.Stderr);
        try
        {
            var tapped = await RunSessionAsync(
                _project.Directory,
                env,
                ["call", "tap", """{"target":"n99999"}""", "--config", "failed-secret.config.json", "--json"]
            );
            Assert.Equal(1, tapped.Status);
            var data = ParseJson(tapped);
            Assert.False(data.GetProperty("ok").GetBoolean());
            Assert.Equal("LOCATOR_NOT_FOUND", data.GetProperty("code").GetString());
            Assert.Equal("test", data.GetProperty("category").GetString());
        }
        finally
        {
            await RunSessionAsync(_project.Directory, env, ["close", "--config", "failed-secret.config.json", "--all"]);
        }
    }

    [Fact]
    public async Task Partial_Cancels_an_in_flight_call_on_SIGINT_with_exit_130_while_keeping_the_session_alive()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var sessionDir = MakeSessionDir();
        var env = BaseEnv(sessionDir);
        var opened = await RunSessionAsync(
            _project.Directory,
            env,
            ["open", "--config", "slow-tool.config.json", "--json"]
        );
        Assert.True(opened.Status == 0, opened.Stderr);
        try
        {
            using var child = StartSessionProcess(
                _project.Directory,
                env,
                ["call", "wait", "--config", "slow-tool.config.json", "--json"]
            );
            var stdout = child.StandardOutput.ReadToEndAsync();
            var stderr = child.StandardError.ReadToEndAsync();

            // The project tool command starts `sleep 30`; give it time to be in flight before interrupting the CLI.
            await Task.Delay(500);
            KillPid(child.Id, 2);
            await child.WaitForExitAsync();
            var result = new CliResult(child.ExitCode, await stdout, await stderr);
            Assert.Equal(130, result.Status);

            using var document = JsonDocument.Parse(result.Stdout);
            var data = document.RootElement;
            Assert.False(data.GetProperty("ok").GetBoolean());
            Assert.Equal("INTERRUPTED", data.GetProperty("code").GetString());
            Assert.Equal("interrupted", data.GetProperty("category").GetString());
            Assert.Equal("interrupted", data.GetProperty("message").GetString());

            var started = DateTime.UtcNow;
            var observation = await RunSessionAsync(
                _project.Directory,
                env,
                ["call", "observe", "--config", "slow-tool.config.json"]
            );
            Assert.True(observation.Status == 0, observation.Stderr);
            Assert.Contains("Current screen", observation.Stdout, StringComparison.Ordinal);
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
        }
        finally
        {
            await RunSessionAsync(_project.Directory, env, ["close", "--config", "slow-tool.config.json", "--all"]);
        }
    }

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    [SlopwatchSuppress("SW003", "The daemon may have already exited before the signal is sent")]
    private static void KillPid(int pid, int signal)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                process.Kill();
            }
            catch (ArgumentException)
            {
                // Already exited.
            }

            return;
        }

        _ = Kill(pid, signal);
    }

    private static bool IsPidAlive(int pid)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        return Kill(pid, 0) == 0;
    }

    private static async Task<(string Received, bool ClosedByDaemon)> RawExchangeAsync(
        string socketPath,
        string[] lines
    )
    {
        Stream stream;
        if (OperatingSystem.IsWindows())
        {
            var name = socketPath.StartsWith(@"\\.\pipe\", StringComparison.Ordinal)
                ? socketPath[@"\\.\pipe\".Length..]
                : socketPath;
            var pipe = new System.IO.Pipes.NamedPipeClientStream(
                ".",
                name,
                System.IO.Pipes.PipeDirection.InOut,
                System.IO.Pipes.PipeOptions.Asynchronous
            );
            await pipe.ConnectAsync(3000);
            stream = pipe;
        }
        else
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath));
            stream = new NetworkStream(socket, ownsSocket: true);
        }

        await using (stream)
        {
            var payload = Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n");
            await stream.WriteAsync(payload);
            await stream.FlushAsync();
            var received = new List<byte>();
            var buffer = new byte[4096];
            using var timeout = new CancellationTokenSource(3000);
            try
            {
                while (true)
                {
                    var read = await stream.ReadAsync(buffer, timeout.Token);
                    if (read == 0)
                    {
                        return (Encoding.UTF8.GetString([.. received]), true);
                    }

                    received.AddRange(buffer[..read]);
                }
            }
            catch (OperationCanceledException)
            {
                return (Encoding.UTF8.GetString([.. received]), false);
            }
            catch (IOException)
            {
                return (Encoding.UTF8.GetString([.. received]), true);
            }
        }
    }
}
