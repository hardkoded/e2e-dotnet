// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.McpTestLines;

/// <summary>
/// Test lines end to end: the built <c>e2e mcp</c> server on a fixture page, driven by a real MCP client. Every action
/// answers with the line that repeats it, a password by its credential and never its value, a button repeated per row scoped under
/// its row (the web engine names a list item from its content, so the row is found by that name), twins in plain divs by their order, a shadow root's twin by its place among the matches, an icon button by its test
/// id, and a bare tap at a point as <c>Screen.TapAtAsync</c>; <c>test_lines</c> returns them in order. Pasted into a test class, that draft passes a run.
/// </summary>
public sealed class E2EMcpTestLinesTests : IAsyncLifetime
{
    private const string Username = "ada@example.test";

    private const string Password = "lines-Pa55-9Kq";

    private FixtureApp _app = null!;
    private FixtureProject _project = null!;
    private ServedCli _cli = null!;

    public async Task InitializeAsync()
    {
        _app = FixtureApp.Start();
        _project = new FixtureProject(
            new Dictionary<string, string>
            {
                ["fixtures/report.txt"] = "A test attachment",
                ["e2e.config.json"] = FixtureProject.Config(
                    _app.Url,
                    credentials: $"\"admin\": {{ \"username\": \"{Username}\", \"password\": \"{Password}\" }}"
                ),
            }
        );
        _cli = await ServedCli.StartAsync(_project.Directory);
    }

    public async Task DisposeAsync()
    {
        await _cli.DisposeAsync();
        _project.Dispose();
        _app.Dispose();
    }

    [Fact]
    public async Task Answers_each_action_with_its_test_line_and_the_drafted_lines_pass_a_run()
    {
        var opened = await _cli.InvokeAsync("open_session");
        Assert.False(opened.IsError, opened.Text);
        Assert.Contains(
            $"Credentials: \"admin\" (username \"{Username}\", password secret \"admin.password\"). Type the username with type; fill the password with type_secret and its password secret's name.",
            opened.Text,
            StringComparison.Ordinal
        );
        Assert.Contains("type_secret", ServedCli.CatalogNames(opened.Text));
        Assert.DoesNotContain(Password, opened.Text, StringComparison.Ordinal);

        var navigated = await _cli.CallAsync("navigate", new() { ["url"] = _app.Url + "/test-lines" });
        Assert.Equal(
            ["Navigated to " + _app.Url + "/test-lines.", "Test line: await Screen.NavigateAsync(\"/test-lines\");"],
            navigated.Text.Split('\n').Take(2)
        );
        var screen = (await _cli.CallAsync("observe")).Text;
        var afterOfferB = screen[screen.IndexOf("Offer B", StringComparison.Ordinal)..];
        var afterRowTwo = screen[screen.IndexOf("Row two", StringComparison.Ordinal)..];

        (string Tool, Dictionary<string, object?> Args, string Line)[] steps =
        [
            (
                "type",
                new() { ["target"] = ServedCli.RefOf(screen, "textbox \"Username\""), ["text"] = Username },
                "await Screen.GetByRole(\"textbox\", \"Username\").FillAsync(Credentials.User(\"admin\").Username);"
            ),
            (
                "type_secret",
                new() { ["target"] = ServedCli.RefOf(screen, "textbox \"Password\""), ["name"] = "admin.password" },
                "await Screen.GetByRole(\"textbox\", \"Password\").FillAsync(Credentials.User(\"admin\").Password);"
            ),
            (
                "type",
                new()
                {
                    ["target"] = ServedCli.RefOf(screen, "textbox \"Note\""),
                    ["text"] = "X",
                    ["replace"] = false,
                },
                "await Screen.GetByRole(\"textbox\", \"Note\").TapAsync(); await Screen.Keyboard.TypeAsync(\"X\");"
            ),
            (
                "select",
                new() { ["target"] = ServedCli.RefOf(screen, "combobox \"Plan\""), ["value"] = "Pro" },
                "await Screen.GetByRole(\"combobox\", \"Plan\").SelectOptionAsync(\"Pro\");"
            ),
            (
                "check",
                new() { ["target"] = ServedCli.RefOf(screen, "checkbox \"Accept terms\"") },
                "await Screen.GetByRole(\"checkbox\", \"Accept terms\").CheckAsync();"
            ),
            // Tapped twice more at its point with tap_at, a bare point on the web, which prints Screen.TapAtAsync: off, then on.
            ("tap_at", new() { ["name"] = "Accept terms" }, ""),
            ("tap_at", new() { ["name"] = "Accept terms" }, ""),
            (
                "tap",
                new() { ["target"] = ServedCli.RefOf(afterOfferB, "button \"Reserve\"") },
                "await Screen.GetByRole(\"listitem\").Filter(\"Offer B\").GetByRole(\"button\", \"Reserve\").TapAsync();"
            ),
            (
                "tap",
                new() { ["target"] = ServedCli.RefOf(screen, "button \"Keep\"") },
                "await Screen.GetByRole(\"button\", \"Keep\").Nth(1).TapAsync(); // 2 of 2 matches, by position; a unique name or test id holds up better"
            ),
            (
                "tap",
                new() { ["target"] = ServedCli.RefOf(afterRowTwo, "button \"Pick\"") },
                "await Screen.GetByRole(\"button\", \"Pick\").Nth(1).TapAsync(); // 2 of 2 matches, by position; a unique name or test id holds up better"
            ),
            (
                "tap",
                new() { ["target"] = ServedCli.RefOf(screen, "testid=\"star\"") },
                "await Screen.GetByTestId(\"star\").TapAsync();"
            ),
            (
                "tap",
                new() { ["target"] = ServedCli.RefOf(screen, "button \"Sign in\"") },
                "await Screen.GetByRole(\"button\", \"Sign in\").TapAsync();"
            ),
        ];
        var lines = new List<string> { "await App.OpenAsync();", "await Screen.NavigateAsync(\"/test-lines\");" };
        foreach (var (tool, args, line) in steps)
        {
            if (tool == "tap_at")
            {
                lines.AddRange(await TapAtPointAsync((string)args["name"]!));
                continue;
            }

            var result = await _cli.CallAsync(tool, args);
            Assert.False(result.IsError, result.Text);
            Assert.Equal("Test line: " + line, result.Text.Split('\n')[1]);
            Assert.DoesNotContain(Password, result.Text, StringComparison.Ordinal);
            lines.Add(line);
        }

        Assert.Contains(
            "status \"Summary\" text=\"user=ada@example.test password=set note=abcX plan=Pro terms=true offer=B kept=shadow picked=2 starred=true\"",
            (await _cli.CallAsync("observe")).Text,
            StringComparison.Ordinal
        );

        var drafted = await _cli.CallAsync("test_lines");
        Assert.False(drafted.IsError, drafted.Text);
        Assert.DoesNotContain(Password, drafted.Text, StringComparison.Ordinal);
        Assert.Contains("Split these lines into tests, one behavior each", drafted.Text, StringComparison.Ordinal);
        string[] body =
        [
            .. drafted
                .Text.Split('\n')
                .Where(line =>
                    line.StartsWith("await ", StringComparison.Ordinal)
                    || line.StartsWith("// ", StringComparison.Ordinal)
                ),
        ];
        Assert.Equal(lines, body);
        await _cli.InvokeAsync("close_session");

        // The real proof: the draft, pasted as is, replays the flow in a run.
        var run = await DraftedTestRun.RunAsync(
            _project.Directory,
            body,
            "await Expect.That(Screen.GetByRole(\"status\", \"Summary\")).ToHaveTextAsync(\"user=ada@example.test password=set note=abcX plan=Pro terms=true offer=B kept=shadow picked=2 starred=true\");"
        );
        Assert.True(run.Code == 0, run.Output);
    }

    [Fact]
    public async Task Attaches_a_project_file_in_a_named_iframe_without_drafting_a_future_upload()
    {
        await _cli.InvokeAsync("open_session");
        try
        {
            await _cli.CallAsync("navigate", new() { ["url"] = _app.Url + "/frame-upload" });
            var target = ServedCli.RefOf((await _cli.CallAsync("observe")).Text, "button \"Attach\"");
            var uploaded = await _cli.CallAsync(
                "upload",
                new() { ["target"] = target, ["files"] = new[] { "fixtures/report.txt" } }
            );
            Assert.False(uploaded.IsError, uploaded.Text);
            Assert.Contains("status \"report.txt\"", (await _cli.CallAsync("observe")).Text, StringComparison.Ordinal);
            Assert.Contains(
                "No test line: replay cannot verify the destination of an upload inside a frame",
                uploaded.Text,
                StringComparison.Ordinal
            );
            var draft = (await _cli.CallAsync("test_lines")).Text;
            Assert.Contains("// upload: no test line", draft, StringComparison.Ordinal);
            Assert.DoesNotContain("SetInputFilesAsync", draft, StringComparison.Ordinal);
            Assert.DoesNotContain("report.txt", draft, StringComparison.Ordinal);
        }
        finally
        {
            await _cli.InvokeAsync("close_session");
        }
    }

    [Fact]
    public async Task Fills_an_iframe_login_without_drafting_credentials_for_a_future_document()
    {
        await _cli.InvokeAsync("open_session");
        try
        {
            await _cli.CallAsync("navigate", new() { ["url"] = _app.Url + "/frame-login" });
            var user = ServedCli.RefOf((await _cli.CallAsync("observe")).Text, "textbox \"Username\"");
            var typed = await _cli.CallAsync("type", new() { ["target"] = user, ["text"] = Username });
            Assert.False(typed.IsError, typed.Text);
            Assert.Contains("Username entered", (await _cli.CallAsync("observe")).Text, StringComparison.Ordinal);
            Assert.Contains(
                "No test line: replay cannot verify the destination of a credential username inside a frame",
                typed.Text,
                StringComparison.Ordinal
            );
            var target = ServedCli.RefOf((await _cli.CallAsync("observe")).Text, "textbox \"Password\"");
            var filled = await _cli.CallAsync(
                "type_secret",
                new() { ["target"] = target, ["name"] = "admin.password" }
            );
            Assert.False(filled.IsError, filled.Text);
            Assert.Contains("Password entered", (await _cli.CallAsync("observe")).Text, StringComparison.Ordinal);
            Assert.Contains(
                "No test line: replay cannot verify the destination of a secret inside a frame",
                filled.Text,
                StringComparison.Ordinal
            );
            var draft = (await _cli.CallAsync("test_lines")).Text;
            Assert.Contains("// type: no test line", draft, StringComparison.Ordinal);
            Assert.Contains("// type_secret: no test line", draft, StringComparison.Ordinal);
            Assert.DoesNotContain("Credentials.User", draft, StringComparison.Ordinal);
            Assert.DoesNotContain(Username, draft, StringComparison.Ordinal);
            Assert.DoesNotContain(Password, draft, StringComparison.Ordinal);
        }
        finally
        {
            await _cli.InvokeAsync("close_session");
        }
    }

    /// <summary>
    /// Partial: upstream replays the printed line through <c>run_code</c>, which the port has no tool for, so the recorded frame
    /// selectors and the locator are replayed on a session of this process with the same calls the line makes.
    /// </summary>
    [Fact]
    public async Task Partial_Replays_the_recorded_tap_through_two_same_origin_frames()
    {
        await _cli.InvokeAsync("open_session");
        string? line;
        try
        {
            await _cli.CallAsync("navigate", new() { ["url"] = _app.Url + "/frame-nested" });
            Assert.Contains(
                "0 nodes match",
                (await _cli.CallAsync("locate", new() { ["role"] = "button", ["name"] = "Frame button" })).Text,
                StringComparison.Ordinal
            );
            var target = ServedCli.RefOf((await _cli.CallAsync("observe")).Text, "button \"Frame button\"");
            var tapped = await _cli.CallAsync("tap", new() { ["target"] = target });
            Assert.Contains("Frame clicked", tapped.Text, StringComparison.Ordinal);
            var draft = (await _cli.CallAsync("test_lines")).Text;
            line = draft
                .Split('\n')
                .FirstOrDefault(entry =>
                    entry.StartsWith(
                        "await ((WindowScreen)Screen).Members<WebScreenMembers>().FrameLocator(",
                        StringComparison.Ordinal
                    )
                );
            Assert.True(line is not null, draft + "\n" + tapped.Text);
            Assert.Matches(
                new Regex(
                    @"^await \(\(WindowScreen\)Screen\)\.Members<WebScreenMembers>\(\)\.FrameLocator\(.+checkout.+\)\.FrameLocator\(.+nth-child.+\)\.GetByRole\(""button"", ""Frame button""\)\.TapAsync\(\); // frame selected by position\z",
                    RegexOptions.None,
                    TimeSpan.FromSeconds(5)
                ),
                line
            );
            Assert.Contains("Test line: " + line, tapped.Text, StringComparison.Ordinal);
        }
        finally
        {
            await _cli.InvokeAsync("close_session");
        }

        var selectors = Regex
            .Matches(line, @"FrameLocator\(""((?:[^""\\]|\\.)*)""\)", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Select(match => System.Text.Json.JsonSerializer.Deserialize<string>("\"" + match.Groups[1].Value + "\"")!)
            .ToArray();
        Assert.Equal(2, selectors.Length);
        var replay = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                    new WebEngineAdapter(new WebEngineOptions { Headless = true })
                ),
                TestTitle = "test lines frame replay",
                CacheEnabled = false,
                CacheMode = CacheMode.Off,
            }
        );
        try
        {
            await replay.Screen.NavigateAsync(_app.Url + "/frame-nested");
            var frames = ((WindowScreen)replay.Screen)
                .Members<WebScreenMembers>()
                .FrameLocator(selectors[0])
                .FrameLocator(selectors[1]);
            await frames.GetByRole("button", "Frame button").TapAsync();
            await Expect.That(frames.GetByRole("button", "Frame clicked")).ToBeVisibleAsync();
        }
        finally
        {
            replay.Complete();
            await replay.DisposeAsync();
        }
    }

    /// <summary>
    /// Taps a checkbox at its point in the screenshot with <c>tap_at</c>, as the bare point it is on the web, and returns the lines
    /// that printed: a probe at the screenshot's corner first, whose landing point gives the image's scale. Upstream reads the box
    /// through <c>run_code</c>, which the port has no tool for, so a session of this process reads it instead, on the same page and
    /// the web engine's default viewport the MCP session's engine uses.
    /// </summary>
    private async Task<string[]> TapAtPointAsync(string name)
    {
        var direct = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                    new WebEngineAdapter(new WebEngineOptions { Headless = true })
                ),
                TestTitle = "test lines point tap",
                CacheEnabled = false,
                CacheMode = CacheMode.Off,
            }
        );
        BoundingBox box;
        try
        {
            await direct.Screen.NavigateAsync(_app.Url + "/test-lines");
            box = await direct.Screen.GetByRole("checkbox", name).BoundingBoxAsync()
                ?? throw new InvalidOperationException("the checkbox has no box");
        }
        finally
        {
            direct.Complete();
            await direct.DisposeAsync();
        }

        var shot = await _cli.CallAsync("screenshot", new() { ["path"] = "point-shot.png" });
        Assert.False(shot.IsError, shot.Text);
        var png = await File.ReadAllBytesAsync(Path.Combine(_project.Directory, "point-shot.png"));
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        var probe = await _cli.CallAsync("tap_at", new() { ["x"] = width - 1, ["y"] = height - 1 });
        var landed = LandedPoint(probe.Text);
        var scale = (width - 1) / landed;
        var tapped = await _cli.CallAsync(
            "tap_at",
            new() { ["x"] = (box.X + box.Width / 2) * scale, ["y"] = (box.Y + box.Height / 2) * scale }
        );
        return new[] { probe, tapped }
            .Select(result =>
            {
                Assert.False(result.IsError, result.Text);
                var line = result.Text.Split('\n')[1];
                Assert.Matches(
                    @"^Test line: await Screen\.TapAtAsync\(new Point\([\d.]+, [\d.]+\)\); // a bare point holds only while the layout does",
                    line
                );
                return line["Test line: ".Length..];
            })
            .ToArray();
    }

    private static double LandedPoint(string text)
    {
        var at = text.IndexOf("the point (", StringComparison.Ordinal);
        Assert.True(at >= 0, text);
        var comma = text.IndexOf(',', at);
        return double.Parse(text[(at + "the point (".Length)..comma], CultureInfo.InvariantCulture);
    }
}
