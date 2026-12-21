// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.SessionTools;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>The flags of <c>e2e mcp</c>.</summary>
internal sealed class McpCommandOptions
{
    public string? Config { get; init; }

    public string? Target { get; init; }

    public bool Headed { get; init; }

    /// <summary>How a config file loads, when code declares what the file cannot hold (see <see cref="ServeOptions.LoadConfig"/>).</summary>
    public Func<string, Task<E2EConfig>>? LoadConfig { get; init; }

    public int MaxSessions { get; init; } = SessionHost.SessionBounds.Default;
}

/// <summary>
/// The <c>e2e mcp</c> command: claims stdout for the protocol, then serves. Over stdio, stdout is the JSON-RPC
/// stream, so anything else that writes there would corrupt the handshake. The transport keeps the process's
/// own stdout stream, and everything else that reaches <see cref="Console.Out"/> or <see cref="Console.Error"/>
/// goes to stderr, redacted, for the whole process: user code runs here and may print a secret.
/// </summary>
internal static class McpCommand
{
    /// <summary>Runs the server until the client disconnects or a signal arrives; returns the exit code.</summary>
    public static async Task<int> RunAsync(McpCommandOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var protocol = Console.OpenStandardOutput();
        var stdin = Console.OpenStandardInput();
        var stderr = Console.Error;
        var ledger = new SecretLedger();
        var output = new SessionOutput(text => stderr.Write(text), ledger, "e2e mcp");
        Console.SetOut(new SessionOutputWriter(output, OutputStream.Stdout));
        Console.SetError(new SessionOutputWriter(output, OutputStream.Stderr));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var guard = new SessionProcessGuard(output, "e2e mcp", _ => stop.Cancel());
        try
        {
            var code = await Server
                .ServeAsync(
                    new ServeOptions
                    {
                        Cwd = Environment.CurrentDirectory,
                        ConfigPath = options.Config,
                        Target = options.Target,
                        Headed = options.Headed,
                        LoadConfig = options.LoadConfig,
                        MaxSessions = options.MaxSessions,
                        Version = ModelHttp.PackageVersion(),
                        Stdin = stdin,
                        Stdout = protocol,
                        Log = line => output.Log("e2e mcp: " + line),
                        Output = output,
                        Secrets = ledger,
                    },
                    stop.Token
                )
                .ConfigureAwait(false);
            return guard.Crashed ? 1 : code;
        }
#pragma warning disable CA1031 // An uncaught error is reported on stderr and ends the server with exit code 1.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            output.Report("e2e mcp: [error] uncaught: " + Tools.CodedMessage(ex));
            return 1;
        }
        finally
        {
            // Kept installed through process exit so late user timers never write raw secrets to stdout or stderr.
            output.End();
        }
    }

    /// <summary>Logs an error nobody caught, redacted and held like what user code prints. Upstream's <c>onUncaught</c>.</summary>
    internal static void ReportUncaught(SessionOutput output, object? cause, bool fatal = false) =>
        SessionProcessGuard.ReportUncaught(output, "e2e mcp", cause, fatal);
}
