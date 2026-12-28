// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Engine;

// What upstream's `install.ts` says of a failed install. The download itself is Playwright's: the port only reads what it printed.
public sealed partial class WebEngineAdapter
{
    /// <summary>How much of the installer's output is kept to tell why it failed: the cause comes last.</summary>
    private const int InstallOutputLimit = 16 * 1024;

    /// <summary>The bound on one driver run: far past a slow download, so only a hung one is killed.</summary>
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(1);

    private const string DownloadHostVariable = "PLAYWRIGHT_DOWNLOAD_HOST";

    /// <summary>
    /// Why this host cannot run a local launch of <paramref name="name"/> in the given mode, or null when it can (upstream's
    /// <c>launchSupportProblem</c> of <c>install.ts</c>). A headed launch is Chromium only, and Linux WebKit cannot run as root.
    /// <paramref name="platform"/> and <paramref name="uid"/> are .NET-only test seams for upstream's patched <c>process.platform</c> and
    /// <c>process.getuid</c>; null reads the real host.
    /// </summary>
    internal static string? LaunchSupportProblem(
        BrowserName name,
        bool headed,
        OSPlatform? platform = null,
        int? uid = null
    )
    {
        if (headed && name != BrowserName.Chromium)
        {
            return $"headed mode is not supported on local {BrowserConnection.NameOf(name)}; run headless or use browser: \"chromium\"";
        }

        if (
            name == BrowserName.Webkit
            && (platform ?? BrowserConnection.CurrentPlatform()) == OSPlatform.Linux
            && (uid ?? BrowserConnection.CurrentUid()) == 0
        )
        {
            return "Linux WebKit cannot run as root; run an unprivileged user";
        }

        return null;
    }

    /// <summary>The message of a failed install of <paramref name="name"/> (upstream's <c>installFailure</c>).</summary>
    internal static string InstallFailure(
        BrowserName name,
        int exitCode,
        string output,
        Func<string, string?> environment
    )
    {
        var browser = BrowserConnection.NameOf(name);
        return "Playwright could not install "
            + browser
            + " (exit code "
            + exitCode.ToString(CultureInfo.InvariantCulture)
            + ")"
            + InstallCauseHint(output, environment)
            + "; run \"e2e install "
            + browser
            + "\" manually, then verify with \"e2e doctor\" ("
            + SkipInstallVariable
            + "=1 skips this step)";
    }

    /// <summary>
    /// The fix for the cause the installer's <paramref name="output"/> names, after <c>"; "</c>, or nothing for any other
    /// (upstream's <c>installCauseHint</c>). Upstream's proxy and <c>tar</c> hints have no case here: Playwright downloads
    /// through <c>HTTPS_PROXY</c> and unpacks the archive itself.
    /// </summary>
    internal static string InstallCauseHint(string output, Func<string, string?> environment)
    {
        var cache = BrowsersCache(environment(BrowsersPathVariable)) is { } directory
            ? directory
            : "the Playwright browser cache";
        if (UntrustedCertificate().IsMatch(output))
        {
            return "; if behind a corporate proxy or TLS inspection, set NODE_EXTRA_CA_CERTS=<ca.pem> (or NODE_USE_SYSTEM_CA=1) or set "
                + DownloadHostVariable
                + " to an internal mirror";
        }

        if (RejectedCertificate().IsMatch(output))
        {
            return "; check your system clock, the server TLS certificate, or the "
                + DownloadHostVariable
                + " hostname";
        }

        if (DiskFull().IsMatch(output))
        {
            return $"; free disk space in {cache} or set {BrowsersPathVariable} to another directory";
        }

        if (NotWritable().IsMatch(output))
        {
            return $"; check write permissions on {cache} (close running browsers or exclude it from antivirus if locked), or set {BrowsersPathVariable} to a writable directory";
        }

        if (CutShort().IsMatch(output))
        {
            return "; the download may have been cut short or altered by a proxy: retry or check "
                + DownloadHostVariable;
        }

        return string.IsNullOrEmpty(environment(DownloadHostVariable)) && UnreachableHost().IsMatch(output)
            ? "; check network access or set " + DownloadHostVariable + " to an internal mirror"
            : "";
    }

    /// <summary>
    /// Runs the Playwright CLI as <see cref="Microsoft.Playwright.Program.Main"/> does, but reads what it prints: that passes
    /// its output to this process's handles and returns only an exit code. Every byte is still written through, and the last
    /// of it goes to <paramref name="output"/>. .NET-only. Where the driver is not beside the application, the CLI runs
    /// through <c>Program.Main</c> and <paramref name="output"/> stays empty.
    /// </summary>
    internal static int RunPlaywrightCapturing(string[] args, StringBuilder output)
    {
        var driver = Path.Combine(AppContext.BaseDirectory, ".playwright");
        var architecture = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        var platform =
            OperatingSystem.IsWindows() ? "win32_x64"
            : OperatingSystem.IsMacOS() ? "darwin-" + architecture
            : "linux-" + architecture;
        var node = Environment.GetEnvironmentVariable("PLAYWRIGHT_NODEJS_PATH") is { Length: > 0 } declared
            ? declared
            : Path.Combine(driver, "node", platform, OperatingSystem.IsWindows() ? "node.exe" : "node");
        var cli = Path.Combine(driver, "package", "cli.js");
        if (
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH"))
            || !File.Exists(node)
            || !File.Exists(cli)
        )
        {
            return Microsoft.Playwright.Program.Main(args);
        }

        var start = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(cli);
        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["PW_LANG_NAME"] = "csharp";
        start.Environment["PW_LANG_NAME_VERSION"] = Environment.Version.ToString(2);
        using var process = Process.Start(start)!;
        using var deadline = new CancellationTokenSource(InstallTimeout);
        // Killing the tree closes the pipes, which ends the reads below.
        using var expired = deadline.Token.Register(() => process.Kill(entireProcessTree: true));
        try
        {
            var errors = Task.Run(() =>
                PassThrough(process.StandardError.BaseStream, Console.OpenStandardError, output)
            );
            PassThrough(process.StandardOutput.BaseStream, Console.OpenStandardOutput, output);
            errors.GetAwaiter().GetResult();
            process.WaitForExit();
            return process.ExitCode;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private static void PassThrough(Stream source, Func<Stream> open, StringBuilder output)
    {
        using var target = open();
        var buffer = new byte[4096];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            target.Write(buffer, 0, read);
            target.Flush();
            lock (output)
            {
                output.Append(Encoding.UTF8.GetString(buffer, 0, read));
                if (output.Length > InstallOutputLimit)
                {
                    output.Remove(0, output.Length - InstallOutputLimit);
                }
            }
        }
    }

    [GeneratedRegex(
        "UNABLE_TO_VERIFY_LEAF_SIGNATURE|SELF_SIGNED_CERT_IN_CHAIN|DEPTH_ZERO_SELF_SIGNED_CERT|unable to verify the first certificate|self-signed certificate",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex UntrustedCertificate();

    [GeneratedRegex(
        "CERT_HAS_EXPIRED|ERR_TLS_CERT_ALTNAME_INVALID|certificate has expired|does not match certificate's altnames",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex RejectedCertificate();

    [GeneratedRegex(@"\bENOSPC\b")]
    private static partial Regex DiskFull();

    [GeneratedRegex(@"\b(?:EACCES|EPERM|EBUSY)\b")]
    private static partial Regex NotWritable();

    [GeneratedRegex(@"SHA-256|truncated|size mismatch|ended after \d+ of \d+ bytes", RegexOptions.IgnoreCase)]
    private static partial Regex CutShort();

    [GeneratedRegex(
        "ENOTFOUND|EAI_AGAIN|ECONNREFUSED|ECONNRESET|ETIMEDOUT|UND_ERR_CONNECT_TIMEOUT|server returned code (?:403|407)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex UnreachableHost();
}

// Upstream's `install.ts`, as far as other hosts call it: the CLI runs it on the web engine.
public static partial class WebEngine
{
    /// <summary>
    /// <c>e2e install</c>: Playwright's CLI with <paramref name="args"/>, and after a failure one line on <paramref name="stderr"/>
    /// saying how to fix it (upstream's <c>e2e-web install</c> prints <c>installFailure</c>). <paramref name="playwright"/> is a test seam.
    /// </summary>
    internal static int RunInstallCommand(
        string[] args,
        TextWriter stderr,
        Func<string[], StringBuilder, int>? playwright = null
    )
    {
        var output = new StringBuilder();
        var run = playwright ?? WebEngineAdapter.RunPlaywrightCapturing;
        var exitCode = RunPlaywrightCli(args, forwarded => run(forwarded, output));
        if (exitCode != 0)
        {
            stderr.WriteLine(InstallCommandFailure(args, output.ToString(), Environment.GetEnvironmentVariable));
        }

        return exitCode;
    }

    private static string InstallCommandFailure(string[] args, string output, Func<string, string?> environment)
    {
        var command = "e2e " + string.Join(' ', args);
        // Playwright's words for a package manager that failed under --with-deps (upstream's linux-dependencies.ts).
        var libraries =
            args.Contains("--with-deps", StringComparer.Ordinal)
            && output.Contains("Installation process exited with code", StringComparison.Ordinal)
                ? "; fix the package manager error"
                : "";
        return "the install failed"
            + WebEngineAdapter.InstallCauseHint(output, environment)
            + libraries
            + "; run \""
            + command
            + "\" again, then verify with \"e2e doctor\"";
    }

    /// <summary>
    /// Runs the Playwright CLI with <paramref name="args"/> and returns its exit code (upstream <c>runPlaywrightCli</c>), keeping
    /// other tools' browsers as <see cref="WebEngineAdapter.RunChromiumInstall"/> does. <paramref name="playwright"/> is a test seam.
    /// Upstream spawns <c>node cli.js</c> and forwards SIGINT and SIGTERM to it; <c>Program.Main</c> runs in this process.
    /// </summary>
    internal static int RunPlaywrightCli(string[] args, Func<string[], int>? playwright = null)
    {
        // Program.Main starts the driver with this process's environment, so the value is set on the process.
        Environment.SetEnvironmentVariable(
            WebEngineAdapter.SkipBrowserGcVariable,
            Environment.GetEnvironmentVariable(WebEngineAdapter.SkipBrowserGcVariable) ?? "1"
        );
        return (playwright ?? Microsoft.Playwright.Program.Main)(args);
    }
}
