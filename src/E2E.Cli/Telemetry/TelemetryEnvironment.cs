// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>
/// The anonymous machine facts every event carries (upstream's <c>telemetry/environment.ts</c>): platform, architecture, resource class,
/// container, sandbox, CI vendor, the fleet running e2e on someone's behalf, the coding agent driving the shell, and the runtime versions. Each
/// field is a closed enumeration, a number, a version string, or a plain token; none is a path, a hostname, a username, or a value read from
/// the project. The port reports <c>runtime</c> <c>dotnet</c> and no <c>node_version</c>, and <c>package_manager</c> <c>dotnet</c>.
/// </summary>
internal static class TelemetryEnvironment
{
    /// <summary>Environment variables a CI vendor sets, and the name we report for it.</summary>
    private static readonly (string Variable, string Name)[] CiVendors =
    [
        ("GITHUB_ACTIONS", "github-actions"),
        ("GITLAB_CI", "gitlab"),
        ("CIRCLECI", "circleci"),
        ("BUILDKITE", "buildkite"),
        ("JENKINS_URL", "jenkins"),
        ("TRAVIS", "travis"),
        ("BITBUCKET_BUILD_NUMBER", "bitbucket"),
        ("TF_BUILD", "azure-pipelines"),
        ("TEAMCITY_VERSION", "teamcity"),
        ("CODEBUILD_BUILD_ID", "aws-codebuild"),
        ("VERCEL", "vercel"),
        ("NETLIFY", "netlify"),
        ("DRONE", "drone"),
        ("SEMAPHORE", "semaphore"),
        ("APPVEYOR", "appveyor"),
        ("WOODPECKER", "woodpecker"),
        ("EAS_BUILD", "eas"),
        ("BITRISE_IO", "bitrise"),
        ("CM_BUILD_ID", "codemagic"),
        ("CI_XCODE_CLOUD", "xcode-cloud"),
    ];

    /// <summary>
    /// Environment variables coding agents set in the shells they spawn. The markers are the ones <c>@vercel/detect-agent</c> checks; the
    /// value never matters, only that the variable is set.
    /// </summary>
    private static readonly (string Variable, string Name)[] CodingAgents =
    [
        ("CLAUDECODE", "claude-code"),
        ("CLAUDE_CODE", "claude-code"),
        ("CURSOR_AGENT", "cursor"),
        ("CURSOR_TRACE_ID", "cursor"),
        ("CODEX_SANDBOX", "codex"),
        ("CODEX_THREAD_ID", "codex"),
        ("CODEX_CI", "codex"),
        ("GEMINI_CLI", "gemini-cli"),
        ("COPILOT_GITHUB_TOKEN", "copilot"),
        ("COPILOT_MODEL", "copilot"),
        ("COPILOT_ALLOW_ALL", "copilot"),
        ("OPENCODE_CLIENT", "opencode"),
        ("AUGMENT_AGENT", "augment"),
        ("ANTIGRAVITY_AGENT", "antigravity"),
        ("REPL_ID", "replit"),
        ("AI_AGENT", "other"),
    ];

    /// <summary>
    /// Kernel release fragments that name the sandbox a machine is: a Firecracker microVM (Cloudflare Sandboxes, Fly Machines, Lambda) builds
    /// its own kernel and says so. WSL is read separately; Docker by its files.
    /// </summary>
    private static readonly (string Fragment, string Name)[] Sandboxes = [("firecracker", "firecracker")];

    /// <summary>
    /// The platform that runs e2e for its users, when it says so (upstream's <c>fleetName</c>). Every machine of such a fleet is new and runs
    /// once, so left to itself it would count as a new user; named, the fleet counts as one.
    /// </summary>
    public static string? FleetName(Func<string, string?> env)
    {
        var value = Env.Value(env, "E2E_TELEMETRY_FLEET")?.Trim();
        return value is null ? null : Token.PlainToken(value);
    }

    /// <summary>
    /// The id the environment states for itself, standing in for a machine that has no preferences file (upstream's <c>statedIdentity</c>): a
    /// fleet by its name, else the CI vendor when <c>CI</c> is set. Null on a person's machine, where the random per-machine id is the unit.
    /// </summary>
    public static string? StatedIdentity(Func<string, string?> env)
    {
        if (FleetName(env) is { } fleet)
        {
            return "fleet:" + fleet;
        }

        if (!E2EConfig.IsCi(env))
        {
            return null;
        }

        var vendor = FirstMarker(env, CiVendors);
        if (vendor is null && FirstMarker(env, CodingAgents) is not null)
        {
            return null;
        }

        return "ci:" + (vendor ?? "unknown");
    }

    /// <summary>The facts about this machine (upstream's <c>collectEnvironment</c>); <paramref name="host"/> names the kernel release and runtime version to describe, this machine's when null.</summary>
    public static JsonObject Collect(
        Func<string, string?> env,
        string version,
        (string Release, string RuntimeVersion)? host = null
    )
    {
        ArgumentNullException.ThrowIfNull(env);
        var (release, runtimeVersion) = host ?? (KernelRelease(), Environment.Version.ToString());
        return new JsonObject
        {
            ["os"] = Platform(),
            ["os_release"] = release,
            ["arch"] = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            ["cpu_count"] = Environment.ProcessorCount,
            ["memory_gb"] = (int)
                Math.Round(
                    GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / Math.Pow(2, 30),
                    MidpointRounding.AwayFromZero
                ),
            ["docker"] = InDocker(),
            ["wsl"] = InWsl(env, release),
            ["sandbox"] = SandboxName(release),
            ["tty"] = !Console.IsOutputRedirected,
            ["ci"] = E2EConfig.IsCi(env),
            ["ci_name"] = CiName(env),
            ["fleet"] = FleetName(env),
            ["coding_agent"] = FirstMarker(env, CodingAgents),
            ["runtime"] = "dotnet",
            ["runtime_version"] = runtimeVersion,
            ["package_manager"] = "dotnet",
            ["e2e_version"] = version,
        };
    }

    /// <summary>The kernel release, such as <c>6.18.36-generic</c>; the OS version where there is no <c>/proc</c> (upstream's <c>os.release()</c>).</summary>
    private static string KernelRelease()
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                return File.ReadAllText("/proc/sys/kernel/osrelease").Trim();
            }
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Fall through to the version the runtime reports.
            System.Diagnostics.Debug.WriteLine(cause.Message);
        }

        return Environment.OSVersion.Version.ToString();
    }

    /// <summary>The platform in Node's names, which the wire format keeps.</summary>
    private static string Platform() =>
        OperatingSystem.IsWindows() ? "win32"
        : OperatingSystem.IsMacOS() ? "darwin"
        : OperatingSystem.IsLinux() ? "linux"
        : "other";

    /// <summary>The name paired with the first marker variable that is set.</summary>
    private static string? FirstMarker(Func<string, string?> env, (string Variable, string Name)[] markers) =>
        markers.FirstOrDefault(marker => Env.Value(env, marker.Variable) is not null).Name;

    /// <summary>The first vendor whose marker is set; <c>unknown</c> when only <c>CI</c> is.</summary>
    private static string? CiName(Func<string, string?> env) =>
        FirstMarker(env, CiVendors) ?? (E2EConfig.IsCi(env) ? "unknown" : null);

    private static bool InDocker()
    {
        if (File.Exists("/.dockerenv"))
        {
            return true;
        }

        try
        {
            return File.ReadAllText("/proc/1/cgroup").Contains("docker", StringComparison.Ordinal);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool InWsl(Func<string, string?> env, string release) =>
        Env.Value(env, "WSL_DISTRO_NAME") is not null
        || release.Contains("microsoft", StringComparison.OrdinalIgnoreCase);

    /// <summary>The sandbox named in the kernel release, when one is.</summary>
    private static string? SandboxName(string release) =>
        Sandboxes.FirstOrDefault(entry => release.Contains(entry.Fragment, StringComparison.OrdinalIgnoreCase)).Name;
}
