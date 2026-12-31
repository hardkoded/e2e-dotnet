// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

// The program the server() tests start, standing in for the `node -e` scripts of upstream's managed-process tests.
//   serve <port> [ignore-sigterm]  answers every request with 200 on 127.0.0.1 until it is stopped
//   serve-for <port> <ms>          serves for that long, then exits
//   spawn <port>                   starts `serve <port>` as a child, then exits at once
//   serve-exit <port> <mode> <prefix>  upstream's app-command-exit server.cjs: writes its pid to <prefix>pid and <prefix> to `starts`, and serves; once
//                                  <prefix>exit-now exists it prints 30 lines and `APP_SECRET`, then exits with <mode>, or sends itself SIGTERM for `SIGTERM`
//   serve-logged <port>            appends `app` to startup.log in the working directory, then serves like `serve`
//   serve-crash <port>             serve-logged that, once a file named `crash` exists in the working directory, prints `fatal: boom from shared app` to stderr and exits 1
//   serve-launcher <port>          starts `serve-logged <port>` as a child that outlives it, then exits 0 once a file named `exit-leader` exists in the working directory
//   serve-graceful <port> <file>   serves; on SIGTERM it writes `finished` to the file 50 ms later and exits 0
//   mcp-services <dir> <port> <logged|slow>  the CLI's e2e mcp server over the code config of services.test.ts (see McpServicesHost)
//   serve-hold <port>              serves; on SIGTERM it writes `stopping` to the working directory, then writes `stopped` and exits 0 once `release-stop` exists there
//   serve-receipt <port> <file> <dir>  serves; on SIGTERM it writes {"projectExists":<whether dir exists>} to the file 100 ms later and exits 0
//   wrap <pidFile> <mode> <arg>... starts `<mode> <arg>...` as a child, writes its pid to the file, and exits 0 on SIGTERM, staying up until then
//   idle                           stays up and answers nothing
//   exit <code>                    exits with the code
//   chatter <code>                 prints a line to stdout and one to stderr, then exits with the code
//   print-numbered <count>           prints count colored, numbered lines ended by CRLF, then stays up
//   leak <token>                   prints the token to stderr three ways (whole, split across two writes, no newline), then "printed" to stdout
//   print <code|stay> <line>...    prints each line to stdout, then exits with the code or stays up
//   echo-input <template>          reads the JSON object on stdin and prints the template with {name} replaced by that property
//   print-template <template>      prints the template with ${NAME} replaced by that environment variable, then stays up
//   write-env <file>               writes the environment, one NAME=VALUE per line, to the file, then exits
//   file-lock-worker <lock> <log> <exitedPid> <startAt> <stop>  upstream's helpers/file-lock-worker.ts: takes the lock over and over (see FileLockWorker)
//   refresh-worker <file> <tokenUrl> <apiUrl>  upstream's oauth/helpers/refresh-worker.ts: one call over the stored login (see RefreshWorker)
//   warn-while-encoding              installs StrayRejections, warns through it while another thread sets Console.OutputEncoding, then prints "done"
if (args.Length == 0)
{
    return 2;
}

switch (args[0])
{
    case "serve":
        return await Serve(
            int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture),
            args.Length > 2 && args[2] == "ignore-sigterm"
        );
    case "serve-for":
        var port = int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
        var stop = Task.Delay(int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
        await Task.WhenAny(Serve(port, false), stop);
        return 0;
    case "spawn":
        var child = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        child.ArgumentList.Add("serve");
        child.ArgumentList.Add(args[1]);
        System.Diagnostics.Process.Start(child);
        return 0;
    case "serve-exit":
        var control = args.Length > 3 ? args[3] : "";
        File.WriteAllText(
            control + "pid",
            Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)
        );
        File.AppendAllText("starts", control + "\n");
        _ = Task.Run(async () =>
        {
            while (!File.Exists(control + "exit-now"))
            {
                await Task.Delay(10);
            }

            var lines = Enumerable.Range(0, 30).Select(index => "app output " + index);
            Console.Out.Write(
                string.Join('\n', lines)
                    + "\napp exiting intentionally: "
                    + Environment.GetEnvironmentVariable("APP_SECRET")
                    + "\n"
            );
            Console.Out.Flush();
            if (args[2] == "SIGTERM")
            {
                System.Diagnostics.Process.Start(
                    "kill",
                    ["-TERM", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)]
                );
                return;
            }

            Environment.Exit(int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
        });
        return await Serve(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), false);
    case "serve-logged":
        File.AppendAllText("startup.log", "app\n");
        return await Serve(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), false);
    case "serve-crash":
        File.AppendAllText("startup.log", "app\n");
        _ = Task.Run(async () =>
        {
            while (!File.Exists("crash"))
            {
                await Task.Delay(10);
            }

            Console.Error.WriteLine("fatal: boom from shared app");
            Environment.Exit(1);
        });
        return await Serve(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), false);
    case "serve-launcher":
        var served = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        served.ArgumentList.Add("serve-logged");
        served.ArgumentList.Add(args[1]);
        System.Diagnostics.Process.Start(served);
        while (!File.Exists("exit-leader"))
        {
            await Task.Delay(10);
        }

        return 0;
    case "serve-env":
        // Appends "<name>=<value>" for the variable args[3] to the file args[2], then serves on args[1]: what the env function gave the app.
        File.AppendAllText(args[2], args[3] + "=" + Environment.GetEnvironmentVariable(args[3]) + "\n");
        return await Serve(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), false);
    case "serve-graceful":
        return await ServeGraceful(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), args[2]);
    case "serve-events":
        // Upstream's services.test.ts SERVER: appends "app start <PORT> <ALPHA_URL>" to the file args[2], "app stop" when it is stopped, and serves on args[1].
        return await ServeEvents(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), args[2]);
    case "serve-events-hold":
        // serve-events with the shutdown held, as upstream's heldAppProject: appends "app stopping" on SIGTERM, then "app stop" once the file release-stop is beside the events file.
        return await ServeEvents(
            int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture),
            args[2],
            hold: true
        );
    case "serve-events-exit":
        // serve-events that appends "app exit" and exits 1 when /exit is requested, as upstream's exiting.cjs.
        return await ServeEventsExit(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), args[2]);
    case "mcp-services":
        // The e2e mcp server of the stdin-close tests of services.test.ts, over the code config that declares their services (see McpServicesHost).
        return await McpServicesHost.RunAsync(
            args[1],
            int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture),
            args[3]
        );
    case "serve-peer":
        // Upstream's peer.cjs of services.test.ts: answers its name, with 503 until the file <peer>.up is there.
        return await ServePeer(args[1], args[2], int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
    case "serve-hold":
        return await ServeHold(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
    case "serve-receipt":
        return await ServeReceipt(
            int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture),
            args[2],
            args[3]
        );
    case "wrap":
        return await Wrap(args[1], args.Skip(2).ToArray());
    case "idle":
        await Task.Delay(Timeout.Infinite);
        return 0;
    case "exit":
        return int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
    case "leak":
        // The tool of the mcp-user-output port: the token on stderr whole, split across two writes, and with no newline, then "printed" on stdout.
        Console.Error.WriteLine("tool stderr: " + args[1]);
        Console.Error.Write("tool stderr split: " + args[1][..9]);
        Console.Error.Flush();
        Console.Error.WriteLine(args[1][9..]);
        Console.Error.Write("tool stderr no newline: " + args[1]);
        Console.Out.WriteLine("printed");
        return 0;
    case "chatter":
        Console.Out.WriteLine("to stdout");
        Console.Error.WriteLine("to stderr");
        return int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
    case "print":
        foreach (var line in args.Skip(2))
        {
            Console.Out.WriteLine(line);
        }

        Console.Out.Flush();
        if (args[1] == "stay")
        {
            await Task.Delay(Timeout.Infinite);
        }

        return int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
    case "print-numbered":
        // args[1] lines "line NNNN xxx...", each red and ended by CRLF, then it stays up.
        for (var number = 1; number <= int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture); number++)
        {
            Console.Out.Write($"\u001b[31mline {number:D4} {new string('x', 60)}\u001b[0m\r\n");
        }

        Console.Out.Flush();
        await Task.Delay(Timeout.Infinite);
        return 0;
    case "echo-input":
        var echoed = args[1];
        using (var document = System.Text.Json.JsonDocument.Parse(await Console.In.ReadToEndAsync()))
        {
            foreach (var property in document.RootElement.EnumerateObject())
            {
                echoed = echoed.Replace(
                    "{" + property.Name + "}",
                    property.Value.GetString(),
                    StringComparison.Ordinal
                );
            }
        }

        Console.Out.WriteLine(echoed);
        return 0;
    case "print-template":
        var text = args[1];
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            text = text.Replace("${" + entry.Key + "}", (string?)entry.Value, StringComparison.Ordinal);
        }

        Console.Out.WriteLine(text);
        Console.Out.Flush();
        await Task.Delay(Timeout.Infinite);
        return 0;
    case "write-env":
        var lines = new List<string>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            lines.Add(entry.Key + "=" + entry.Value);
        }

        File.WriteAllLines(args[1], lines);
        return 0;
    case "file-lock-worker":
        await FileLockWorker.RunAsync(args[1], args[2], args[3], args[4], args[5]);
        return 0;
    case "refresh-worker":
        await RefreshWorker.RunAsync(args[1], args[2], args[3]);
        return 0;
    case "warn-while-encoding":
        ConsoleLock.WarnWhileEncoding();
        return 0;
    default:
        return 2;
}

static async Task<int> Serve(int port, bool ignoreSigterm)
{
    // Ignoring SIGTERM proves the runner escalates to a kill.
    using var registration = ignoreSigterm
        ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => context.Cancel = true)
        : null;
    var listener = new TcpListener(IPAddress.Loopback, port);
    listener.Start();
    while (true)
    {
        var client = await listener.AcceptTcpClientAsync();
        _ = Task.Run(async () =>
        {
            using (client)
            {
                var stream = client.GetStream();
                var buffer = new byte[4096];
                var seen = new StringBuilder();
                while (!seen.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        return;
                    }

                    seen.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                // As upstream's startup server.cjs: `/never-ready` answers 503, which no readiness probe accepts.
                var status = seen.ToString().StartsWith("GET /never-ready ", StringComparison.Ordinal)
                    ? "503 Service Unavailable"
                    : "200 OK";
                await stream.WriteAsync(
                    Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok")
                );
            }
        });
    }
}

static async Task<int> ServePeer(string name, string peer, int port)
{
    var listener = new TcpListener(IPAddress.Loopback, port);
    listener.Start();
    File.WriteAllText(name + ".up", "");
    while (true)
    {
        using var client = await listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var buffer = new byte[4096];
        var seen = new StringBuilder();
        while (!seen.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer);
            if (read == 0)
            {
                break;
            }

            seen.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        var status = File.Exists(peer + ".up") ? "200 OK" : "503 Service Unavailable";
        await stream.WriteAsync(
            Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status}\r\nContent-Length: {name.Length}\r\nConnection: close\r\n\r\n{name}"
            )
        );
    }
}

static async Task<int> ServeGraceful(int port, string finished)
{
    using var registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        Thread.Sleep(50);
        File.WriteAllText(finished, "finished");
        Environment.Exit(0);
    });
    return await Serve(port, false);
}

static async Task<int> ServeEvents(int port, string events, bool hold = false)
{
    Append(
        events,
        "app start "
            + Environment.GetEnvironmentVariable("PORT")
            + " "
            + Environment.GetEnvironmentVariable("ALPHA_URL")
            + "\n"
    );
    using var registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        if (hold)
        {
            File.AppendAllText(events, "app stopping\n");
            // A test that died before it released the stop must not leave this process holding its port.
            var release = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(events))!, "release-stop");
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!File.Exists(release) && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(10);
            }
        }

        File.AppendAllText(events, "app stop\n");
        Environment.Exit(0);
    });
    return await Serve(port, false);
}

// Upstream's appendFileSync appends whole lines from several processes at once; .NET's append seeks to the end, so one writes at a time.
static void Append(string file, string text)
{
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (true)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.None);
            stream.Write(Encoding.UTF8.GetBytes(text));
            return;
        }
        catch (IOException) when (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }
    }
}

static async Task<int> ServeEventsExit(int port, string events)
{
    File.AppendAllText(events, "app start\n");
    var listener = new TcpListener(IPAddress.Loopback, port);
    listener.Start();
    while (true)
    {
        var client = await listener.AcceptTcpClientAsync();
        _ = Task.Run(async () =>
        {
            using (client)
            {
                var stream = client.GetStream();
                var buffer = new byte[4096];
                var seen = new StringBuilder();
                while (!seen.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        return;
                    }

                    seen.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                await stream.WriteAsync(
                    Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok")
                );
                if (seen.ToString().Contains("GET /exit", StringComparison.Ordinal))
                {
                    File.AppendAllText(events, "app exit\n");
                    Environment.Exit(1);
                }
            }
        });
    }
}

static async Task<int> ServeHold(int port)
{
    using var registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        File.WriteAllText("stopping", "started");
        // A test that died before it released the stop must not leave this process holding its port.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!File.Exists("release-stop") && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        File.WriteAllText("stopped", "stopped");
        Environment.Exit(0);
    });
    return await Serve(port, false);
}

static async Task<int> ServeReceipt(int port, string receipt, string project)
{
    using var registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        Thread.Sleep(100);
        File.WriteAllText(receipt, "{\"projectExists\":" + (Directory.Exists(project) ? "true" : "false") + "}");
        Environment.Exit(0);
    });
    return await Serve(port, false);
}

static async Task<int> Wrap(string pidFile, string[] childArgs)
{
    var info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    foreach (var arg in childArgs)
    {
        info.ArgumentList.Add(arg);
    }

    var child = System.Diagnostics.Process.Start(info)!;
    File.WriteAllText(pidFile, child.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    using var registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        Environment.Exit(0);
    });
    await Task.Delay(Timeout.Infinite);
    return 0;
}
