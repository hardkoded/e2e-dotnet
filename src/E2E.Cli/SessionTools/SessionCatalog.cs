// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Cli.SessionTools;

/// <summary>A catalog tool that refused or failed. The message is the whole text the agent reads, code first.</summary>
internal sealed class ToolFailedException(string message, string? code = null, Exception? cause = null)
    : Exception(message, cause)
{
    /// <summary>The runner code the action failed with, when it has one.</summary>
    public string? Code { get; } = code;

    /// <summary>The failure behind the tool outcome, when it carried one, for its category.</summary>
    public Exception? Cause { get; } = cause;
}

/// <summary>What a catalog tool needs of the live session it belongs to.</summary>
internal interface ISessionContext
{
    E2ESession Session { get; }

    /// <summary>Called once <c>type_secret</c> filled a secret, so the session's videos say they may show one (upstream's pixel taint, which the port has not).</summary>
    void SecretFilled() { }

    /// <summary>
    /// Keeps pixels a project tool saw as a screenshot of the session and returns its id (upstream's <c>attachScreenshot</c> of the session's
    /// context). A host that keeps none refuses with <c>POLICY_DENIED</c>.
    /// </summary>
    Task<string> AttachScreenshotAsync(ExecutorPixels pixels, string label, CancellationToken token) =>
        Task.FromException<string>(
            new AgentException("POLICY_DENIED", "this tool host cannot attach screenshots", blocked: true)
        );
}

/// <summary>
/// The catalog of a live session: every tool <c>call</c> can run. <c>observe</c> shows the whole screen, the
/// grammar is what the target's engine honors, <c>screenshot</c> masks secure fields and also saves a file when given a path, <c>type_secret</c> exists when the config
/// declares a credential or a secret, <c>locate</c> tries a semantic locator the way a test would, and <c>test_lines</c> returns the test line every action printed. The verbs run through the testing agent's own tool executor, so a coding agent
/// acts exactly as the model of an <c>act</c> does.
/// </summary>
internal sealed class SessionCatalog
{
    /// <summary>How many matching nodes <c>locate</c> describes.</summary>
    private const int MaxLocateNodes = 10;

    /// <summary>The time an engine that locates has to resolve one locator of a test line.</summary>
    private static readonly TimeSpan LineLocateBudget = TimeSpan.FromSeconds(2);

    private SessionCatalog(
        IReadOnlyList<KeyValuePair<string, CatalogTool>> entries,
        IReadOnlySet<string> readOnly,
        IReadOnlySet<string> project,
        SessionTestLines lines,
        ScreenPresenter screen
    )
    {
        Entries = entries;
        ReadOnly = readOnly;
        Project = project;
        Lines = lines;
        Screen = screen;
    }

    /// <summary>
    /// What the session has told the coding agent about the screen: <c>observe</c> sends the whole screen and sets it as the baseline, and every
    /// action answers with the changes since (upstream's session shares one <c>ScreenPresenter</c> the same way).
    /// </summary>
    public ScreenPresenter Screen { get; }

    /// <summary>Every tool <c>call</c> can run, in the order <c>tools</c> lists them.</summary>
    public IReadOnlyList<KeyValuePair<string, CatalogTool>> Entries { get; }

    /// <summary>The tools that change nothing on the app.</summary>
    public IReadOnlySet<string> ReadOnly { get; }

    /// <summary>The project's own tools among them (upstream's <c>project</c>).</summary>
    public IReadOnlySet<string> Project { get; }

    /// <summary>The test lines the session's actions printed.</summary>
    public SessionTestLines Lines { get; }

    /// <summary>The verbs the agent grammar names, whether or not the session's engine declares them: a missing one is not a typo.</summary>
    public static bool IsGrammarVerb(string name) => GrammarVerbs.Contains(name);

    /// <summary>The tool a name refers to, or null.</summary>
    public CatalogTool? Find(string name) => Entries.FirstOrDefault(pair => pair.Key == name).Value;

    /// <summary>
    /// Builds the catalog from what the session's engine declares and the secrets the config holds. <paramref name="appBase"/> is the
    /// target's app URL, which a navigation's test line is made relative to. <paramref name="projectRoot"/> is where a relative <c>screenshot</c> path
    /// resolves, and <paramref name="attemptDir"/> the attempt's artifact directory, where the engine writes a screenshot before <c>screenshot</c>
    /// copies it out. <paramref name="recorder"/> is the session's video recorder, which adds <c>start_recording</c> and <c>stop_recording</c>.
    /// <paramref name="testRan"/> is the full name of the test the session ran first, which the test lines continue. <paramref name="hasAgent"/> whether its agent has a model or executor, so the test lines advise <c>Agent.ActAsync</c>.
    /// <paramref name="actionKinds"/> is what the engine declared (<see cref="ITargetSession.Actions"/>): <c>long_press</c>, <c>right_click</c>,
    /// <c>hover</c>, and <c>drag</c> are tools only where their kind is named. <paramref name="pointerKinds"/> is what the engine takes at a bare point
    /// (<see cref="ITargetSession.PointerActions"/>), which the point tools (<c>tap_at</c> and the other <c>_at</c> tools) follow.
    /// <paramref name="canDismissKeyboard"/> is the handle's <c>Keyboard.Dismiss</c>: <c>dismiss_keyboard</c> is a tool only where it is true.
    /// </summary>
    public static SessionCatalog Create(
        ISessionContext context,
        EngineCapabilities capabilities,
        IReadOnlyCollection<string> secrets,
        string projectRoot,
        string attemptDir,
        Uri? appBase = null,
        IRecordingControls? recorder = null,
        string? testRan = null,
        TestLineFills? fills = null,
        IReadOnlyCollection<string>? actionKinds = null,
        IReadOnlyCollection<string>? pointerKinds = null,
        bool canDismissKeyboard = false,
        IReadOnlyDictionary<string, AgentTool>? projectTools = null,
        string? platform = null,
        Action<string>? warn = null,
        IReadOnlyList<ExecutorSecret>? secretHandles = null,
        bool hasAgent = false,
        SessionGateway gateway = SessionGateway.Mcp
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(projectRoot);
        ArgumentNullException.ThrowIfNull(attemptDir);
        var kinds = actionKinds ?? [];
        // The presenter also holds the latest screenshot the session showed its coding agent, which a point tool reads its coordinates against.
        var screen = Tools.SessionScreen();
        // The verbs the engine's declarations unlock (upstream's declaredVerbs): a tool whose verb they leave out is not in the catalog.
        var verbs = ActContext.VerbsOf(capabilities, kinds, pointerKinds ?? [], canDismissKeyboard);
        var lines = new SessionTestLines(
            new TestLineOptions
            {
                Newest = () => context.Session.Agent.Feed.Latest?.Tree.ToList(),
                Tab = () => context.Session.Agent.Feed.Latest?.Tabs?.Active,
                IsPrimary = token => IsPrimaryAsync(context.Session, token),
                Resolve = () => LineResolver(context.Session),
                Redact = context.Session.Redactor.Redact,
                // The point tools read their points off the screenshot the presenter last sent, scaled as the step scales them.
                PointOf = (x, y) =>
                    screen.LatestScreenshot is { Pixels: var shot, Viewport: { } viewport }
                        ? PointTap.ImagePointToViewport(new Point(x, y), shot, viewport)
                        : null,
                HitTest = (point, token) => context.Session.Agent.HitTestAsync(point, token),
                Verbs = verbs.ToHashSet(),
                AppBase = appBase,
                Fills = fills ?? new TestLineFills([], secrets),
                TestRan = testRan,
                HasAgent = hasAgent,
                Gateway = gateway,
            }
        );
        var tools = new List<KeyValuePair<string, CatalogTool>>();
        void Add(string name, CatalogTool tool) => tools.Add(new(name, lines.Wrap(name, tool)));

        Add("observe", Observe(context, screen));
        var holdable = capabilities.HasFlag(EngineCapabilities.TapModifiers)
            ? new (string Name, JsonNode Schema, bool Required)[] { ("modifiers", AgentTools.ModifiersSchema(), false) }
            : [];
        if (verbs.Contains(ExecutorVerb.Tap))
        {
            Add(
                "tap",
                Verb(
                    context,
                    screen,
                    "tap",
                    "tap",
                    "Tap or click one node: the gesture for a button, link, menu item, tab, checkbox, row, or field.",
                    Schema(Target, holdable)
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.DoubleTap))
        {
            Add(
                "double_tap",
                Verb(
                    context,
                    screen,
                    "double_tap",
                    "double_tap",
                    "Double-click one node. Use it only when a tap does nothing, such as a label that opens an editor on a double-click.",
                    Schema(Target, holdable)
                )
            );
        }

        if (kinds.Contains("longPress"))
        {
            Add(
                "long_press",
                Verb(
                    context,
                    screen,
                    "long_press",
                    "long_press",
                    "Press one node and hold: only for a control with a long-press menu or action. Anything else takes tap.",
                    Schema(Target)
                )
            );
        }

        if (kinds.Contains("secondaryTap"))
        {
            Add(
                "right_click",
                Verb(
                    context,
                    screen,
                    "right_click",
                    "right_click",
                    "Right-click one node to open its context menu, and only for that. The menu items it opens, and every button, link, or field, take tap. When nothing opens, the app has no context menu there: look for a menu button or another path instead.",
                    Schema(Target, holdable)
                )
            );
        }

        if (kinds.Contains("hover"))
        {
            Add(
                "hover",
                Verb(
                    context,
                    screen,
                    "hover",
                    "hover",
                    "Move the pointer over one node without clicking: opens what reacts to the pointer resting on it, such as a menu, a flyout, a tooltip, or a control revealed on mouse-over. The result reports what appeared. In a nested menu, hover each level in turn and then tap the item while it is open.",
                    Schema(Target)
                )
            );
        }

        // With a keyboard, a type with no target goes to whatever has focus, as upstream's type does with typeText; an engine that declares no
        // fill takes that form alone, with no target to give.
        var typeText = verbs.Contains(ExecutorVerb.TypeText);
        if (verbs.Contains(ExecutorVerb.Type) || typeText)
        {
            if (typeText)
            {
                var typeTarget = verbs.Contains(ExecutorVerb.Type) ? OptionalTarget : [];
                Add(
                    "type",
                    Verb(
                        context,
                        screen,
                        "type",
                        "type",
                        "Replace the text in a field with text; with replace false, tap the field and insert at the caret the tap places. Without a target, the text is typed into whatever has focus (a field the screen does not list, after tap_at gave it focus): it is inserted at the caret, and replace clears the field first.",
                        Schema(
                            typeTarget,
                            ("text", Property("string", "The text the field should hold"), true),
                            (
                                "replace",
                                new JsonObject
                                {
                                    ["type"] = "boolean",
                                    ["description"] = verbs.Contains(ExecutorVerb.Type)
                                        ? AgentTools.TargetedReplaceDescription(verbs.Contains(ExecutorVerb.TapAt))
                                        : AgentTools.ReplaceDescription,
                                },
                                false
                            )
                        ),
                        ("text", "value")
                    )
                );
            }
            else
            {
                Add(
                    "type",
                    Verb(
                        context,
                        screen,
                        "type",
                        "type",
                        "Replace the text in a field with text.",
                        Schema(Target, ("text", Property("string", "The text the field should hold"), true)),
                        ("text", "value")
                    )
                );
            }
        }

        if (verbs.Contains(ExecutorVerb.Press) || verbs.Contains(ExecutorVerb.PressKey))
        {
            var pressTarget = verbs.Contains(ExecutorVerb.Press) ? OptionalTarget : [];
            Add(
                "press",
                Verb(
                    context,
                    screen,
                    "press",
                    "press",
                    "Press a key such as Enter, Escape, or Tab. With a target, the key goes to that node; without one, to whatever has focus.",
                    Schema(
                        pressTarget,
                        ("key", Property("string", "The key, such as Enter"), true),
                        ("times", PressTimes, false)
                    )
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.Select))
        {
            Add(
                "select",
                Verb(
                    context,
                    screen,
                    "select",
                    "select",
                    "Choose an option of a combobox or select, by its value or label.",
                    Schema(Target, ("value", Property("string", "The option's value or label"), true))
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.Check))
        {
            Add("check", Verb(context, screen, "check", "check", "Check a checkbox or radio.", Schema(Target)));
            Add(
                "uncheck",
                Verb(
                    context,
                    screen,
                    "uncheck",
                    "check",
                    "Uncheck a checkbox.",
                    Schema(Target),
                    extra: new JsonObject { ["checked"] = false }
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.Clear))
        {
            Add("clear", Verb(context, screen, "clear", "clear", "Clear a field.", Schema(Target)));
        }

        // Upstream's grammarTools serves upload with the agent's description; the session takes the agent tool's text and names its node as target.
        if (verbs.Contains(ExecutorVerb.Upload))
        {
            var upload = AgentTools
                .GrammarToolDefinitions(capabilities, null, kinds, pointerKinds ?? [])
                .Single(tool => tool.Name == "upload");
            Add(
                "upload",
                Verb(context, screen, "upload", "upload", upload.Description, Schema(Target, ("files", Files, true)))
            );
        }

        if (kinds.Contains("dragTo"))
        {
            Add(
                "drag",
                Verb(
                    context,
                    screen,
                    "drag",
                    "drag",
                    "Drag one node and drop it on another: reorder a list, move a card to a column, drop an item into a zone. The result reports what moved.",
                    Schema(Target, ("to", Property("string", "Node id of the drop target"), true))
                )
            );
        }

        if (capabilities.HasFlag(EngineCapabilities.Scroll))
        {
            Add(
                "scroll_to",
                Verb(
                    context,
                    screen,
                    "scroll_to",
                    "scroll_to",
                    "Scroll until a node is inside the viewport. With a target, one listed node above or below the fold. With text, a node the screen does not list yet: the list named by the target (or the viewport) is paged screen by screen until a node reading that text shows.",
                    Schema(
                        OptionalTarget,
                        (
                            "text",
                            Property("string", "The visible text of the node to reach, or a distinctive part of it"),
                            false
                        ),
                        ("direction", Direction, false)
                    )
                )
            );
            Add(
                "scroll",
                Verb(
                    context,
                    screen,
                    "scroll",
                    "scroll",
                    "Scroll the target node by half its size, or scroll the screen by half when a target is omitted.",
                    Schema(OptionalTarget, ("direction", Direction, true), ("times", TimesProperty, false))
                )
            );
        }

        // An engine that pins an app has no URL to open: the app is what the session drives.
        if (!capabilities.HasFlag(EngineCapabilities.PinnedApp))
        {
            Add(
                "navigate",
                Verb(
                    context,
                    screen,
                    "navigate",
                    "navigate",
                    "Open a path or URL. A path resolves against the app URL; only http and https URLs are allowed.",
                    Schema([], ("url", Property("string", "A path or URL"), true))
                )
            );
        }

        if (capabilities.HasFlag(EngineCapabilities.History))
        {
            Add("back", Verb(context, screen, "back", "back", "Go back one entry in the browser history.", Schema([])));
        }

        if (capabilities.HasFlag(EngineCapabilities.Resize))
        {
            Add(
                AgentTools.ResizeViewportName,
                Verb(
                    context,
                    screen,
                    AgentTools.ResizeViewportName,
                    AgentTools.ResizeViewportName,
                    AgentTools.ResizeViewportDescription,
                    Schema([], ("width", ViewportSide("width"), true), ("height", ViewportSide("height"), true))
                )
            );
        }

        if (capabilities.HasFlag(EngineCapabilities.SwitchTab))
        {
            Add(
                AgentTools.SwitchTabName,
                Verb(
                    context,
                    screen,
                    AgentTools.SwitchTabName,
                    AgentTools.SwitchTabName,
                    AgentTools.SwitchTabDescription,
                    Schema([], ("tab", TabNumber(), true))
                )
            );
        }

        if (capabilities.HasFlag(EngineCapabilities.CloseTab))
        {
            Add(
                AgentTools.CloseTabName,
                Verb(
                    context,
                    screen,
                    AgentTools.CloseTabName,
                    AgentTools.CloseTabName,
                    AgentTools.CloseTabDescription,
                    Schema([], ("tab", TabNumber(), true))
                )
            );
        }

        if (canDismissKeyboard && capabilities.HasFlag(EngineCapabilities.Keyboard))
        {
            Add(
                AgentTools.DismissKeyboardName,
                Verb(
                    context,
                    screen,
                    AgentTools.DismissKeyboardName,
                    AgentTools.DismissKeyboardName,
                    AgentTools.DismissKeyboardDescription,
                    Schema([])
                )
            );
        }

        if (capabilities.HasFlag(EngineCapabilities.Screenshot))
        {
            Add("screenshot", Screenshot(context, projectRoot, attemptDir, screen, capabilities, kinds, pointerKinds));

            // The point tools come after the screenshot they read their points from, as upstream's grammar lists them.
            foreach (
                var point in AgentTools
                    .GrammarToolDefinitions(capabilities, null, kinds, pointerKinds ?? [])
                    .Where(tool => tool.Name.EndsWith("_at", StringComparison.Ordinal))
            )
            {
                Add(point.Name, Verb(context, screen, point.Name, point.Name, point.Description, point.Parameters));
            }
        }

        if (secrets.Count > 0 && verbs.Contains(ExecutorVerb.TypeSecret))
        {
            Add("type_secret", TypeSecret(context, screen, secretHandles));
        }

        Add("locate", Locate(context));

        // When the engine records video, start_recording and stop_recording follow locate, as upstream's catalog lists them.
        if (recorder is not null && capabilities.HasFlag(EngineCapabilities.Video))
        {
            tools.AddRange(Recording.RecordingTools(recorder, gateway));
        }

        Add("test_lines", lines.Tool());

        // The agent's project tools (agents.<name>.tools) follow the built-in ones, as upstream's catalog serves them. A name a built-in tool holds is not served.
        var readOnly = new HashSet<string>(["observe", "locate", "test_lines", "screenshot"], StringComparer.Ordinal);
        var project = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, tool) in projectTools ?? new Dictionary<string, AgentTool>())
        {
            if (platform is not null && !tool.AppliesTo(platform))
            {
                continue;
            }

            if (tools.Any(entry => entry.Key == name))
            {
                warn?.Invoke(
                    "project tool \""
                        + name
                        + "\" is not served "
                        + SessionHints.For(gateway).ServedIn
                        + ": the name belongs to a built-in session tool"
                );
                continue;
            }

            tools.Add(new(name, ProjectTool(tool, context, screen)));
            project.Add(name);
            if (!tool.Mutates)
            {
                readOnly.Add(name);
            }
        }

        return new SessionCatalog(tools, readOnly, project, lines, screen);
    }

    /// <summary>
    /// Builds the locator and the matching <c>Screen</c> call from the tool arguments: exactly one of role, text,
    /// label, placeholder, or testId.
    /// </summary>
    public static LocateQuery LocateQuery(LocateArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var exact = args.Exact != false;
        var given = new[] { args.Role, args.Text, args.Label, args.Placeholder, args.TestId }.Count(value =>
            value is not null
        );
        if (given != 1)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "locate needs exactly one of role, text, label, placeholder, or testId"
            );
        }

        var suffix = exact ? "" : ", exact: false";
        var notFound =
            "Check the accessible name in the observation (observe)"
            + (exact ? ", or loosen the match with exact: false" : "")
            + ".";
        if (args.Role is { } role)
        {
            var name = args.Name is null ? "" : ", " + Quote(args.Name) + suffix;
            return new LocateQuery(
                LocatorExpression.ForRole(role, args.Name, new RoleOptions { Exact = exact }),
                "Screen.GetByRole(" + Quote(role) + name + ")",
                args.Name is not null && ContentNamedRoles.Contains(role)
                    ? ContentNameNotFound(role, args.Name, exact)
                    : notFound
            );
        }

        if (args.Name is not null)
        {
            throw new ConfigurationException("INVALID_ARGUMENT", "name only narrows a role query");
        }

        if (args.TestId is { } testId)
        {
            return new LocateQuery(
                LocatorExpression.For("testid", testId, new TextMatchOptions(), nameof(testId)),
                "Screen.GetByTestId(" + Quote(testId) + ")",
                notFound
            );
        }

        var options = new TextMatchOptions { Exact = exact };
        if (args.Text is { } text)
        {
            return new LocateQuery(
                LocatorExpression.For("text", text, options, nameof(text)),
                "Screen.GetByText(" + Quote(text) + suffix + ")",
                notFound
            );
        }

        return args.Label is { } label
            ? new LocateQuery(
                LocatorExpression.For("label", label, options, nameof(label)),
                "Screen.GetByLabel(" + Quote(label) + suffix + ")",
                notFound
            )
            : new LocateQuery(
                LocatorExpression.For("placeholder", args.Placeholder!, options, "placeholder"),
                "Screen.GetByPlaceholder(" + Quote(args.Placeholder!) + suffix + ")",
                notFound
            );
    }

    /// <summary>
    /// Roles <c>observe</c> names from their text even though the platform gives them no accessible name, so a message
    /// or list row reads as one line. A name read off such a node is text no role query matches.
    /// </summary>
    private static readonly HashSet<string> ContentNamedRoles = new(
        ["status", "alert", "listitem"],
        StringComparer.Ordinal
    );

    /// <summary>The zero-match advice for a content-named role: match the text instead of retrying it as a name.</summary>
    private static string ContentNameNotFound(string role, string name, bool exact)
    {
        var quoted = Quote(name);
        var article = "aeiou".Contains(role[0]) ? "an" : "a";
        var text = "Screen.GetByText(" + quoted + (exact ? "" : ", exact: false") + ")";
        return "A role query matches the accessible name only, and observe shows "
            + article
            + " "
            + role
            + " by its text in its place. If "
            + quoted
            + " is that text, use Screen.GetByRole("
            + Quote(role)
            + ").Filter("
            + quoted
            + ") or "
            + text
            + "."
            + (exact ? " Otherwise loosen the match with exact: false." : "");
    }

    /// <summary>Renders a locate result: the count, the verdict a test would get, and the nodes, each through the attempt's redactor.</summary>
    public static string DescribeLocate(
        LocateQuery query,
        int count,
        IReadOnlyList<SemanticNode> nodes,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(redactor);
        var lines = new List<string>
        {
            (count == 1 ? "1 node matches " : count.ToString(CultureInfo.InvariantCulture) + " nodes match ")
                + redactor.Redact(query.Query.Describe())
                + ".",
        };
        if (count == 1)
        {
            lines.Add("Use: " + redactor.Redact(query.Code));
        }
        else if (count == 0)
        {
            lines.Add(
                "A test using this locator would fail with LOCATOR_NOT_FOUND. " + redactor.Redact(query.NotFound)
            );
        }
        else
        {
            lines.Add(
                "A test action on "
                    + redactor.Redact(query.Code)
                    + " would fail with LOCATOR_AMBIGUOUS. Narrow it with a name, GetByRole(role, name), .Filter(...), .First(), or .Nth(i), or scope it under a container."
            );
        }

        lines.AddRange(nodes.Select(node => "- " + DescribeNode(node, redactor)));
        if (count > nodes.Count)
        {
            lines.Add("- and " + (count - nodes.Count).ToString(CultureInfo.InvariantCulture) + " more");
        }

        return string.Join('\n', lines);
    }

    private static readonly HashSet<string> GrammarVerbs = new(
        [
            "observe",
            "tap",
            "double_tap",
            "long_press",
            "right_click",
            "hover",
            "drag",
            "type",
            "type_secret",
            "press",
            "select",
            "check",
            "uncheck",
            "clear",
            "upload",
            "scroll_to",
            "scroll",
            "navigate",
            "back",
            "resize_viewport",
            "switch_tab",
            "close_tab",
            "dismiss_keyboard",
            "screenshot",
            "tap_at",
            "hover_at",
            "drag_at",
            "swipe_at",
            "type_at",
            "press_at",
            "select_at",
        ],
        StringComparer.Ordinal
    );

    // The files an upload names: one or more non-empty project-relative paths, or a sample (upstream's grammar schema).
    private static JsonNode Files =>
        new JsonObject
        {
            ["type"] = "array",
            ["items"] = new JsonObject { ["type"] = "string", ["minLength"] = 1 },
            ["minItems"] = 1,
            ["description"] =
                "Project-relative paths of the files to attach, or sample:<name> for one of e2e's sample files",
        };

    private static readonly (string Name, JsonNode Schema, bool Required)[] Target =
    [
        (
            "target",
            Property("string", "Node id from the newest observation: the #id that starts its line in observe"),
            true
        ),
    ];

    private static readonly (string Name, JsonNode Schema, bool Required)[] OptionalTarget =
    [
        (
            "target",
            Property("string", "Node id from the newest observation: the #id that starts its line in observe"),
            false
        ),
    ];

    private static JsonNode Direction =>
        new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("up", "down", "left", "right") };

    private static JsonNode TimesProperty =>
        new JsonObject
        {
            ["type"] = "integer",
            ["minimum"] = 1,
            ["maximum"] = AgentTools.MaxScrollTimes,
            ["description"] = "How many screens to scroll in this one call; default 1",
        };

    // The repeat count of a key press, bounded as the agent's press tool bounds it (upstream's press times).
    private static JsonNode PressTimes =>
        new JsonObject
        {
            ["type"] = "integer",
            ["minimum"] = 1,
            ["maximum"] = AgentTools.MaxPressTimes,
            ["description"] =
                "Press the key this many times in this one call, 1 to "
                + AgentTools.MaxPressTimes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "; default 1. Use more to extend a selection or move a caret several steps at once.",
        };

    private static JsonNode TabNumber() =>
        new JsonObject
        {
            ["type"] = "integer",
            ["minimum"] = 1,
            ["description"] = "The tab number, from 1 in the order the tabs opened",
        };

    private static JsonNode ViewportSide(string what) =>
        new JsonObject
        {
            ["type"] = "integer",
            ["minimum"] = Geometry.ViewportLimits.Min,
            ["maximum"] = Geometry.ViewportLimits.Max,
            ["description"] = "Viewport " + what + " in CSS pixels",
        };

    private static JsonObject Property(string type, string description)
    {
        var property = new JsonObject { ["type"] = type };
        if (type == "string")
        {
            property["minLength"] = 1;
        }

        property["description"] = description;
        return property;
    }

    private static JsonElement Schema(
        (string Name, JsonNode Schema, bool Required)[] target,
        params (string Name, JsonNode Schema, bool Required)[] more
    )
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var (name, schema, isRequired) in target.Concat(more))
        {
            properties[name] = schema.DeepClone();
            if (isRequired)
            {
                required.Add(name);
            }
        }

        var root = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0)
        {
            root["required"] = required;
        }

        root["additionalProperties"] = false;
        return JsonSerializer.SerializeToElement(root);
    }

    private static CatalogTool Observe(ISessionContext context, ScreenPresenter screen)
    {
        return new CatalogTool
        {
            Description =
                "Look at the whole current screen: each node with its id, role, name, and state. On a large screen, hidden nodes and long runs of like nodes are counted on one line each; read those with run_code. Action results report only what changed since the last screen; call this to see the whole screen again, or after waiting for something in progress.",
            InputSchema = Schema([]),
            Execute = async (_, token) =>
            {
                var outcome = await RunAsync(context, screen, "observe", "observe", default, token)
                    .ConfigureAwait(false);
                return outcome.Content.StartsWith("Observed.\n", StringComparison.Ordinal)
                    ? outcome.Content["Observed.\n".Length..]
                    : outcome.Content;
            },
        };
    }

    /// <summary>A grammar verb: the arguments are renamed to the agent tool's (<c>target</c> is its <c>ref</c>), and the tool runs as in an act.</summary>
    private static CatalogTool Verb(
        ISessionContext context,
        ScreenPresenter screen,
        string name,
        string agentTool,
        string description,
        JsonElement schema,
        (string From, string To)? rename = null,
        JsonObject? extra = null
    )
    {
        return new CatalogTool
        {
            Description = description,
            InputSchema = schema,
            StripsUndeclared =
                schema.TryGetProperty("properties", out var declared)
                && declared.ValueKind == JsonValueKind.Object
                && !declared.EnumerateObject().Any(),
            Execute = async (args, token) =>
            {
                var mapped = new JsonObject();
                foreach (var property in args.EnumerateObject())
                {
                    var key = rename is { } map && map.From == property.Name ? map.To : property.Name;
                    mapped[key] = JsonNode.Parse(property.Value.GetRawText());
                }

                foreach (var (key, value) in extra ?? [])
                {
                    mapped[key] = value?.DeepClone();
                }

                var outcome = await RunAsync(context, screen, name, agentTool, args, token, mapped)
                    .ConfigureAwait(false);
                return outcome.Content;
            },
        };
    }

    /// <summary>
    /// A project tool as a catalog tool: the model's input as the tool reads it, and its result as the tool renders it (upstream's
    /// <c>toModelOutput</c>, including for a string result). A rendered error is an MCP error result.
    /// </summary>
    private static CatalogTool ProjectTool(AgentTool tool, ISessionContext context, ScreenPresenter screen) =>
        new()
        {
            Description = tool.Description,
            InputSchema = JsonSerializer.SerializeToElement(tool.InputSchema),
            Execute = async (args, token) =>
                await tool.RunResultAsync(
                        args.ValueKind == JsonValueKind.Object
                            ? JsonNode.Parse(args.GetRawText())!.AsObject()
                            : throw new ConfigurationException("INVALID_ARGUMENT", "a project tool takes an object"),
                        // The tool looks at the screen as the session's own observe does: the whole screen, as text, with the
                        // tree and the pixels it asks for.
                        new AgentToolContext(
                            async (options, observeToken) =>
                            {
                                var text = (string)
                                    (
                                        await Observe(context, screen)
                                            .Execute!(JsonSerializer.SerializeToElement(new { }), observeToken)
                                            .ConfigureAwait(false)
                                    )!;
                                return options is { Tree: true } or { Pixels: true }
                                    ? (
                                        await context
                                            .Session.Agent.ObserveForToolAsync(options, observeToken)
                                            .ConfigureAwait(false)
                                    ) with
                                    {
                                        Text = text,
                                    }
                                    : new ExecutorObservation(text);
                            },
                            tool.Mutates,
                            context.AttachScreenshotAsync
                        ),
                        token
                    )
                    .ConfigureAwait(false),
            ToModelOutput = (input, output, _) =>
                Task.FromResult(
                    RenderedProjectOutput(
                        tool.ToModelOutput(
                            input is { ValueKind: JsonValueKind.Object } arguments
                                ? JsonNode.Parse(arguments.GetRawText())!.AsObject()
                                : new JsonObject(),
                            output as JsonNode
                        )
                    )
                ),
        };

    private static ToolModelOutput RenderedProjectOutput(AgentToolModelOutput rendered) =>
        rendered switch
        {
            AgentToolModelOutput.Text text => new ToolModelOutput.Text(text.Value, text.IsError),
            AgentToolModelOutput.Json json => new ToolModelOutput.Json(json.Value, json.IsError),
            AgentToolModelOutput.Content content => new ToolModelOutput.Content([
                .. content.Parts.Select(part =>
                    part switch
                    {
                        AgentToolOutputPart.Text text => (ToolOutputPart)new ToolOutputPart.Text(text.Value),
                        AgentToolOutputPart.Media media => new ToolOutputPart.File(media.Data, media.MediaType),
                        _ => throw new ArgumentOutOfRangeException(nameof(rendered), part, "unknown output part"),
                    }
                ),
            ]),
            _ => throw new ArgumentOutOfRangeException(nameof(rendered), rendered, "unknown model output"),
        };

    private static CatalogTool TypeSecret(
        ISessionContext context,
        ScreenPresenter screen,
        IReadOnlyList<ExecutorSecret>? secretHandles
    )
    {
        return new CatalogTool
        {
            Description =
                "Fill a configured secret into an editable field by its name. You never see the value: every output shows the secret as <secret:name>."
                + (
                    secretHandles is { Count: > 0 }
                        ? " Available: "
                            + string.Join(
                                ", ",
                                secretHandles.Select(secret =>
                                    "\""
                                    + secret.Name
                                    + "\""
                                    + (secret.Purpose is null ? "" : " (" + secret.Purpose + ")")
                                )
                            )
                            + "."
                        : ""
                ),
            InputSchema = Schema(Target, ("name", Property("string", "The secret's name from the config"), true)),
            Execute = async (args, token) =>
            {
                var mapped = new JsonObject
                {
                    ["target"] = args.GetProperty("target").GetString(),
                    ["name"] = args.GetProperty("name").GetString(),
                };
                // Marked before the fill runs: a fill that fails after typing still leaves the secret on screen.
                context.SecretFilled();
                var outcome = await RunAsync(context, screen, "type_secret", "type_secret", args, token, mapped)
                    .ConfigureAwait(false);
                return outcome.Content;
            },
        };
    }

    private static async Task<ToolOutcome> RunAsync(
        ISessionContext context,
        ScreenPresenter screen,
        string name,
        string agentTool,
        JsonElement args,
        CancellationToken token,
        JsonObject? mapped = null,
        Func<string, CancellationToken, Task<string>>? saveScreenshot = null
    )
    {
        ToolOutcome outcome;
        var target =
            args.ValueKind == JsonValueKind.Object && args.TryGetProperty("target", out var node)
                ? node.GetString()
                : null;
        var subject = target
            ?? (
                args.ValueKind == JsonValueKind.Object && args.TryGetProperty("url", out var url)
                    ? url.GetString()
                    : null
            );
        var label = subject is null ? name : name + " " + subject;
        try
        {
            outcome = await context
                .Session.Agent.RunToolAsync(
                    agentTool,
                    JsonSerializer.SerializeToElement(mapped ?? new JsonObject()),
                    token,
                    screen,
                    saveScreenshot
                )
                .ConfigureAwait(false);
        }
        catch (E2EException ex)
        {
            throw new ToolFailedException(Failure(label, ex.Code, ex.Message), ex.Code, ex);
        }

        if (!outcome.Succeeded)
        {
            var message = outcome.Error
                ?? (
                    outcome.Content.StartsWith("failed: ", StringComparison.Ordinal)
                        ? outcome.Content["failed: ".Length..]
                        : outcome.Content
                );
            throw new ToolFailedException(Failure(label, outcome.Code, message), outcome.Code, outcome.Cause);
        }

        return outcome;
    }

    private static string Failure(string label, string? code, string message)
    {
        return label + " failed: " + (code is null ? "" : code + ": ") + message;
    }

    // Upstream's grammarTools serves screenshot; with saveScreenshot it takes the optional path and saves the masked capture there.
    private static CatalogTool Screenshot(
        ISessionContext context,
        string projectRoot,
        string attemptDir,
        ScreenPresenter screen,
        EngineCapabilities capabilities,
        IReadOnlyCollection<string> kinds,
        IReadOnlyCollection<string>? pointerKinds
    )
    {
        var definition = AgentTools
            .GrammarToolDefinitions(capabilities, null, kinds, pointerKinds ?? [], saveScreenshot: true)
            .Single(tool => tool.Name == AgentTools.ScreenshotName);
        return new CatalogTool
        {
            Description = definition.Description,
            InputSchema = definition.Parameters,
            Execute = async (args, token) =>
            {
                var outcome = await RunAsync(
                        context,
                        screen,
                        AgentTools.ScreenshotName,
                        AgentTools.ScreenshotName,
                        args,
                        token,
                        JsonNode.Parse(args.GetRawText())?.AsObject(),
                        (file, saveToken) => SaveScreenshotAsync(context, projectRoot, attemptDir, file, saveToken)
                    )
                    .ConfigureAwait(false);
                return new ScreenshotOutput(outcome.Pixels!.Data, outcome.Content);
            },
            ToModelOutput = (_, output, _) =>
            {
                var shot = (ScreenshotOutput)output!;
                IReadOnlyList<ToolOutputPart> parts =
                [
                    new ToolOutputPart.Text(shot.Text),
                    new ToolOutputPart.File(Convert.ToBase64String(shot.Png), "image/png"),
                ];
                return Task.FromResult<ToolModelOutput>(new ToolModelOutput.Content(parts));
            },
        };
    }

    /// <summary>
    /// Saves the engine's masked screenshot, the one <c>Screen.ScreenshotAsync</c> keeps, to <paramref name="file"/> resolved against the project root,
    /// and returns the absolute path (upstream's <c>saveScreenshot</c> in <c>session-tools/catalog.ts</c>). As with <c>upload</c>, the path is checked as the filesystem spells it
    /// (<c>Paths.ProjectEntry</c>) and the file is written to that spelling; a path outside the project or under a hidden directory is <c>POLICY_DENIED</c>.
    /// </summary>
    private static async Task<string> SaveScreenshotAsync(
        ISessionContext context,
        string projectRoot,
        string attemptDir,
        string file,
        CancellationToken token
    )
    {
        var redactor = context.Session.Redactor;
        var found = Paths.ProjectEntry(projectRoot, Path.GetFullPath(file, projectRoot));
        switch (found.Kind)
        {
            case ProjectEntryKind.Outside:
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    redactor.Redact(Quote(file))
                        + " is outside the project root; screenshots are saved inside the project"
                );
            case ProjectEntryKind.Unresolvable:
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    redactor.Redact(Quote(file))
                        + " cannot be resolved under the project root (a symlink loop, an unreadable directory, or a malformed name)"
                );
            case ProjectEntryKind.Hidden:
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    redactor.Redact(Quote(file))
                        + " is a hidden file or sits under a hidden directory; screenshots are never saved there"
                );
        }

        if (context.Session.Scope.IsFileApp)
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                "the screenshot tool takes no screenshot of an app opened from a file"
            );
        }

        var destination = found.OnDisk;
        var label = Path.GetFileNameWithoutExtension(destination);
        if (token.IsCancellationRequested)
        {
            throw new InfrastructureException(EngineErrorCodes.Cancelled, "operation cancelled");
        }

        var source = ArtifactPaths.ArtifactFile(
            attemptDir,
            await context
                .Session.TargetSession.Artifacts.ScreenshotAsync(label, OperationContext.Agent with { Signal = token })
                .ConfigureAwait(false)
        );
        if (token.IsCancellationRequested)
        {
            File.Delete(source);
            throw new InfrastructureException(EngineErrorCodes.Cancelled, "operation cancelled");
        }

        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, temporary);
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
            File.Delete(source);
        }

        return destination;
    }

    private static CatalogTool Locate(ISessionContext context)
    {
        return new CatalogTool
        {
            Description =
                "Try a semantic locator against the live screen before writing it into a test. It runs Screen.GetByRole(role, name), GetByText, GetByLabel, GetByPlaceholder, or GetByTestId, and returns how many nodes match and which, plus the test code to use. Exactly one of role, text, label, placeholder, or testId; name narrows a role query. Matching is exact unless exact is false.",
            InputSchema = Schema(
                [],
                ("role", Property("string", "ARIA role, e.g. \"button\", \"textbox\", \"link\""), false),
                ("name", Property("string", "Accessible name, with role"), false),
                ("text", Property("string", "Visible text"), false),
                ("label", Property("string", "Accessible label"), false),
                ("placeholder", Property("string", "Placeholder text"), false),
                ("testId", Property("string", "Test id"), false),
                (
                    "exact",
                    new JsonObject
                    {
                        ["type"] = "boolean",
                        ["description"] = "false for substring, case-insensitive matching",
                    },
                    false
                )
            ),
            Execute = async (args, token) =>
            {
                var query = LocateQuery(
                    new LocateArgs
                    {
                        Role = Text(args, "role"),
                        Name = Text(args, "name"),
                        Text = Text(args, "text"),
                        Label = Text(args, "label"),
                        Placeholder = Text(args, "placeholder"),
                        TestId = Text(args, "testId"),
                        Exact = args.TryGetProperty("exact", out var exact) ? exact.GetBoolean() : null,
                    }
                );
                // A file app can be on a local file outside its directory, which the look at the screen refuses before and after the read
                // (upstream's locate tool checks the screen for a file app).
                var fileApp = context.Session.Scope.IsFileApp;
                if (fileApp)
                {
                    await context.Session.Agent.ObserveForToolAsync(null, token).ConfigureAwait(false);
                }

                // The engine resolves the query itself, as the web engine does text and label queries as Playwright's engines read them.
                var matches = await LineResolver(context.Session)(query.Query, token).ConfigureAwait(false);
                if (fileApp)
                {
                    await context.Session.Agent.ObserveForToolAsync(null, token).ConfigureAwait(false);
                }

                return DescribeLocate(
                    query,
                    matches.Count,
                    [.. matches.Take(MaxLocateNodes)],
                    context.Session.Redactor
                );
            },
        };
    }

    /// <summary>Whether the action targets the pinned screen; null when the engine does not address screens. Upstream's <c>isPrimary</c>.</summary>
    private static async Task<bool?> IsPrimaryAsync(E2ESession session, CancellationToken token)
    {
        var windows = session.TargetSession.Windows;
        if (!windows.Addressable)
        {
            return null;
        }

        var screens = await windows.ListAsync(OperationContext.Agent with { Signal = token }).ConfigureAwait(false);
        // A windowless desktop app or a navigation with no open screens targets the pinned screen; failed actions on closed web tabs already emit no line.
        return screens.Count == 0 || screens.Any(screen => screen.First && screen.Active);
    }

    /// <summary>
    /// Resolves the locators of one test line. An engine that locates binds only the matches, so the observation's ids stay valid for
    /// the action about to run; a plain observe would renew them, and a device would then refuse the agent's id as stale. Any other
    /// engine is looked at once, when the first locator is tried, and every locator is resolved on that look.
    /// </summary>
    internal static Func<LocatorExpression, CancellationToken, Task<IReadOnlyList<SemanticNode>>> LineResolver(
        E2ESession session
    )
    {
        // A session locates through its target session, which mints the refs of the nodes it answers.
        var target = session.TargetSession;
        return async (expression, token) =>
        {
            var operation = OperationContext.Agent with { Signal = token, Timeout = LineLocateBudget };
            return await target.LocateNodesAsync(expression, operation).ConfigureAwait(false);
        };
    }

    private static string? Text(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) ? value.GetString() : null;

    /// <summary>
    /// A located node by what names it, as the observation shows it: name, text, and value have passed the secret
    /// ledger, and a secure node carries no value.
    /// </summary>
    private static string DescribeNode(SemanticNode node, Redactor redactor)
    {
        var parts = new List<string> { node.Role ?? "node" };
        var named = !string.IsNullOrEmpty(node.Name);
        var name = named ? node.Name : node.Text;
        if (!string.IsNullOrEmpty(name))
        {
            parts.Add(
                Quote(
                    TextRules.Normalize(
                        AgentObservation.RedactText(
                            name,
                            redactor,
                            named ? ObservationLimits.Name : ObservationLimits.Text
                        )
                    )
                )
            );
        }

        if (!string.IsNullOrEmpty(node.Name) && !string.IsNullOrEmpty(node.Text) && node.Text != node.Name)
        {
            parts.Add(
                "text "
                    + Quote(
                        TextRules.Normalize(AgentObservation.RedactText(node.Text!, redactor, ObservationLimits.Text))
                    )
            );
        }

        if (node.States?.Secure is not true && node.Value is not null)
        {
            parts.Add("value " + Quote(AgentObservation.RedactText(node.Value, redactor, ObservationLimits.Text)));
        }

        // Every state that holds in the contract's order, but `empty`, a state engines add to a located node for `toBeEmpty` alone.
        var states = new List<string>();
        void State(bool? on, string label)
        {
            if (on is true)
            {
                states.Add(label);
            }
        }

        State(node.States?.Checked, "checked");
        State(node.States?.Disabled, "disabled");
        State(node.States?.Selected, "selected");
        State(node.States?.Expanded, "expanded");
        State(node.States?.Pressed, "pressed");
        State(node.States?.Focused, "focused");
        State(node.States?.Hidden, "hidden");
        State(node.States?.Secure, "secure");
        State(node.States?.Readonly, "readonly");
        if (states.Count > 0)
        {
            parts.Add("[" + string.Join(", ", states) + "]");
        }

        return string.Join(' ', parts);
    }

    internal static string Quote(string text) => JsonSerializer.Serialize(text, E2E.Cli.SessionTools.Tools.Json);

    private sealed record ScreenshotOutput(byte[] Png, string Text);
}

/// <summary>The arguments of <c>locate</c>.</summary>
internal sealed class LocateArgs
{
    public string? Role { get; init; }

    public string? Name { get; init; }

    public string? Text { get; init; }

    public string? Label { get; init; }

    public string? Placeholder { get; init; }

    public string? TestId { get; init; }

    public bool? Exact { get; init; }
}

/// <summary>A locator, the <c>Screen</c> call that builds it, and what to try when nothing matches.</summary>
internal sealed record LocateQuery(LocatorExpression Query, string Code, string NotFound);
