// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.Session;
using E2E.Cli.Session.Daemon;
using E2E.Cli.SessionTools;
using E2E.Engine;
using E2E.Internal;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Tests.CliSession;

/// <summary>
/// Upstream's <c>describe('daemon IPC, security, and redaction')</c> of <c>tests/unit/cli-session.test.ts</c>.
/// Not ported: telemetry events and the project-telemetry attachment check (telemetry is skipped by #4086), and the
/// crash-log late-write case (JSON configs run project tools as commands, not code with timers). The numeric PIN test
/// uses a six-digit PIN because the port's secret minimum length is six.
/// </summary>
public sealed class DaemonIpcSecurityAndRedactionTests : IDisposable
{
    private readonly List<string> _temps = [];

    private string MakeTemp(string prefix)
    {
        var dir = Directory.CreateTempSubdirectory(prefix).FullName;
        _temps.Add(dir);
        return dir;
    }

    [SlopwatchSuppress("SW003", "Best-effort temp cleanup while a daemon or file may still be closing")]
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
                // A daemon may still be closing; temp directories are not worth a failed test.
            }
        }
    }

    [SlopwatchSuppress("SW003", "Best-effort temp directory cleanup after the daemon has stopped")]
    private static async Task WithDaemonAsync(
        Func<DaemonMeta, Task> request,
        Func<SessionHostOptions, SessionHost>? createHost = null,
        IReadOnlyList<E2E.Secret>? secrets = null
    )
    {
        var cwd = Directory.CreateTempSubdirectory("e2e-ipc-").FullName;
        var sessionDir = Directory.CreateTempSubdirectory("e2e-ipc-sessions-").FullName;
        try
        {
            var env = new Dictionary<string, string?> { ["E2E_SESSION_DIR"] = sessionDir };
            using var stop = new CancellationTokenSource();
            var ready = new TaskCompletionSource<DaemonMeta>(TaskCreationOptions.RunContinuationsAsynchronously);
            var serving = SessionDaemon.ServeSessionDaemonAsync(
                new ServeSessionOptions
                {
                    Cwd = cwd,
                    Scope = cwd,
                    Env = env,
                    Version = "test",
                    Signal = stop.Token,
                    OnReady = meta => ready.SetResult(meta),
                    CreateHost = createHost,
                    Secrets = secrets,
                }
            );
            try
            {
                var meta = await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await request(meta);
            }
            finally
            {
                stop.Cancel();
                await serving.WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
        finally
        {
            try
            {
                Directory.Delete(cwd, recursive: true);
            }
            catch (IOException)
            {
                // Best effort.
            }

            try
            {
                Directory.Delete(sessionDir, recursive: true);
            }
            catch (IOException)
            {
                // Best effort.
            }
        }
    }

    private static DaemonMeta WithToken(DaemonMeta meta, string token) =>
        new()
        {
            Id = meta.Id,
            Pid = meta.Pid,
            Version = meta.Version,
            Socket = meta.Socket,
            Token = token,
            Cwd = meta.Cwd,
            Scope = meta.Scope,
            Log = meta.Log,
            StartedAt = meta.StartedAt,
        };

    private sealed class LateOpenHost(SessionHostOptions options) : SessionHost(options)
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<(string Reason, string? Session)> Closed { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task<E2E.Cli.Session.OpenSessionResult> OpenAsync(
            E2E.Cli.Session.OpenSessionOptions options,
            CancellationToken cancellationToken = default
        )
        {
            Started.TrySetResult();
            var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(() => aborted.TrySetResult());
            await aborted.Task.ConfigureAwait(false);
            return new E2E.Cli.Session.OpenSessionResult("late", "fake", "fake", null, false, null, "opened");
        }

        public override Task<E2E.Cli.Session.SessionClose> CloseAsync(string reason, string? session = null)
        {
            Closed.TrySetResult((reason, session));
            return Task.FromResult(new E2E.Cli.Session.SessionClose(true, "closed"));
        }
    }

    [Fact]
    public async Task Closes_an_open_that_completed_after_the_client_disconnected()
    {
        LateOpenHost? host = null;
        await WithDaemonAsync(
            async meta =>
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(meta.Socket));
                var envelope = JsonSerializer.Serialize(
                    new
                    {
                        protocol = 1,
                        version = "test",
                        token = meta.Token,
                        request = new { type = "open", options = new { } },
                    }
                );
                await socket.SendAsync(Encoding.UTF8.GetBytes(envelope + "\n"));
                await host!.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
                socket.Dispose();
                var closed = await host.Closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(("cancelled by the user", "late"), closed);
            },
            createHost: options =>
            {
                host = new LateOpenHost(options);
                return host;
            }
        );
    }

    [Fact]
    public async Task Starts_a_replacement_when_stale_metadata_points_at_a_dead_socket_and_never_leaks_raw_stderr_into_the_log()
    {
        if (OperatingSystem.IsWindows())
        {
            // The fake CLI entry is a POSIX shell script; Windows cannot spawn one as a process image.
            return;
        }

        var cwd = MakeTemp("e2e-reused-");
        var sessionDir = MakeTemp("e2e-reused-ipc-");
        var env = new Dictionary<string, string?> { ["E2E_SESSION_DIR"] = sessionDir };
        var address = DaemonSocket.SessionAddressFor(cwd, env);
        var socket = DaemonSocket.DaemonSocketPath(address);
        DaemonSocket.WriteDaemonMeta(
            address.Meta,
            new DaemonMeta
            {
                Id = address.Id,
                Pid = Environment.ProcessId,
                Version = "test",
                Socket = socket,
                Token = "old",
                Scope = cwd,
                Cwd = cwd,
                StartedAt = "then",
                Log = address.Log,
            }
        );
        var script = Path.Combine(cwd, "replacement.sh");
        File.WriteAllText(
            script,
            "#!/bin/sh\n"
                + "echo raw-unredacted-stderr >&2\n"
                + "while [ $# -gt 0 ]; do\n"
                + "  if [ \"$1\" = \"--log\" ]; then shift; printf 'replacement started\\n' >> \"$1\"; fi\n"
                + "  shift\n"
                + "done\n"
                + "exit 1\n"
        );
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var signal = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            DaemonClient.OpenOnDaemonAsync(
                new OpenOnDaemonOptions
                {
                    Cwd = cwd,
                    Scope = cwd,
                    Version = "test",
                    CliEntry = script,
                    Env = env,
                    Signal = signal.Token,
                },
                new E2E.Cli.Session.OpenSessionOptions()
            )
        );
        Assert.Contains("replacement started", failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("raw-unredacted-stderr", failure.ToString(), StringComparison.Ordinal);
        Assert.Null(DaemonSocket.ReadDaemonMeta(address.Meta));
    }

    [Fact]
    public async Task Rejects_an_invalid_bearer_token_with_POLICY_DENIED()
    {
        await WithDaemonAsync(async meta =>
        {
            var denied = await Assert.ThrowsAsync<SessionErrorException>(() =>
                DaemonClient.SendDaemonRequestAsync(WithToken(meta, "wrong-token"), "test", new ListRequest())
            );
            Assert.Equal("POLICY_DENIED", denied.Code);
        });
    }

    [Fact]
    public async Task Refuses_mismatched_daemon_versions_for_open_tools_call_while_still_allowing_list_and_close()
    {
        await WithDaemonAsync(async meta =>
        {
            var mismatch = await Assert.ThrowsAsync<SessionErrorException>(() =>
                DaemonClient.SendDaemonRequestAsync(meta, "other", new ToolsRequest(null, null))
            );
            Assert.Equal("SESSION_DAEMON_MISMATCH", mismatch.Code);
            var listed = Assert.IsType<SessionsReply>(
                await DaemonClient.SendDaemonRequestAsync(meta, "other", new ListRequest())
            );
            Assert.Empty(listed.Sessions);
        });
    }

    [Fact]
    public void Prunes_stale_metadata_matching_its_token_without_deleting_a_replacement_daemon_record()
    {
        var baseDir = MakeTemp("e2e-cli-meta-");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(baseDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var env = new Dictionary<string, string?> { ["E2E_SESSION_DIR"] = baseDir };
        var address = DaemonSocket.SessionAddressFor(baseDir, env);
        var first = new DaemonMeta
        {
            Id = address.Id,
            Pid = 999999,
            Version = "0.26.0",
            Socket = DaemonSocket.DaemonSocketPath(address),
            Token = "tok-1",
            Cwd = baseDir,
            Scope = baseDir,
            Log = address.Log,
            StartedAt = "then",
        };
        var second = WithToken(first, "tok-2");
        DaemonSocket.WriteDaemonMeta(address.Meta, second);
        DaemonSocket.PruneStaleMeta(address.Meta, address.Lock, first);
        Assert.Equal("tok-2", DaemonSocket.ReadDaemonMeta(address.Meta)?.Token);

        File.WriteAllText(second.Log, "log");
        DaemonSocket.PruneStaleMeta(address.Meta, address.Lock, second);
        Assert.Null(DaemonSocket.ReadDaemonMeta(address.Meta));
        Assert.False(File.Exists(second.Log));

        if (!OperatingSystem.IsWindows())
        {
            var insecure = Path.Combine(baseDir, "insecure");
            Directory.CreateDirectory(insecure);
            File.SetUnixFileMode(
                insecure,
                UnixFileMode.UserRead
                    | UnixFileMode.UserWrite
                    | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead
                    | UnixFileMode.OtherRead
            );
            var insecureError = Assert.Throws<ConfigurationException>(() =>
                DaemonSocket.EnsureSessionDir(new Dictionary<string, string?> { ["E2E_SESSION_DIR"] = insecure })
            );
            Assert.Contains("mode 0700", insecureError.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Refuses_a_session_directory_path_a_file_stands_in_as_a_policy_error()
    {
        var baseDir = MakeTemp("e2e-cli-file-");
        var file = Path.Combine(baseDir, "file");
        File.WriteAllText(file, "");
        foreach (var dir in new[] { file, Path.Combine(file, "sessions") })
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                DaemonSocket.EnsureSessionDir(new Dictionary<string, string?> { ["E2E_SESSION_DIR"] = dir })
            );
            Assert.Equal("POLICY_DENIED", error.Code);
        }
    }

    [Fact]
    public void Redacts_tool_contracts_numeric_PINs_in_schema_data_custom_schema_extensions_and_preserves_structural_type_tokens()
    {
        static string Redact(string text) =>
            text.Replace("hunter2", "<secret:key>", StringComparison.Ordinal)
                .Replace("424242", "<secret:pin>", StringComparison.Ordinal)
                .Replace("string", "<secret:str>", StringComparison.Ordinal)
                .Replace("object", "<secret:obj>", StringComparison.Ordinal);

        using var schemaDocument = JsonDocument.Parse(
            """
            {
              "type": "object",
              "properties": {
                "hunter2": { "type": "string", "description": "the hunter2 value" },
                "pin": { "type": "number", "minimum": 424242, "maximum": 999999, "default": 424242 },
                "code": { "type": "number", "const": 424242 }
              },
              "required": ["hunter2", "code"]
            }
            """
        );
        var tool = new CatalogTool
        {
            Description = "Looks up hunter2.",
            InputSchema = schemaDocument.RootElement.Clone(),
        };
        var contract = Tools.ToolContract("unlock_hunter2", tool, true, true, Redact);
        Assert.Equal("unlock_<secret:key>", contract.Name);
        Assert.Equal("unlock_<secret:key> {<secret:key>, pin?, code}", contract.Signature);
        Assert.Equal(
            "string",
            contract.InputSchema.GetProperty("properties").GetProperty("<secret:key>").GetProperty("type").GetString()
        );
        var pin = contract.InputSchema.GetProperty("properties").GetProperty("pin");
        Assert.Equal(999999, pin.GetProperty("maximum").GetInt32());
        Assert.Equal("<secret:pin>", pin.GetProperty("default").GetString());
        Assert.False(pin.TryGetProperty("minimum", out _));
        Assert.Equal(
            "<secret:pin>",
            contract.InputSchema.GetProperty("properties").GetProperty("code").GetProperty("const").GetString()
        );
        var serialized = JsonSerializer.Serialize(contract);
        Assert.DoesNotContain("hunter2", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("424242", serialized, StringComparison.Ordinal);

        var schemaNode = JsonNode.Parse("""{"type":"object","x-hunter2":"val","example":{"hunter2":"ex"}}""");
        var redactedSchema = Assert.IsType<JsonObject>(Tools.RedactSchema(schemaNode, Redact));
        Assert.Equal("object", redactedSchema["type"]!.GetValue<string>());
        Assert.Equal("val", redactedSchema["x-<secret:key>"]!.GetValue<string>());
        Assert.Equal("ex", redactedSchema["example"]!["<secret:key>"]!.GetValue<string>());
    }

    private sealed class NumericActionsHost(SessionHostOptions options) : SessionHost(options)
    {
        public override IReadOnlyList<SessionInfo> List() =>
            [
                new SessionInfo(
                    "s1",
                    "standalone",
                    "web",
                    null,
                    null,
                    false,
                    123456,
                    "2026-01-01T00:00:00.000Z",
                    "2026-01-01T00:00:00.000Z",
                    null
                ),
            ];
    }

    [Fact]
    public async Task Keeps_numeric_session_action_counts_intact_when_a_numeric_PIN_is_registered_as_a_secret()
    {
        await WithDaemonAsync(
            async meta =>
            {
                var listed = Assert.IsType<SessionsReply>(
                    await DaemonClient.SendDaemonRequestAsync(meta, "test", new ListRequest())
                );
                Assert.Equal(123456, Assert.Single(listed.Sessions).Actions);
            },
            createHost: options => new NumericActionsHost(options),
            secrets: [E2E.Secret.Create("pin", "123456")]
        );
    }

    [Fact]
    public void Strips_MIME_parameters_while_preserving_valid_image_base_types()
    {
        static ImageContentBlock Image(string mime, string data) =>
            new() { MimeType = mime, Data = Encoding.UTF8.GetBytes(data) };

        var redacted = Tools.RedactResult(
            new CallToolResult
            {
                Content =
                [
                    Image("image/png; name=secret-sentinel", "abc"),
                    Image("image/svg+xml; charset=utf-8", "def"),
                    Image("image/avif", "ghi"),
                ],
            },
            text => text.Replace("secret-sentinel", "<secret:demo>", StringComparison.Ordinal)
        );
        var images = redacted.Content.OfType<ImageContentBlock>().ToList();
        Assert.Equal(["image/png", "image/svg+xml", "image/avif"], images.Select(image => image.MimeType));
        Assert.Equal(["abc", "def", "ghi"], images.Select(image => Encoding.UTF8.GetString(image.Data.Span)));
    }

    [Fact]
    public async Task Masks_a_split_secret_across_a_duringCall_flushCut_boundary()
    {
        const string secret = "split-secret-token-99";
        var ledger = new E2E.Internal.SecretLedger();
        ledger.Add([Secret.Create("tok", secret)]);
        var chunks = new List<string>();
        var output = new E2E.Cli.Session.SessionOutput(text => chunks.Add(text), ledger);
        await output.DuringCallAsync(() =>
        {
            output.Write(E2E.Cli.Session.OutputStream.Stdout, secret[..10]);
            return Task.FromResult(0);
        });
        output.Write(E2E.Cli.Session.OutputStream.Stdout, secret[10..]);
        output.End();
        Assert.DoesNotContain(secret, string.Join("", chunks), StringComparison.Ordinal);
    }

    [Fact]
    public void Gives_a_symlinked_config_and_its_target_one_daemon_scope()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dir = DaemonSocket.CanonicalPath(MakeTemp("e2e-cli-scope-"));
        var config = Path.Combine(dir, "e2e.config.json");
        File.WriteAllText(config, """{"targets":[]}""");
        var alias = Path.Combine(dir, "alias.config.json");
        File.CreateSymbolicLink(alias, config);
        var linkedDir = dir + "-link";
        Directory.CreateSymbolicLink(linkedDir, dir);
        _temps.Add(linkedDir);

        var fromAlias = DaemonSocket.ResolveSessionScope(dir, alias);
        Assert.Equal(config, fromAlias.Scope);
        Assert.Equal(config, fromAlias.ConfigPath);
        Assert.Equal(config, DaemonSocket.ResolveSessionScope(linkedDir).Scope);
        Assert.Equal(config, DaemonSocket.ResolveSessionScope(dir).Scope);
    }
}
