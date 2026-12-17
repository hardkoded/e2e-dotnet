// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Cli.Tests.Helpers;
using E2E.Internal;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Tests.McpServer;

/// <summary>
/// <c>e2e mcp</c> end to end: the built CLI serving over stdio to a real MCP client. The server's tool list is
/// four tools; everything a session can do is a catalog behind <c>call</c>.
/// </summary>
public sealed class E2EMcpTests : IClassFixture<E2EMcpTests.Served>
{
    private readonly Served _served;

    public E2EMcpTests(Served served)
    {
        _served = served;
    }

    [Fact]
    public async Task Serves_four_fixed_tools_and_the_guide_resources()
    {
        var client = _served.Cli.Client;
        var tools = await client.ListToolsAsync();
        Assert.Equal(["open_session", "tools", "call", "close_session"], tools.Select(tool => tool.Name));
        var callTool = tools.Single(tool => tool.Name == "call").ProtocolTool;
        Assert.Contains(
            "call {tool: \"tap\", args: {target: \"n42\"}, session: \"<id>\"}",
            callTool.Description,
            StringComparison.Ordinal
        );
        Assert.Equal("object", callTool.InputSchema.GetProperty("type").GetString());
        Assert.Equal(
            ["tool"],
            callTool.InputSchema.GetProperty("required").EnumerateArray().Select(name => name.GetString())
        );
        Assert.True(tools.Single(tool => tool.Name == "tools").ProtocolTool.Annotations?.ReadOnlyHint);
        // Only `tools` stays closed-world: open_session, call, and close_session (via teardown hooks and provider release) reach the app; an omitted hint would mean true.
        Assert.Equal(
            new Dictionary<string, bool?>
            {
                ["open_session"] = true,
                ["tools"] = false,
                ["call"] = true,
                ["close_session"] = true,
            },
            tools.ToDictionary(tool => tool.Name, tool => tool.ProtocolTool.Annotations?.OpenWorldHint)
        );
        var open = tools.Single(tool => tool.Name == "open_session").ProtocolTool.InputSchema.GetProperty("properties");
        Assert.True(open.TryGetProperty("target", out _));
        Assert.True(open.TryGetProperty("config", out _));
        Assert.Equal("boolean", open.GetProperty("headed").GetProperty("type").GetString());
        Assert.Contains(
            "call {tool, args} runs one of those tools",
            client.ServerInstructions,
            StringComparison.Ordinal
        );
        Assert.Contains("Several sessions can be open at once", client.ServerInstructions, StringComparison.Ordinal);
        // e2e-inc/e2e#2797: the instructions name the project-less desktop session, and ask for a test only when the agent writes one.
        Assert.Contains(
            "To use a desktop app on this computer for the user (open it, click, type, read a result), no project is needed: open_session {engine: {package: \"@e2e-dev/desktop\", options: {platform: \"macos\"}}, app: {bundleId: \"<app>\"}} (platform \"windows\" on Windows).",
            client.ServerInstructions,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "or, with no project, the app open_session names by engine.",
            client.ServerInstructions,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(" Write the test (an E2ETest class", client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains(
            "When you write one, write it (an E2ETest class, or MobileAppTest or WinAppTest for a mobile or Windows target) while you walk the flow",
            client.ServerInstructions,
            StringComparison.Ordinal
        );
        var openTool = tools.Single(tool => tool.Name == "open_session").ProtocolTool;
        Assert.Contains(
            "Open a live session on one target of an e2e project, or on an app with no project.",
            openTool.Description,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "for a desktop app on this computer, {engine: {package: \"@e2e-dev/desktop\", options: {platform: \"macos\"}}, app: {bundleId: \"<app>\"}} (platform \"windows\" on Windows)",
            openTool.Description,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Before you write or edit a test, read the writing-tests guide: the resource e2e://guide/writing-tests, or e2e guide writing-tests in a shell.",
            client.ServerInstructions,
            StringComparison.Ordinal
        );

        var resources = await client.ListResourcesAsync();
        Assert.Superset(
            new HashSet<string>(["e2e://guide", "e2e://guide/mcp", "e2e://guide/writing-tests"]),
            resources.Select(resource => resource.Uri).ToHashSet()
        );
        var guide = await client.ReadResourceAsync("e2e://guide/mcp");
        Assert.Contains(
            "# Driving the app over MCP",
            Assert.IsType<TextResourceContents>(guide.Contents[0]).Text,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Refuses_tools_and_call_before_a_session_is_open()
    {
        var listed = await _served.InvokeAsync("tools");
        Assert.True(listed.IsError);
        Assert.Contains("NO_SESSION", listed.Text, StringComparison.Ordinal);
        var observed = await _served.InvokeAsync("call", new() { ["tool"] = "observe" });
        Assert.True(observed.IsError);
        Assert.Contains("NO_SESSION", observed.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_an_argument_a_fixed_tool_does_not_declare_at_the_protocol_layer_before_anything_runs()
    {
        // The server validates against the closed schema before the handler runs: the refusal names the tool
        // and the key, and no session opened.
        foreach (
            var (name, args, key) in new (string, Dictionary<string, object?>, string)[]
            {
                ("open_session", new() { ["headless"] = true }, "headless"),
                ("tools", new() { ["all"] = true }, "all"),
                ("call", new() { ["tool"] = "observe", ["verbose"] = true }, "verbose"),
                ("close_session", new() { ["force"] = true }, "force"),
            }
        )
        {
            var refused = await _served.InvokeAsync(name, args);
            Assert.True(refused.IsError, name);
            Assert.Contains(
                "Invalid arguments for tool " + name + ": Unrecognized key: \"" + key + "\"",
                refused.Text,
                StringComparison.Ordinal
            );
        }

        var listed = await _served.InvokeAsync("tools");
        Assert.True(listed.IsError);
        Assert.Contains("NO_SESSION", listed.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opens_a_session_with_its_catalog_then_locates_acts_fills_a_secret_and_keeps_the_screenshot_afterwards()
    {
        var opened = await _served.InvokeAsync("open_session");
        Assert.False(opened.IsError, opened.Text);
        Assert.Matches(
            new Regex(
                @"^Session \S+ open on target ""web"" \(platform web, engine web [^)]+\), headless; config .*e2e\.config\.json, read with the e2e mcp server's environment, not your shell's\.",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            opened.Text
        );
        Assert.Contains($"App: {_served.App.Url}/.", opened.Text, StringComparison.Ordinal);
        Assert.Contains("Secrets: \"adminPassword\", \"apiKey\".", opened.Text, StringComparison.Ordinal);
        Assert.Contains(
            "Tools (run one with call {tool, args}; tools {tool} shows a tool's arguments):",
            opened.Text,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Before you write or edit a test, read the writing-tests guide: the resource e2e://guide/writing-tests, or e2e guide writing-tests in a shell.",
            opened.Text,
            StringComparison.Ordinal
        );
        string[] names =
        [
            "observe",
            "tap",
            "double_tap",
            "long_press",
            "right_click",
            "hover",
            "type",
            "press",
            "select",
            "check",
            "uncheck",
            "clear",
            "upload",
            "drag",
            "scroll_to",
            "scroll",
            "navigate",
            "back",
            "resize_viewport",
            "switch_tab",
            "close_tab",
            "screenshot",
            "tap_at",
            "hover_at",
            "drag_at",
            "type_at",
            "press_at",
            "select_at",
            "type_secret",
            "locate",
            "start_recording",
            "stop_recording",
            "test_lines",
        ];
        Assert.Equal(names, ServedCli.CatalogNames(opened.Text));
        Assert.Contains(
            "- tap {target, modifiers?}: Tap or click one node: the gesture for a button, link, menu item, tab, checkbox, row, or field.\n",
            opened.Text,
            StringComparison.Ordinal
        );
        Assert.Matches(
            new Regex(
                @"^- locate \{role\?, name\?, text\?, label\?, placeholder\?, testId\?, exact\?\}: .* \[read-only\]$",
                RegexOptions.Multiline,
                TimeSpan.FromSeconds(5)
            ),
            opened.Text
        );
        Assert.Matches(
            new Regex(
                @"\n\nScreen: revision b\d+, path /, \d+ nodes, not listed\..*\z",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            opened.Text
        );
        Assert.DoesNotContain("button \"Increment\"", opened.Text, StringComparison.Ordinal);
        var sessionId = Regex
            .Match(opened.Text, @"^Session (\S+) open", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Groups[1]
            .Value;

        var listed = await _served.InvokeAsync("tools");
        Assert.False(listed.IsError, listed.Text);
        Assert.Contains($"Session {sessionId} on target \"web\": 33 tools.", listed.Text, StringComparison.Ordinal);
        Assert.Equal(ServedCli.CatalogLines(opened.Text), ServedCli.CatalogLines(listed.Text));
        var detail = await _served.InvokeAsync("tools", new() { ["tool"] = "type_secret" });
        Assert.Contains("Arguments (JSON Schema):", detail.Text, StringComparison.Ordinal);
        Assert.Contains("\"required\"", detail.Text, StringComparison.Ordinal);
        var unknown = await _served.InvokeAsync("tools", new() { ["tool"] = "teleport" });
        Assert.True(unknown.IsError);
        Assert.Contains("UNKNOWN_TOOL", unknown.Text, StringComparison.Ordinal);
        Assert.Contains(
            "tools: observe, tap, double_tap, long_press, right_click, hover, type, press",
            unknown.Text,
            StringComparison.Ordinal
        );

        var unique = await _served.CallAsync("locate", new() { ["role"] = "button", ["name"] = "Increment" });
        Assert.False(unique.IsError, unique.Text);
        Assert.Contains("1 node matches", unique.Text, StringComparison.Ordinal);
        Assert.Contains("Use: Screen.GetByRole(\"button\", \"Increment\")", unique.Text, StringComparison.Ordinal);
        var ambiguous = await _served.CallAsync("locate", new() { ["text"] = "Duplicated" });
        Assert.Contains("2 nodes match", ambiguous.Text, StringComparison.Ordinal);
        Assert.Contains("LOCATOR_AMBIGUOUS", ambiguous.Text, StringComparison.Ordinal);
        var missing = await _served.CallAsync("locate", new() { ["label"] = "Nowhere" });
        Assert.Contains("0 nodes match", missing.Text, StringComparison.Ordinal);
        Assert.Contains("LOCATOR_NOT_FOUND", missing.Text, StringComparison.Ordinal);

        var observed = await _served.CallAsync("observe");
        var tapped = await _served.CallAsync(
            "tap",
            new() { ["target"] = ServedCli.RefOf(observed.Text, "button \"Increment\"") }
        );
        Assert.False(tapped.IsError, tapped.Text);

        // An action reports what changed on screen, and after its lead the test line that repeats it.
        Assert.Matches(
            new Regex(
                @"^Tapped #\S+\.\nTest line: await Screen\.GetByRole\(""button"", ""Increment""\)\.TapAsync\(\);\n\nScreen changes since revision",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            tapped.Text
        );
        var after = await _served.CallAsync("observe");
        Assert.Contains("status \"Counter\" text=\"1\"", after.Text, StringComparison.Ordinal);

        // Arguments are checked against the tool's own schema before it runs.
        var malformed = await _served.CallAsync("tap", new() { ["target"] = 42 });
        Assert.True(malformed.IsError);
        Assert.StartsWith("INVALID_ARGUMENT: call tap: target: ", malformed.Text, StringComparison.Ordinal);
        Assert.Contains("tools {tool: \"tap\"} shows its arguments", malformed.Text, StringComparison.Ordinal);

        // An argument the tool does not declare is refused the same way, never stripped and acted on.
        var decorated = await _served.CallAsync(
            "tap",
            new() { ["target"] = ServedCli.RefOf(after.Text, "button \"Increment\""), ["force"] = true }
        );
        Assert.True(decorated.IsError);
        Assert.Equal(
            "INVALID_ARGUMENT: call tap: Unrecognized key: \"force\"; tools {tool: \"tap\"} shows its arguments",
            decorated.Text
        );
        var nameless = await _served.CallAsync("teleport");
        Assert.True(nameless.IsError);
        Assert.Contains("UNKNOWN_TOOL", nameless.Text, StringComparison.Ordinal);
        var elsewhere = await _served.InvokeAsync("call", new() { ["tool"] = "observe", ["session"] = "not-this-one" });
        Assert.True(elsewhere.IsError);
        Assert.Contains(
            $"NO_SESSION: session \"not-this-one\" is not open; open: {sessionId} on \"web\"",
            elsewhere.Text,
            StringComparison.Ordinal
        );

        // A stale node id is refused with its code first and the node named, and no other node is acted on.
        var stale = await _served.CallAsync("tap", new() { ["target"] = "n9999" });
        Assert.True(stale.IsError);
        Assert.StartsWith(
            "tap n9999 failed: LOCATOR_NOT_FOUND: node n9999 is not on the current screen",
            stale.Text,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("tapped", stale.Text, StringComparison.Ordinal);

        // A point tool reads its point against the latest screenshot, and has none before the first.
        var blind = await _served.CallAsync("tap_at", new() { ["x"] = 5, ["y"] = 5 });
        Assert.Contains(
            "No screenshot has been taken in this step: tap_at coordinates are pixels of the latest screenshot",
            blind.Text,
            StringComparison.Ordinal
        );

        var before = await _served.CallAsync("screenshot");
        Assert.False(before.IsError, before.Text);
        Assert.Equal(1, before.Images);
        Assert.Matches(
            new Regex(
                @"^Screenshot attached: \d+ by \d+ pixels \([\d.]+ per CSS pixel\)\.$",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            before.Text
        );
        var pointed = await _served.CallAsync("tap_at", new() { ["x"] = 5, ["y"] = 5 });
        Assert.False(pointed.IsError, pointed.Text);
        Assert.Contains("Tapped the point", pointed.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("No screenshot has been taken", pointed.Text, StringComparison.Ordinal);

        var filled = await _served.CallAsync(
            "type_secret",
            new() { ["target"] = ServedCli.RefOf(after.Text, "textbox \"Password\""), ["name"] = "adminPassword" }
        );
        Assert.False(filled.IsError, filled.Text);
        Assert.Contains("Filled secret \"adminPassword\" into #", filled.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Served.AdminPassword, filled.Text, StringComparison.Ordinal);

        var afterFill = await _served.CallAsync("screenshot");
        Assert.False(afterFill.IsError, afterFill.Text);
        Assert.Equal(1, afterFill.Images);
        Assert.DoesNotContain(Served.AdminPassword, afterFill.Text, StringComparison.Ordinal);

        // With a path, the masked capture app.screenshot keeps is saved there, relative to the project root, beside the attached image.
        var saved = await _served.CallAsync("screenshot", new() { ["path"] = "shots/after-fill.png" });
        Assert.False(saved.IsError, saved.Text);
        Assert.Equal(1, saved.Images);
        var file = Regex
            .Match(saved.Text, @"^Saved to (.+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5))
            .Groups[1]
            .Value;
        Assert.Equal(Path.Combine(Paths.OnDiskPath(_served.Project.Directory), "shots", "after-fill.png"), file);
        Assert.Equal("PNG", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(file), 1, 3));
        var notPng = await _served.CallAsync("screenshot", new() { ["path"] = "shots/after-fill.jpg" });
        Assert.True(notPng.IsError);
        Assert.Contains("a .png file", notPng.Text, StringComparison.Ordinal);
        foreach (var outside in new[] { "../outside.png", "/tmp/outside.png", ".e2e/shot.png" })
        {
            var refused = await _served.CallAsync("screenshot", new() { ["path"] = outside });
            Assert.True(refused.IsError, outside);
            Assert.Contains("POLICY_DENIED", refused.Text, StringComparison.Ordinal);
        }

        Assert.False(File.Exists(Path.Combine(_served.Project.Directory, "..", "outside.png")));
        // On Windows, `.e2e` also has an 8.3 short name such as `E2E~1`, which starts with no dot.
        // `%~sI` is the whole short path; its last segment is the short name.
        var e2eShort = OperatingSystem.IsWindows() ? ShortName(Path.Combine(_served.Project.Directory, ".e2e")) : "";
        if (!string.IsNullOrEmpty(e2eShort) && !e2eShort.StartsWith('.'))
        {
            var refused = await _served.CallAsync("screenshot", new() { ["path"] = $"{e2eShort}/shot.png" });
            Assert.True(refused.IsError, refused.Text);
            Assert.Contains("POLICY_DENIED", refused.Text, StringComparison.Ordinal);
            Assert.Contains("hidden", refused.Text, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(_served.Project.Directory, ".e2e", "shot.png")));
        }

        foreach (
            var url in new[]
            {
                "javascript:alert(1)",
                "file:///etc/passwd",
                "view-source:file:///etc/passwd",
                "VIEW-SOURCE:http://example.test/",
                "about:srcdoc",
            }
        )
        {
            var denied = await _served.CallAsync("navigate", new() { ["url"] = url });
            Assert.True(denied.IsError, url);
            Assert.Equal(
                $"navigate {url} failed: POLICY_DENIED: forbidden URL scheme: {url[..(url.IndexOf(':', StringComparison.Ordinal) + 1)].ToLowerInvariant()}",
                denied.Text.Split('\n')[0]
            );
            Assert.DoesNotContain("navigated", denied.Text, StringComparison.Ordinal);
        }

        // A second session opens beside the first on its own browser: while both are open a call names its session.
        var second = await _served.InvokeAsync("open_session");
        Assert.False(second.IsError, second.Text);
        var secondId = Regex
            .Match(second.Text, @"^Session (\S+) open", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Groups[1]
            .Value;
        Assert.NotEqual(sessionId, secondId);
        Assert.Contains(
            $"Pass session \"{secondId}\" to tools, call, and close_session.",
            second.Text,
            StringComparison.Ordinal
        );
        var unnamed = await _served.CallAsync("observe");
        Assert.True(unnamed.IsError);
        Assert.StartsWith(
            $"SESSION_REQUIRED: 2 sessions are open; pass session to name one: {sessionId} on \"web\", {secondId} on \"web\"",
            unnamed.Text,
            StringComparison.Ordinal
        );
        var secondScreen = await _served.InvokeAsync("call", new() { ["tool"] = "observe", ["session"] = secondId });
        Assert.Contains("status \"Counter\" text=\"0\"", secondScreen.Text, StringComparison.Ordinal);
        var firstScreen = await _served.InvokeAsync("call", new() { ["tool"] = "observe", ["session"] = sessionId });
        Assert.Contains("status \"Counter\" text=\"1\"", firstScreen.Text, StringComparison.Ordinal);
        var unnamedClose = await _served.InvokeAsync("close_session");
        Assert.Contains("SESSION_REQUIRED", unnamedClose.Text, StringComparison.Ordinal);
        var closedSecond = await _served.InvokeAsync("close_session", new() { ["session"] = secondId });
        Assert.False(closedSecond.IsError, closedSecond.Text);
        var endedCall = await _served.InvokeAsync("call", new() { ["tool"] = "observe", ["session"] = secondId });
        Assert.True(endedCall.IsError);
        Assert.Contains(
            $"NO_SESSION: session \"{secondId}\" ended: closed by the agent; call open_session for a new one",
            endedCall.Text,
            StringComparison.Ordinal
        );

        var closed = await _served.InvokeAsync("close_session", new() { ["session"] = sessionId });
        Assert.False(closed.IsError, closed.Text);
        Assert.Matches(
            new Regex(
                @"^Session \S+ closed \(closed by the agent\); \d+ tool calls ran\.",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            closed.Text
        );
        Assert.DoesNotContain("Cleanup:", closed.Text, StringComparison.Ordinal);

        var gone = await _served.CallAsync("observe");
        Assert.True(gone.IsError);
        Assert.Contains("the previous session ended: closed by the agent", gone.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_the_app_between_start_recording_and_stop_recording_and_saves_a_recording_still_running_at_close()
    {
        var opened = await _served.InvokeAsync("open_session");
        Assert.False(opened.IsError, opened.Text);
        var sessionId = Regex
            .Match(opened.Text, @"^Session (\S+) open", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Groups[1]
            .Value;

        var started = await _served.CallAsync("start_recording", new() { ["name"] = "counter" });
        Assert.False(started.IsError, started.Text);
        var observed = await _served.CallAsync("observe");
        await _served.CallAsync("tap", new() { ["target"] = ServedCli.RefOf(observed.Text, "button \"Increment\"") });
        var stopped = await _served.CallAsync("stop_recording");
        Assert.False(stopped.IsError, stopped.Text);
        Assert.Matches(
            new Regex(
                @"^Recording 1 ""counter"" stopped after \d+\.\d s\.\n- \S+\.webm$",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            stopped.Text
        );

        // The server's working directory may be the real path of a symlinked temp directory (macOS /var), so the path is read from the answer.
        var file = stopped.Text[(stopped.Text.LastIndexOf("- ", StringComparison.Ordinal) + 2)..];
        var recordings = Path.GetDirectoryName(file)!;
        Assert.Equal(
            Path.Combine(".e2e", "videos", sessionId, "1-counter.webm"),
            Path.GetRelativePath(Path.GetFullPath(Path.Combine(recordings, "..", "..", "..")), file)
        );
        Assert.True(new FileInfo(file).Length > 0);

        await _served.CallAsync("start_recording");
        var closed = await _served.InvokeAsync("close_session");
        Assert.False(closed.IsError, closed.Text);
        Assert.Matches(
            new Regex(@"\nRecording 2 stopped after \d+\.\d s\.\n- \S+$", RegexOptions.None, TimeSpan.FromSeconds(5)),
            closed.Text
        );
        Assert.EndsWith("- " + Path.Combine(recordings, "2.webm"), closed.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Cleanup:", closed.Text, StringComparison.Ordinal);
        Assert.Equal(
            ["1-counter.webm", "2.webm"],
            Directory
                .GetFiles(recordings)
                .Select(path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal)
                .ToArray()
        );
    }

    [Fact]
    public async Task Opens_a_second_session_after_the_first_closed_on_an_explicit_config_path_and_names_an_unknown_target()
    {
        var unknown = await _served.InvokeAsync("open_session", new() { ["target"] = "nope" });
        Assert.True(unknown.IsError);
        Assert.Contains("UNKNOWN_TARGET", unknown.Text, StringComparison.Ordinal);

        var absent = await _served.InvokeAsync("open_session", new() { ["config"] = "missing.config.json" });
        Assert.True(absent.IsError);
        Assert.Contains("CONFIG_NOT_FOUND", absent.Text, StringComparison.Ordinal);
        // The server's working directory may be the real path of a symlinked temp directory (macOS /var), so match its last segment.
        Assert.Matches(
            "missing\\.config\\.json resolved against the working directory .*"
                + Regex.Escape(Path.GetFileName(_served.Project.Directory))
                + "\\)",
            absent.Text
        );

        var reopened = await _served.InvokeAsync(
            "open_session",
            new() { ["target"] = "web", ["config"] = "e2e.config.json" }
        );
        Assert.False(reopened.IsError, reopened.Text);
        Assert.Matches(@"\n\nScreen: revision b\d+, path /, \d+ nodes, not listed\..*\z", reopened.Text);
        var closed = await _served.InvokeAsync("close_session");
        Assert.False(closed.IsError, closed.Text);
    }

    [Fact]
    public async Task Opens_on_a_path_of_the_app_and_writes_that_opening_as_the_first_test_line()
    {
        var both = await _served.InvokeAsync(
            "open_session",
            new() { ["path"] = "/echo", ["test"] = "Shop.Tests.Method" }
        );
        Assert.True(both.IsError);
        Assert.Contains(
            "INVALID_ARGUMENT: open_session: test leaves the session on the screen where the test stopped",
            both.Text,
            StringComparison.Ordinal
        );

        var opened = await _served.InvokeAsync("open_session", new() { ["path"] = "/echo" });
        Assert.False(opened.IsError, opened.Text);
        Assert.Matches(@"\n\nScreen: revision b\d+, path /echo, \d+ nodes, not listed\..*\z", opened.Text);
        Assert.Contains("textbox \"Token\"", (await _served.CallAsync("observe")).Text, StringComparison.Ordinal);
        var drafted = await _served.CallAsync("test_lines");
        Assert.Equal(
            ["await Screen.NavigateAsync(\"/echo\");"],
            drafted.Text.Split('\n').Where(line => line.StartsWith("await ", StringComparison.Ordinal))
        );
        var closed = await _served.InvokeAsync("close_session");
        Assert.False(closed.IsError, closed.Text);
    }

    [Fact]
    public async Task Shows_a_configured_secret_typed_into_a_plain_textbox_by_name_in_locate_and_observe_never_the_plaintext()
    {
        var opened = await _served.InvokeAsync("open_session");
        Assert.False(opened.IsError, opened.Text);
        Assert.Contains("Secrets: \"adminPassword\", \"apiKey\"", opened.Text, StringComparison.Ordinal);

        // The value goes in as text, not through type_secret: every output still shows a configured value by its name.
        var observed = await _served.CallAsync("observe");
        var filled = await _served.CallAsync(
            "type",
            new() { ["target"] = ServedCli.RefOf(observed.Text, "textbox \"Focus target\""), ["text"] = Served.ApiKey }
        );
        Assert.False(filled.IsError, filled.Text);

        var located = await _served.CallAsync("locate", new() { ["label"] = "Focus target" });
        Assert.False(located.IsError, located.Text);
        Assert.Contains("1 node matches", located.Text, StringComparison.Ordinal);
        Assert.True(
            located.Text.Contains("- textbox \"Focus target\" value \"<secret:apiKey>\"", StringComparison.Ordinal),
            located.Text
        );
        var after = await _served.CallAsync("observe");
        Assert.Matches(
            new Regex(
                @"#\S+ textbox ""Focus target"" value=""<secret:apiKey>""",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            after.Text
        );
        foreach (var output in new[] { filled, located, after })
        {
            Assert.DoesNotContain(Served.ApiKey, output.Text, StringComparison.Ordinal);
        }

        var closed = await _served.InvokeAsync("close_session");
        Assert.False(closed.IsError, closed.Text);
    }

    [Fact]
    public async Task Partial_Opens_sessions_headed_with_headed()
    {
        // A headed browser needs a display; the host tests cover the headed flag where there is none.
        if (OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            return;
        }

        await using var other = await ServedCli.StartAsync(_served.Project.Directory, "--headed");
        var opened = await other.InvokeAsync("open_session");
        Assert.Contains("), headed;", opened.Text, StringComparison.Ordinal);
        await other.InvokeAsync("close_session");
    }

    [Fact]
    public async Task Partial_Hands_the_app_of_a_session_opened_with_no_config_to_the_configs_own_checks_whatever_its_keys()
    {
        using var bare = new FixtureProject(new Dictionary<string, string>());
        await using var other = await ServedCli.StartAsync(bare.Directory);
        var mobile = new Dictionary<string, object?>
        {
            ["package"] = "@e2e-dev/mobile",
            ["options"] = new Dictionary<string, object?> { ["platform"] = "ios" },
        };

        var dashed = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = mobile,
                ["app"] = new Dictionary<string, object?>
                {
                    ["bundleId"] = "com.example.greeter",
                    ["launchArguments"] = new Dictionary<string, object?> { ["-profile"] = "a" },
                },
            }
        );
        Assert.True(dashed.IsError);
        Assert.Contains("app.launchArguments argument name \"-profile\" starts with a dash", dashed.Text);

        // The schema names no key but the three it describes: a typo and a bad value are the config's to refuse.
        var typo = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = mobile,
                ["app"] = new Dictionary<string, object?>
                {
                    ["bundleId"] = "com.example.greeter",
                    ["launchArgument"] = new[] { "-e2e" },
                },
            }
        );
        Assert.True(typo.IsError);
        Assert.Contains("INVALID_CONFIG", typo.Text);
        Assert.Contains("unknown key \"launchArgument\"", typo.Text);
        Assert.Contains("launchArguments", typo.Text);

        var denied = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = mobile,
                ["app"] = new Dictionary<string, object?>
                {
                    ["bundleId"] = "com.example.greeter",
                    ["permissions"] = new Dictionary<string, object?> { ["camera"] = "yes" },
                },
            }
        );
        Assert.True(denied.IsError);
        Assert.Contains("app.permissions.camera must be grant, deny, or reset", denied.Text);

        var list = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = "@e2e-dev/web",
                ["app"] = new Dictionary<string, object?>
                {
                    ["url"] = _served.App.Url,
                    ["launchArguments"] = new[] { "-e2e", "YES" },
                },
            }
        );
        Assert.True(list.IsError);
        Assert.Contains("INVALID_CONFIG", list.Text);
        Assert.Contains("declares app.launchArguments, which describes an installed device app", list.Text);

        var named = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = "@e2e-dev/web",
                ["app"] = new Dictionary<string, object?>
                {
                    ["url"] = _served.App.Url,
                    ["launchArguments"] = new Dictionary<string, object?> { ["e2e"] = true, ["tags"] = new[] { "a" } },
                },
            }
        );
        Assert.True(named.IsError);
        Assert.Contains("INVALID_CONFIG", named.Text);
        Assert.Contains(
            "app.launchArguments is an object, and engine \"web\" takes only a list of strings",
            named.Text
        );

        var nested = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = "@e2e-dev/web",
                ["app"] = new Dictionary<string, object?>
                {
                    ["url"] = _served.App.Url,
                    ["launchArguments"] = new Dictionary<string, object?>
                    {
                        ["e2e"] = new Dictionary<string, object?> { ["on"] = true },
                    },
                },
            }
        );
        Assert.True(nested.IsError);
        Assert.Contains("INVALID_CONFIG", nested.Text);
        Assert.Contains("app.launchArguments", nested.Text);
    }

    [Fact]
    public async Task Partial_Reads_the_device_option_of_a_session_opened_with_no_config_as_a_factory_call_of_a_provider_the_port_ships()
    {
        using var bare = new FixtureProject(new Dictionary<string, string>());
        await using var other = await ServedCli.StartAsync(bare.Directory);

        static Dictionary<string, object?> Engine(string platform, object? device) =>
            new()
            {
                ["package"] = platform == "web" ? "@e2e-dev/web" : "@e2e-dev/mobile",
                ["options"] = new Dictionary<string, object?> { ["platform"] = platform, ["device"] = device },
            };

        static Dictionary<string, object?> Call(string package, Dictionary<string, object?>? options = null) =>
            new() { ["package"] = package, ["options"] = options };

        var app = new Dictionary<string, object?> { ["bundleId"] = "com.example.greeter" };

        var unknown = await other.InvokeAsync(
            "open_session",
            new() { ["engine"] = Engine("ios", Call("@e2e-dev/nowhere")), ["app"] = app }
        );
        Assert.True(unknown.IsError);
        Assert.Contains("is not one of the port's device providers: @e2e-dev/limrun, @e2e-dev/devflow", unknown.Text);

        var options = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = Engine(
                    "ios",
                    Call("@e2e-dev/limrun", new Dictionary<string, object?> { ["apiKey"] = "x" })
                ),
                ["app"] = app,
            }
        );
        Assert.True(options.IsError);
        Assert.Contains("limrun options are not valid", options.Text);

        var web = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = Engine("web", Call("@e2e-dev/limrun")),
                ["app"] = new Dictionary<string, object?> { ["url"] = _served.App.Url },
            }
        );
        Assert.True(web.IsError);
        Assert.Contains("only a mobile engine (ios or android) takes", web.Text);
    }

    [Fact]
    public async Task Reads_the_browser_option_of_a_session_opened_with_no_config_as_a_factory_call_of_a_provider_the_port_ships()
    {
        using var bare = new FixtureProject(new Dictionary<string, string>());
        await using var other = await ServedCli.StartAsync(bare.Directory);

        static Dictionary<string, object?> Engine(string package, string? platform, object? browser)
        {
            var options = new Dictionary<string, object?> { ["browser"] = browser };
            if (platform is not null)
            {
                options["platform"] = platform;
            }

            return new() { ["package"] = package, ["options"] = options };
        }

        static Dictionary<string, object?> Call(string package, Dictionary<string, object?>? options = null) =>
            new() { ["package"] = package, ["options"] = options };

        var app = new Dictionary<string, object?> { ["url"] = _served.App.Url };

        var unknown = await other.InvokeAsync(
            "open_session",
            new() { ["engine"] = Engine("@e2e-dev/web", null, Call("@e2e-dev/nowhere")), ["app"] = app }
        );
        Assert.True(unknown.IsError);
        Assert.Contains(
            "is not one of the port's browser providers: @e2e-dev/kernel, @e2e-dev/testmu, @e2e-dev/testmu/web, @e2e-dev/revyl/web",
            unknown.Text
        );

        var options = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = Engine(
                    "@e2e-dev/web",
                    null,
                    Call("@e2e-dev/kernel", new Dictionary<string, object?> { ["scope"] = "nowhere" })
                ),
                ["app"] = app,
            }
        );
        Assert.True(options.IsError);
        Assert.Contains("kernel scope options are not valid", options.Text);

        var mobile = await other.InvokeAsync(
            "open_session",
            new()
            {
                ["engine"] = Engine("@e2e-dev/mobile", "ios", Call("@e2e-dev/kernel")),
                ["app"] = new Dictionary<string, object?> { ["bundleId"] = "com.example.greeter" },
            }
        );
        Assert.True(mobile.IsError);
        Assert.Contains("only a web engine takes", mobile.Text);
    }

    [Fact]
    public async Task Kept_stdout_for_the_protocol_the_servers_diagnostics_landed_on_stderr()
    {
        await _served.InvokeAsync("tools");
        Assert.Contains("e2e mcp: [info] e2e mcp", _served.Cli.Stderr, StringComparison.Ordinal);
    }

    /// <summary>One <c>e2e mcp</c> process, its project, and the fixture app, shared by the tests, as upstream's <c>beforeAll</c> starts them.</summary>
    public sealed class Served : IAsyncLifetime
    {
        internal const string AdminPassword = "admin-pass-4711";

        internal const string ApiKey = "sk-live-SUPERSECRET-0000";

        internal FixtureApp App { get; private set; } = null!;

        internal FixtureProject Project { get; private set; } = null!;

        internal ServedCli Cli { get; private set; } = null!;

        /// <summary>A fixed tool's result.</summary>
        internal Task<ToolText> InvokeAsync(string name, Dictionary<string, object?>? args = null) =>
            Cli.InvokeAsync(name, args);

        /// <summary>A catalog tool through the server's <c>call</c> tool.</summary>
        internal Task<ToolText> CallAsync(string tool, Dictionary<string, object?>? args = null) =>
            Cli.CallAsync(tool, args);

        public async Task InitializeAsync()
        {
            App = FixtureApp.Start();
            Project = new FixtureProject(
                new Dictionary<string, string>
                {
                    ["e2e.config.json"] = FixtureProject.Config(
                        App.Url,
                        $"\"adminPassword\": \"{AdminPassword}\", \"apiKey\": \"{ApiKey}\""
                    ),
                }
            );
            Cli = await ServedCli.StartAsync(Project.Directory);
        }

        public async Task DisposeAsync()
        {
            await Cli.DisposeAsync();
            Project.Dispose();
            App.Dispose();
        }
    }

    // The 8.3 short name of an entry, as `cmd` prints it; empty where there is none.
    private static string ShortName(string entry)
    {
        using var process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("cmd.exe")
            {
                ArgumentList =
                {
                    "/d",
                    "/c",
                    "for",
                    "%I",
                    "in",
                    "(" + Path.GetFileName(entry) + ")",
                    "do",
                    "@echo",
                    "%~sI",
                },
                WorkingDirectory = Path.GetDirectoryName(entry)!,
                RedirectStandardOutput = true,
            }
        );
        var output = process?.StandardOutput.ReadToEnd().Trim();
        process?.WaitForExit();
        return string.IsNullOrEmpty(output) ? "" : Path.GetFileName(output);
    }
}
