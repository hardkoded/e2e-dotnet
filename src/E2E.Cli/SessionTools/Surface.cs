// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Cli.SessionTools;

/// <summary>Which gateway serves a live session (upstream's <c>SessionGateway</c>).</summary>
internal enum SessionGateway
{
    Mcp,
    Cli,
}

/// <summary>
/// Gateway-specific phrasing for live sessions. Both <c>e2e mcp</c> and <c>e2e session</c> drive the same
/// <c>SessionHost</c> and tool catalog; only the hints in replies and error messages name the gateway's own commands.
/// Upstream's <c>session-tools/surface.ts</c>.
/// </summary>
internal sealed class SessionHints
{
    /// <summary>Where CLI users can read the e2e-dotnet skill across its supported <c>--skills</c> layouts.</summary>
    public const string CliSkillGuide = ".agents/skills/e2e-dotnet/SKILL.md (or .claude/skills/e2e-dotnet/SKILL.md)";

    /// <summary>Where an MCP agent reads how to write a test, said in the server's instructions and every session's opening.</summary>
    public const string McpWritingGuide =
        "Before you write or edit a test, read the writing-tests guide: the resource e2e://guide/writing-tests, or e2e guide writing-tests in a shell.";

    private SessionHints(SessionGateway gateway)
    {
        Gateway = gateway;
        var cli = gateway == SessionGateway.Cli;
        OpenName = cli ? "e2e session open" : "open_session";
        CloseName = cli ? "e2e session close" : "close_session";
        ToolsName = cli ? "e2e session tools" : "tools";
        ArgName = cli ? static name => "--" + name : static name => name;
        ReopenHint = cli ? "run e2e session open again" : "open_session again";
        ServedIn = cli ? "in e2e session" : "over MCP";
        CallExample = tool => cli ? "e2e session call " + tool : "call {tool: " + JsonQuote.Of(tool) + "}";
        ToolDetailExample = tool =>
            cli
                ? (tool is null ? "e2e session tools <tool>" : "e2e session tools " + tool)
                : (tool is null ? "tools {tool}" : "tools {tool: " + JsonQuote.Of(tool) + "}");
        CallSyntax = cli ? "e2e session call <tool> [args]" : "call {tool, args}";
        PassSession = id =>
            cli
                ? "Pass --session " + id + " to e2e session tools, call, and close."
                : "Pass session \"" + id + "\" to tools, call, and close_session.";
        PassSessionPrompt = cli ? "pass --session <id> to name one" : "pass session to name one";
        TargetHint = cli
            ? "pass --target <name> to e2e session open"
            : "pass target to open_session, or start e2e mcp --target <name>";
        MaxSessionsFlag = limit => cli ? "max " + limit + " sessions" : "e2e mcp --max-sessions " + limit;
        OriginConfig = file =>
            cli
                ? "config " + file + ", read with the session daemon's environment."
                : "config " + file + ", read with the e2e mcp server's environment, not your shell's.";
        OriginEngine = pkg =>
            "no config file: one target on "
            + pkg
            + ", every other setting at its default. e2e run and "
            + (cli ? "e2e session open --test" : "open_session {test}")
            + " need an e2e.config.json (e2e init writes one).";
        WritingGuide = cli
            ? "Before you write or edit a test, read the e2e-dotnet skill: " + CliSkillGuide + "."
            : McpWritingGuide;
        CloseWhenDone = cli ? "Run e2e session close when you are done." : "Call close_session when you are done.";
        DetachHint =
            "Use "
            + CloseName
            + " to detach. The test stays held until you press Enter in its terminal or run npx e2e run --step next.";
        CloseSessionFirst = id =>
            cli ? "e2e session close --session " + id + " first" : "close_session " + id + " first";
        CloseOneFirst = cli ? "run e2e session close --session <id> first" : "close_session one first";
        EngineWithConfig = found =>
            (cli ? "--engine" : "engine")
            + " opens a session where there is no config file, and "
            + found
            + " exists; leave "
            + (cli ? "--engine" : "engine")
            + " out to open one of its targets, and pass "
            + (cli ? "--path" : "path")
            + " to open on one page of its app";
        NestedConfigHint = file =>
            cli
                ? "run from "
                    + Shell.ShellArgument(file[..file.LastIndexOf('/')], OperatingSystem.IsWindows())
                    + ", or pass --config "
                    + Shell.ShellArgument(file, OperatingSystem.IsWindows())
                    + " to e2e session open"
                : "pass config: \"" + file + "\" to open_session";
        MissingConfigHint = cli
            ? "pass --engine to e2e session open to open a session without one: --engine @e2e-dev/web --url <app URL>, or --engine '{\"package\":\"@e2e-dev/mobile\",\"options\":{\"platform\":\"ios\"}}' --app '{\"bundleId\":\"<app>\"}'"
            : "pass engine to open_session to open a session without one: {engine: \"@e2e-dev/web\", app: {url: \"<app URL>\"}}, or {engine: {package: \"@e2e-dev/mobile\", options: {platform: \"ios\"}}, app: {bundleId: \"<app>\"}}";
        RerunTest = test =>
            cli
                ? "e2e session close, then e2e session open --test " + JsonQuote.Of(test)
                : "close_session, then open_session {test: \"" + test + "\"}";
    }

    public SessionGateway Gateway { get; }

    public string OpenName { get; }

    public string CloseName { get; }

    public string ToolsName { get; }

    public Func<string, string> ArgName { get; }

    public string ReopenHint { get; }

    public string ServedIn { get; }

    public Func<string, string> CallExample { get; }

    public Func<string?, string> ToolDetailExample { get; }

    public string CallSyntax { get; }

    public Func<string, string> PassSession { get; }

    public string PassSessionPrompt { get; }

    public string TargetHint { get; }

    public Func<int, string> MaxSessionsFlag { get; }

    public Func<string, string> OriginConfig { get; }

    public Func<string, string> OriginEngine { get; }

    public string WritingGuide { get; }

    public string CloseWhenDone { get; }

    public string DetachHint { get; }

    public Func<string, string> CloseSessionFirst { get; }

    public string CloseOneFirst { get; }

    public Func<string, string> EngineWithConfig { get; }

    /// <summary>What to do with a config found below the working directory, given its <c>/</c>-separated relative path.</summary>
    public Func<string, string> NestedConfigHint { get; }

    public string MissingConfigHint { get; }

    public Func<string, string> RerunTest { get; }

    public static SessionHints For(SessionGateway gateway) => gateway == SessionGateway.Cli ? Cli : Mcp;

    private static readonly SessionHints Mcp = new(SessionGateway.Mcp);

    private static readonly SessionHints Cli = new(SessionGateway.Cli);
}

/// <summary>JSON quoting as upstream's <c>JSON.stringify</c> writes a string, without escaping non-ASCII text.</summary>
internal static class JsonQuote
{
    public static string Of(string text) =>
        System.Text.Json.JsonSerializer.Serialize(text, E2E.Cli.SessionTools.Tools.Json);
}
