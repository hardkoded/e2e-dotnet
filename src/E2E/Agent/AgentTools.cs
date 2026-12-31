// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The built-in agent's tool vocabulary (upstream's <c>agent/primitives.ts</c>). <see cref="CreateGrammarTools"/> and
/// <see cref="CreateVerdictTool"/> are public, for a tool loop or an executor that keeps the built-in actions and verdicts.
/// </summary>
public static class AgentTools
{
    private static readonly JsonElement Target = Parse(
        """
        {
          "type": "object",
          "properties": {
            "target": { "type": "string", "minLength": 1, "description": "Node id from any screen in this conversation that is still present, e.g. \"n42\"" }
          },
          "required": ["target"]
        }
        """
    );

    /// <summary>Screens one scroll call may move.</summary>
    internal const int MaxScrollTimes = 20;

    /// <summary>Presses one <c>press</c> call may repeat: a selection of a word, a caret moved a few steps (upstream's <c>MAX_PRESS_TIMES</c>).</summary>
    internal const int MaxPressTimes = 20;

    /// <summary>Longest text <c>scroll_to</c> pages toward: a row label, never a paragraph.</summary>
    internal const int MaxScrollToText = 200;

    /// <summary>Ceiling on a verdict summary (upstream's <c>MAX_VERDICT_SUMMARY_CHARS</c>).</summary>
    internal const int MaxVerdictSummaryChars = 2_000;

    private const string Directions = """{ "type": "string", "enum": ["up", "down", "left", "right"] }""";

    /// <summary>Codes the model may pick when it ends an act. The runtime assigns every other code.</summary>
    internal static readonly string[] ModelErrorCodes =
    [
        "ACTION_FAILED",
        "AUTOMATION_UNSUPPORTED",
        "ASSERTION_FAILED",
        "ASSERTION_INCONCLUSIVE",
        "AUTHENTICATION_FAILED",
        "AUTH_CREDENTIAL_UNAVAILABLE",
        "AUTH_CREDENTIAL_INVALID",
        "SECRET_UNAVAILABLE",
        "ENVIRONMENT_UNAVAILABLE",
        "SEED_DATA_MISSING",
        "TEST_SETUP_FAILED",
        "APP_UNREACHABLE",
        "APP_NOT_OPEN",
        "POLICY_DENIED",
    ];

    /// <summary>The model codes a blocked verdict accepts: credentials, environment, test setup, or automation.</summary>
    internal static readonly string[] BlockableCodes =
    [
        "AUTOMATION_UNSUPPORTED",
        "AUTH_CREDENTIAL_UNAVAILABLE",
        "AUTH_CREDENTIAL_INVALID",
        "SECRET_UNAVAILABLE",
        "ENVIRONMENT_UNAVAILABLE",
        "SEED_DATA_MISSING",
        "TEST_SETUP_FAILED",
        "APP_UNREACHABLE",
        "APP_NOT_OPEN",
        "POLICY_DENIED",
    ];

    private static readonly JsonElement Done = VerdictSchema(
        ["passed", "failed", "blocked"],
        ModelErrorCodes,
        "Why the step failed or what blocked it. Only with status failed or blocked; a passed step carries none."
    );

    private static readonly JsonElement JudgeDone = VerdictSchema(
        ["passed", "failed"],
        ["ASSERTION_FAILED", "ASSERTION_INCONCLUSIVE"]
    );

    // Upstream's CHECKS_RULE: how the model writes result checks when recording a step for replay.
    private const string ChecksRule =
        "This step is recorded for replay. With a passed verdict, send verify: one to six checks a replay runs on the screen to confirm it reached the same outcome. "
        + "Write each check from a screen you have seen after the step's last action, never from what you expect it to show. "
        + "Check what this step changed, on its own subject and with its exact amount (the row of the item it added, the total after the change, the box it ticked), not the page chrome or anything already true before the step. "
        + "For a result on screen, send its current node id and the property to check, e.g. {\"node\":\"n42\",\"check\":\"exact\",\"expected\":\"Order confirmed\"}. The runner builds a locator. For hidden or count use a locator instead, scoped by a parent testId in withinTestId. "
        + "Use the smallest set that proves the result. Check exact result text, including the subject and amount. A heading alone cannot prove a submission. Use contains only alongside a positive result. Never quote passwords, tokens or codes in a check or summary. Include the exact content of any new alert. Use withinTestId for count and pair any disappearance with a fresh positive result such as the deletion confirmation. "
        + "Avoid values the app generates on each run (ids, timestamps, order numbers) unless the step is about them. "
        + "For a changing measurement required to be greater than zero use pattern with one {positive} slot, e.g. \"Download {positive} Mbps\". For a new generated number use \"Order #{integer}\". Keep requested values, amounts, counts and existing record IDs exact. "
        + "Leave verify out when the screen offers nothing stable and specific to check: the step is then not cached, which is safe.";

    private static JsonObject VerifySchema()
    {
        JsonObject Field(string description) =>
            new()
            {
                ["type"] = "string",
                ["minLength"] = 1,
                ["maxLength"] = 240,
                ["description"] = description,
            };
        var check = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["properties"] = new JsonObject
            {
                ["node"] = Field(
                    "Observation id such as n42. Use alone with check and expected, never with locator fields."
                ),
                ["testId"] = Field("The node's testid, as the screen lists it."),
                ["role"] = Field("The node's role, as the screen lists it; include name for visible."),
                ["name"] = Field("With role only: the node's whole accessible name."),
                ["text"] = Field("The node's whole visible text, when it has no testId and no distinct role and name."),
                ["withinTestId"] = Field("The testId of one parent the node sits inside."),
                ["check"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray([
                        .. Checks.ReplayPredicates.Select(predicate => (JsonNode)JsonValue.Create(predicate)!),
                    ]),
                    ["description"] =
                        "visible or hidden: the node is shown or gone. checked or unchecked: a checkbox, switch, or radio state. exact or contains: the node's text equals or contains expected. pattern: the node's whole text equals expected, where one {positive} or {integer} stands for a number. value: an input holds expected. count: exactly expected nodes match.",
                },
                ["expected"] = new JsonObject
                {
                    ["type"] = "string",
                    ["maxLength"] = 240,
                    ["description"] =
                        "Only with exact, contains, pattern, value (the text) or count (a whole number such as \"3\").",
                },
            },
            ["required"] = new JsonArray("check"),
        };
        return new JsonObject
        {
            ["type"] = "array",
            ["minItems"] = 1,
            ["maxItems"] = Checks.MaxVerifyChecks,
            ["items"] = check,
            ["description"] = "With status passed only. " + ChecksRule,
        };
    }

    private static readonly ModelTool Observe = Tool(
        "observe",
        "Look at the screen again and get what changed since the screen you last received. Action results already include their changes, so call this only after waiting for something in progress, or to check whether a press that commits something (a save, a submit, a delete) went through; never to re-read another action's result.",
        Parse("""{ "type": "object", "properties": {} }""")
    );

    private const string ScrollToTextDescription =
        "The visible text of the node to reach, or a distinctive part of it, e.g. \"Row 4322\". The list is paged screen by screen until a node reading it is in view; the node need not be listed yet.";

    // scroll_to reaches a node the screen lists (scrollTo) or one it does not list yet (scrollUntil, paging a list screen by screen). One tool,
    // each form offered only with its verb (upstream's createGrammarTools). With text, the target is the list to page.
    private static ModelTool ScrollToTool(bool byNode, bool byText)
    {
        var textProperty =
            $$"""{ "type": "string", "minLength": 1, "maxLength": {{MaxScrollToText}}, "description": {{JsonSerializer.Serialize(ScrollToTextDescription)}} }""";
        var directionProperty =
            $$"""{ "type": "string", "enum": ["up", "down", "left", "right"], "description": "Which way to page for text; down by default." }""";
        if (byNode && byText)
        {
            return Tool(
                "scroll_to",
                "Scroll until a node is inside the viewport. With target alone, one listed node the screen shows above or below the fold (a button past the fold, a row far down the page). With text, a node the screen does not list yet: the list named by target (or the viewport) is paged screen by screen until a node reading that text shows, as one action however far, for a row deep in a long or windowed list. Prefer either to blind scrolling.",
                WithOptionalTarget(
                    Extend(Target, $$"""{ "text": {{textProperty}}, "direction": {{directionProperty}} }""")
                )
            );
        }

        return byNode
            ? Tool(
                "scroll_to",
                "Scroll until one listed node is inside the viewport: for a target the screen lists but that sits above or below what is shown (a button past the fold, a row far down a long page). Prefer it to blind scrolling whenever the node has an id.",
                Target
            )
            : Tool(
                "scroll_to",
                "Scroll until a node reading the given text is inside the viewport: the list named by target (or the viewport) is paged screen by screen until it shows, as one action however far, for a row deep in a long or windowed list the screen does not list yet. Prefer it to blind scrolling whenever you know what the target reads.",
                WithOptionalTarget(
                    Extend(Target, $$"""{ "text": {{textProperty}}, "direction": {{directionProperty}} }""", "text")
                )
            );
    }

    private static ModelTool ScrollTool(bool withTarget)
    {
        var times =
            $$"""{ "type": "integer", "minimum": 1, "maximum": {{MaxScrollTimes}}, "description": "How many screens to scroll in this one call, 1 to {{MaxScrollTimes}}; default 1. Use more to move far down a long list or feed." }""";
        return withTarget
            ? Tool(
                "scroll",
                "Scroll the target node by half its size, or scroll the screen by half when target is omitted. On web and mobile, scrolling the screen moves the scroll container under the screen's center. The result reports which rows entered or left the tree. For a row far down a long or windowed list, prefer scroll_to with the row's text so it pages until the row appears in one action.",
                WithOptionalTarget(
                    Extend(Target, $$"""{ "direction": {{Directions}}, "times": {{times}} }""", "direction")
                )
            )
            : Tool(
                "scroll",
                "Scroll the screen by half. On web and mobile, this moves the scroll container under the screen's center. The result reports which rows entered or left the tree. For a row far down a long list, prefer scroll_to with the row's text so it pages until the row appears in one action.",
                Parse(
                    $$"""{ "type": "object", "properties": { "direction": {{Directions}}, "times": {{times}} }, "required": ["direction"] }"""
                )
            );
    }

    private static readonly ModelTool Upload = Tool(
        "upload",
        "Attach one or more files to a file input node, or to a control that opens a file chooser when clicked (an upload button). "
            + "Use the project-relative paths the step gives you; when it names none, attach a sample: "
            + string.Join(", ", SampleFiles.SampleNames.Select(name => SampleFiles.SamplePrefix + name))
            + ". "
            + "Any other file outside the project, a hidden one, or one that does not exist is refused.",
        Extend(
            Target,
            """{ "files": { "type": "array", "items": { "type": "string", "minLength": 1 }, "minItems": 1 } }""",
            "files"
        )
    );

    private static readonly ModelTool Back = Tool(
        "back",
        "Go back one step in the browser history. The result shows the screen you return to.",
        Parse("""{ "type": "object", "properties": {} }""")
    );

    /// <summary>Upstream's <c>resize_viewport</c> tool (<c>agent/primitives.ts</c>), offered where the engine can resize its viewport.</summary>
    internal const string ResizeViewportName = "resize_viewport";

    internal const string ResizeViewportDescription =
        "Resize the viewport to check how the page lays out at another screen size, e.g. 1440x900 desktop, 768x1024 tablet, 390x844 phone. It stays at that size until resized again. The result shows the screen at the new size; take a screenshot to check the layout itself (overflow, overlap, clipped or hidden content).";

    private static readonly ModelTool ResizeViewport = Tool(
        ResizeViewportName,
        ResizeViewportDescription,
        Parse(
            $$"""
            {
              "type": "object",
              "properties": {
                "width": { "type": "integer", "minimum": {{Geometry.ViewportLimits.Min}}, "maximum": {{Geometry.ViewportLimits.Max}}, "description": "Viewport width in CSS pixels." },
                "height": { "type": "integer", "minimum": {{Geometry.ViewportLimits.Min}}, "maximum": {{Geometry.ViewportLimits.Max}}, "description": "Viewport height in CSS pixels." }
              },
              "required": ["width", "height"]
            }
            """
        )
    );

    /// <summary>Upstream's <c>switch_tab</c> tool (<c>agent/primitives.ts</c>), offered where the engine can show another tab.</summary>
    internal const string SwitchTabName = "switch_tab";

    internal const string SwitchTabDescription =
        "Show another open tab. When more than one tab is open, the screen header says which tab you are on and how many there are, numbered from 1 in the order they opened. A tab the app opens stays in the background until you switch to it.";

    /// <summary>Upstream's <c>close_tab</c> tool (<c>agent/primitives.ts</c>), offered where the engine can close a tab.</summary>
    internal const string CloseTabName = "close_tab";

    internal const string CloseTabDescription =
        "Close an open tab, numbered as switch_tab counts them. Closing the tab on screen shows the tab that opened it, else the tab shown before it. The last open tab cannot be closed.";

    private static readonly JsonElement TabSchema = Parse(
        """
        {
          "type": "object",
          "properties": {
            "tab": { "type": "integer", "minimum": 1, "description": "The tab number, from 1 in the order the tabs opened." }
          },
          "required": ["tab"]
        }
        """
    );

    private static readonly ModelTool SwitchTab = Tool(SwitchTabName, SwitchTabDescription, TabSchema);

    private static readonly ModelTool CloseTab = Tool(CloseTabName, CloseTabDescription, TabSchema);

    /// <summary>Upstream's <c>dismiss_keyboard</c> tool (<c>agent/primitives.ts</c>), offered where the engine can hide its keyboard.</summary>
    internal const string DismissKeyboardName = "dismiss_keyboard";

    internal const string DismissKeyboardDescription =
        "Hide the on-screen keyboard when it covers what you need to reach.";

    private static readonly ModelTool DismissKeyboard = Tool(
        DismissKeyboardName,
        DismissKeyboardDescription,
        Parse("""{ "type": "object", "properties": {} }""")
    );

    /// <summary>
    /// The pixel fallback of the grammar (upstream's <c>screenshot</c> tool, offered while pixels may reach the model): a masked viewport
    /// screenshot, and from then on one with every action result.
    /// </summary>
    internal const string ScreenshotName = "screenshot";

    private static readonly ModelTool Screenshot = Tool(
        ScreenshotName,
        "Attach a screenshot of the current viewport. Use it when the screen lists too little to act on (a canvas, a map, an image, a game, a system sheet) or contradicts what you expect. "
            + "From then on every action result carries a fresh screenshot too, so you can see what each action did.",
        Parse("""{ "type": "object", "properties": {} }""")
    );

    private const string PngPattern = "\\.[pP][nN][gG]$";

    // With saveScreenshot (upstream's grammarTools option), screenshot also takes an optional PNG path and saves the masked screenshot there.
    private static readonly ModelTool ScreenshotWithPath = Tool(
        ScreenshotName,
        Screenshot.Description
            + " With path, also saves the masked full-resolution screenshot as a PNG file and returns its absolute path.",
        Parse(
            """
            {
              "type": "object",
              "properties": {
                "path": {
                  "type": "string",
                  "pattern": "\\.[pP][nN][gG]$",
                  "description": "PNG file to save it to, inside the project and relative to its root, e.g. \"screenshots/checkout.png\""
                }
              }
            }
            """
        )
    );

    private static readonly JsonElement PointXY = Parse(
        """
        {
          "type": "object",
          "properties": {
            "x": { "type": "number", "description": "x in the latest screenshot, pixels from the left edge" },
            "y": { "type": "number", "description": "y in the latest screenshot, pixels from the top edge" }
          },
          "required": ["x", "y"]
        }
        """
    );

    /// <summary>
    /// Upstream's <c>POINT_TOOLS</c> (<c>agent/primitives.ts</c>): the point verbs that take only a point, one tool each. <c>Bare</c> is the
    /// verb the engine's pointer kind unlocks, <c>Node</c> the node verb the point falls back to, <c>Does</c> what the tool does up to the
    /// clause about a bare point, <c>ById</c> the node verb the last-resort advice names. A point tool is offered with either verb.
    /// </summary>
    private static readonly (
        string Tool,
        ExecutorVerb Bare,
        ExecutorVerb Node,
        string Does,
        string ById
    )[] PointTools =
    [
        (
            "tap_at",
            ExecutorVerb.TapAt,
            ExecutorVerb.Tap,
            "Tap a point in the latest screenshot, given as pixel coordinates in that image (x from the left edge, y from the top edge). Aim for the center of the visible part of the target. The bare point is tapped",
            "tap it by id"
        ),
        (
            "hover_at",
            ExecutorVerb.HoverAt,
            ExecutorVerb.Hover,
            "Move the pointer to a point in the latest screenshot without clicking, for a hover target the screen does not list (a drawn control, a region of an image). The bare point is hovered",
            "hover it by id"
        ),
    ];

    private static readonly ModelTool[] Verbs =
    [
        Tool("tap", "Activate a control.", Target),
        Tool(
            "double_tap",
            "Double-click a control. Use it only when a tap does nothing, such as a label that opens an editor on a double-click.",
            Target
        ),
        Tool("type", "Replace the text in a field.", WithValue(Target, "value")),
        Tool(
            "press",
            "Press a key such as Enter, Escape, or Tab. Omit target to press the focused control. "
                + "Shift with an arrow key extends the selection in a field one step per press, and the screen then shows the selected text as selection=\"...\".",
            Extend(
                WithValue(Target, "key"),
                $$"""{ "times": { "type": "integer", "minimum": 1, "maximum": {{MaxPressTimes}}, "description": "Press the key this many times in this one call, 1 to {{MaxPressTimes}}; default 1. Use more to extend a selection or move a caret several steps at once." } }""",
                "key"
            )
        ),
        Tool("select", "Choose an option in a combobox.", WithValue(Target, "value")),
        Tool(
            "check",
            "Set a checkbox, switch, or radio to a state: checked true (the default) or false. Unlike tap it never flips a control already in that state, so use it whenever the step names the state to end in.",
            Extend(
                Target,
                """{ "checked": { "type": "boolean", "description": "The state to end in; default true" } }"""
            )
        ),
    ];

    /// <summary>
    /// Upstream's <c>type_secret</c> tool (<c>agent/primitives.ts</c>). Offered when the engine can fill: its description lists each secret the
    /// step declared as <c>"name" (purpose)</c>, or, when the caller lists them in its own message (<paramref name="listedByCaller"/>), names
    /// none, so the description stays the same across steps. It takes <c>target</c> and the secret's <c>name</c>, as upstream.
    /// </summary>
    private static ModelTool FillSecret(IReadOnlyList<ExecutorSecret> secrets, bool listedByCaller) =>
        Tool(
            "type_secret",
            "Fill one declared secret into an input by its name; the plaintext never passes through you. A password fills only a password field; a generic-secret fills any editable input. "
                + (
                    listedByCaller
                        ? "The step message lists the secrets it declares."
                        : "Available: "
                            + string.Join(
                                ", ",
                                secrets.Select(secret =>
                                    "\""
                                    + secret.Name
                                    + "\""
                                    + (secret.Purpose is null ? "" : " (" + secret.Purpose + ")")
                                )
                            )
                            + "."
                ),
            WithValue(Target, "name")
        );

    /// <summary>
    /// Upstream's <c>type_param</c> tool (<c>agent/primitives.ts</c>), offered when the step has fresh inputs. It lists their pointers, or,
    /// when the list is empty, sends the agent to the step message, which lists them.
    /// </summary>
    private static ModelTool FillParam(IReadOnlyList<string> inputs) =>
        Tool(
            "type_param",
            "Use this for fresh inputs. Pass the exact JSON Pointer as param without copying its value into type. "
                + (
                    inputs.Count == 0
                        ? "The step message lists the available inputs."
                        : "Available: " + JsonSerializer.Serialize(inputs, JsonDefaults.Options)
                ),
            WithValue(Target, "param")
        );

    private static readonly ModelTool LongPress = Tool(
        "long_press",
        "Press one node and hold: only for a control with a long-press menu or action. Anything else takes tap.",
        Target
    );

    private static readonly ModelTool RightClick = Tool(
        "right_click",
        "Right-click one node to open its context menu, and only for that. The menu items it opens, and every button, link, or field, take tap. "
            + "When nothing opens, the app has no context menu there: look for a menu button or another path instead.",
        Target
    );

    private static readonly ModelTool Hover = Tool(
        "hover",
        "Move the pointer over one node without clicking: opens what reacts to the pointer resting on it, such as a menu, a flyout, a tooltip, or a control revealed on mouse-over. "
            + "The result reports what appeared. In a nested menu, hover each level in turn and then tap the item while it is open.",
        Target
    );

    // The drop target is a second node, named like the first.
    private static readonly ModelTool Drag = Tool(
        "drag",
        "Drag one node and drop it on another: reorder a list, move a card to a column, drop an item into a zone. The result reports what moved.",
        Extend(
            Target,
            """{ "to": { "type": "string", "minLength": 1, "description": "Node id of the drop target" } }""",
            "to"
        )
    );

    /// <summary>
    /// The pointer verbs the grammar adds when the engine declares their locator action kind (<see cref="IEngineSession.ActionKinds"/>), by
    /// upstream's kind name. Upstream's <c>VERBS_BY_ACTION</c>.
    /// </summary>
    internal static readonly IReadOnlyList<(string Kind, ExecutorVerb Verb)> PointerVerbs =
    [
        ("longPress", ExecutorVerb.LongPress),
        ("secondaryTap", ExecutorVerb.SecondaryTap),
        ("hover", ExecutorVerb.Hover),
        ("dragTo", ExecutorVerb.Drag),
    ];

    /// <summary>The tool of each pointer verb, with the locator action kind the engine declares for it.</summary>
    internal static readonly IReadOnlyDictionary<string, string> PointerToolKinds = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["long_press"] = "longPress",
        ["right_click"] = "secondaryTap",
        ["hover"] = "hover",
        ["drag"] = "dragTo",
    };

    /// <summary>
    /// The verbs of <see cref="ExecutorTargetInfo.Verbs"/> that offer each tool, any one of them (the <c>verbs.has(...)</c> at each tool's site in
    /// upstream's <c>createGrammarTools</c> and <c>createPointTools</c>): a tool whose verbs the engine's declarations do not unlock is absent
    /// from the toolset. <c>type</c> and <c>press</c> are also offered by the keyboard alone, without a target.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, ExecutorVerb[]> ToolVerbs = new Dictionary<
        string,
        ExecutorVerb[]
    >(StringComparer.Ordinal)
    {
        ["tap"] = [ExecutorVerb.Tap],
        ["double_tap"] = [ExecutorVerb.DoubleTap],
        ["long_press"] = [ExecutorVerb.LongPress],
        ["right_click"] = [ExecutorVerb.SecondaryTap],
        ["hover"] = [ExecutorVerb.Hover],
        ["drag"] = [ExecutorVerb.Drag],
        ["type"] = [ExecutorVerb.Type, ExecutorVerb.TypeText],
        ["type_param"] = [ExecutorVerb.Type],
        ["type_secret"] = [ExecutorVerb.TypeSecret],
        ["press"] = [ExecutorVerb.Press, ExecutorVerb.PressKey],
        ["select"] = [ExecutorVerb.Select],
        ["check"] = [ExecutorVerb.Check],
        ["tap_at"] = [ExecutorVerb.TapAt, ExecutorVerb.Tap],
        ["hover_at"] = [ExecutorVerb.HoverAt, ExecutorVerb.Hover],
        ["drag_at"] = [ExecutorVerb.DragAt, ExecutorVerb.Drag],
        ["swipe_at"] = [ExecutorVerb.SwipeAt],
        ["type_at"] = [ExecutorVerb.Type, ExecutorVerb.TypeText],
        ["press_at"] = [ExecutorVerb.Press, ExecutorVerb.PressKey],
        ["select_at"] = [ExecutorVerb.Select],
    };

    /// <summary>True when the verbs the engine's declarations unlock offer the tool; a tool outside <see cref="ToolVerbs"/> is not shaped by them.</summary>
    internal static bool OffersVerb(string tool, IReadOnlySet<ExecutorVerb> verbs) =>
        !ToolVerbs.TryGetValue(tool, out var offering) || offering.Any(verbs.Contains);

    // A node verb as the engine's declarations shape it. With a keyboard, a fill with no target types into whatever has focus (upstream's type
    // with typeText), and an engine that declares no fill takes that form alone: no target. The same for press.
    private static ModelTool NodeTool(ModelTool verb, IReadOnlySet<ExecutorVerb> verbs)
    {
        var typeText = verbs.Contains(ExecutorVerb.TypeText);
        return verb.Name switch
        {
            "type" when typeText && !verbs.Contains(ExecutorVerb.Type) => FocusedType(),
            "type" when typeText => EitherType(verbs.Contains(ExecutorVerb.TapAt)),
            "press" when verbs.Contains(ExecutorVerb.PressKey) && !verbs.Contains(ExecutorVerb.Press) => WithoutTarget(
                verb,
                "Press a key such as Enter, Escape, or Tab on whatever has focus. Shift with an arrow key extends the selection in a field one step per press, and the screen then shows the selected text as selection=\"...\"."
            ),
            "press" when verbs.Contains(ExecutorVerb.PressKey) => new ModelTool
            {
                Name = verb.Name,
                Description = verb.Description,
                Parameters = WithOptionalTarget(verb.Parameters),
            },
            _ => verb,
        };
    }

    private static ModelTool WithoutTarget(ModelTool tool, string description)
    {
        var parameters = JsonNode.Parse(tool.Parameters.GetRawText())!.AsObject();
        var properties = parameters["properties"]!.AsObject();
        foreach (var name in Target.GetProperty("properties").EnumerateObject().Select(property => property.Name))
        {
            properties.Remove(name);
        }

        parameters = JsonNode
            .Parse(WithOptionalTarget(JsonSerializer.SerializeToElement(parameters)).GetRawText())!
            .AsObject();

        return new ModelTool
        {
            Name = tool.Name,
            Description = description,
            Parameters = JsonSerializer.SerializeToElement(parameters),
        };
    }

    /// <summary>The <c>modifiers</c> property of a tap-family tool: the keys held while the pointer clicks.</summary>
    internal static JsonObject ModifiersSchema() =>
        new()
        {
            ["type"] = "array",
            ["items"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray([.. KeyModifiers.Names.Select(name => (JsonNode)name)]),
            },
            ["description"] =
                "Keys held while the pointer clicks. A Shift-click extends a selection, a Control-click (Meta on macOS) toggles one item",
        };

    internal const string ReplaceDescription =
        "Select all and delete before typing, for a field that visibly holds text you must remove; default false. Leave it off for an empty field.";

    // Upstream's `replace` description of the type tool on an engine that takes both forms.
    internal static string TargetedReplaceDescription(bool canTapAt) =>
        "Whether to replace existing text before typing. With target, defaults to true (replaces the node's value); set false to tap the target's center by id and insert where the tap places the caret without clearing (omit target to keep the current caret"
        + (canTapAt ? ", or use tap_at then type without target for exact placement" : "")
        + "). Without target, defaults to false (inserts at the caret); set true to select all and delete before typing.";

    // Upstream's `replace` description of the type_at tool.
    private static string PointReplaceDescription(bool canTapAt) =>
        "Whether to replace existing text before typing. On a listed control, defaults to true (replaces its value); set false to tap the control's center by id (not at x, y) and insert where that tap places the caret"
        + (canTapAt ? " (use tap_at then type without target for exact caret placement)" : "")
        + ". On an unlisted point, defaults to false (inserts at the caret); set true to select all and delete before typing.";

    // Upstream's type tool on an engine that types into focus and cannot fill: no target.
    private static ModelTool FocusedType() =>
        WithoutTarget(
            Tool(
                "type",
                "",
                Extend(
                    Target,
                    $$"""{ "value": { "type": "string" }, "replace": { "type": "boolean", "description": "{{ReplaceDescription}}" } }""",
                    "value"
                )
            ),
            "Type a plain-text value into whatever has focus. The value is inserted at the caret; set replace to clear it first. Several fields can be typed in one turn."
        );

    // With a keyboard, a fill with no target types into whatever has focus (upstream's type with typeText): how a field the tree does not
    // list gets its text after a tap_at gave it focus.
    private static ModelTool EitherType(bool canTapAt) =>
        Tool(
            "type",
            "Type a plain-text value into one input node, or into whatever has focus when target is omitted. With target, the value replaces the node's value by default (replace omitted or true); set replace to false to tap the node's center by id and insert where the tap places the caret instead of clearing existing text (in a long or multi-line field the tap may land mid-text; omit target to insert at the current caret"
                + (canTapAt ? ", or call tap_at then type without target for exact placement" : "")
                + "). After tap_at on a field the screen does not list, call type with NO target (not the document or a container id): the value is inserted at the caret of the focused field; set replace to true to clear it first. "
                + "Several fields can be typed in one turn.",
            WithOptionalTarget(
                Extend(
                    Target,
                    new JsonObject
                    {
                        ["value"] = new JsonObject { ["type"] = "string" },
                        ["replace"] = new JsonObject
                        {
                            ["type"] = "boolean",
                            ["description"] = TargetedReplaceDescription(canTapAt),
                        },
                    }.ToJsonString(),
                    "value"
                )
            )
        );

    // The tap family names the keys it holds for the click, on an engine that declares them.
    private static ModelTool HoldingModifiers(ModelTool verb) =>
        verb.Name is "tap" or "double_tap" or "right_click"
            ? new ModelTool
            {
                Name = verb.Name,
                Description = verb.Description + " Pass modifiers to hold keys for the click.",
                Parameters = Closed(
                    Extend(Target, new JsonObject { ["modifiers"] = ModifiersSchema() }.ToJsonString())
                ),
            }
            : verb;

    private static readonly ModelTool Navigate = Tool(
        "navigate",
        "Open a path or URL.",
        Parse("""{ "type": "object", "properties": { "url": { "type": "string" } }, "required": ["url"] }""")
    );

    /// <summary>
    /// Upstream's <c>VERDICT_RULES</c>: the guidance for <see cref="VerdictTool"/>. The tool loop appends it to the instructions of every
    /// executor it builds, so an executor outside the loop gives it to its own model beside the tool.
    /// The tool is <c>complete_step</c>, and it takes an <c>errorCode</c>, as upstream's.
    /// </summary>
    public const string VerdictRules =
        "Finish with complete_step when the step's goal is achieved, or you are certain it cannot be. "
        + "Conclude from the newest screen and changes already in this conversation; never guess success. Observe again before concluding only when the newest result shows work still in progress (a spinner, \"Saving…\", a pending state), or when a press that commits something (a save, a submit, a delete) showed no confirmation. "
        + "complete_step status is passed, failed, or blocked. "
        + "blocked means credentials, the environment, or test setup prevented a verdict, and requires an errorCode.";

    /// <summary>
    /// Upstream's <c>createVerdictTool</c>: the <c>complete_step</c> tool with the closed blocked-code policy, and the verdict it collected. Make a
    /// fresh one for each step: the first accepted verdict is final.
    /// </summary>
    /// <param name="kind">
    /// The step's kind. On <see cref="ExecutorStepKind.Act"/>, <c>ASSERTION_INCONCLUSIVE</c> is dropped from a failed verdict the same
    /// way, since only an assertion can be inconclusive. Omit it to keep every code a failed verdict sends.
    /// </param>
    /// <param name="options">Upstream's <c>VerdictToolOptions</c>: whether the tool offers <c>verify</c>.</param>
    public static VerdictTool CreateVerdictTool(ExecutorStepKind? kind = null, VerdictToolOptions? options = null)
    {
        var withChecks =
            (options?.Checks == true || options?.RecordChecks is not null) && kind != ExecutorStepKind.Assert;
        var schema = withChecks
            ? VerdictSchema(
                ["passed", "failed", "blocked"],
                ModelErrorCodes,
                "Why the step failed or what blocked it. Only with status failed or blocked; a passed step carries none.",
                checks: true
            )
            : Done;
        return new(
            Tool(
                VerdictTool.Name,
                "Conclude the step with the final verdict. passed = the application behaved as required and you verified it. failed = the application did not behave as required. blocked = credentials, environment, or test setup prevented a product verdict; blocked requires errorCode.",
                schema
            ),
            kind,
            options
        );
    }

    /// <summary>
    /// Upstream's <c>createGrammarTools</c>: the built-in agent's action tools for the verbs the step's engine supports, each answering what
    /// changed on screen. Offer them from <see cref="ToolLoopExecutorOptions.Tools"/> beside tools of your own, and begin the executor's
    /// <see cref="ToolLoopExecutorOptions.System"/> with <see cref="DefaultAgent.BaseRules"/>. Every call runs through the step's own actions, so it is
    /// authorized, counted, recorded, and replayed from the cache. The context must be one the runtime opened for a step, as the built-in
    /// agent's is. The screen presenter and the failure causes stay internal, as upstream's do.
    /// </summary>
    public static IReadOnlyList<ToolLoopTool> CreateGrammarTools(
        StepExecutorContext context,
        GrammarToolsOptions? options = null
    ) => GrammarTools(context, null, options);

    /// <summary>
    /// Upstream's <c>createProjectTools</c>: runs the tools from <see cref="AgentTool"/> under a step's accounting, for an executor that offers
    /// them. A tool is offered only on the platforms it declares, and an assertion is offered the tools that read the app and none that change
    /// it. A mutating tool takes an action slot, and failures propagate to the caller. The context must be one the runtime opened for a step.
    /// </summary>
    public static IReadOnlyList<ToolLoopTool> CreateProjectTools(
        StepExecutorContext context,
        IReadOnlyDictionary<string, AgentTool> tools
    ) => CreateProjectTools(context, tools, null);

    internal static IReadOnlyList<ToolLoopTool> CreateProjectTools(
        StepExecutorContext context,
        IReadOnlyDictionary<string, AgentTool> tools,
        GrammarToolsOptions? options
    )
    {
        ArgumentNullException.ThrowIfNull(tools);
        return [.. GrammarTools(context, tools, options).Where(tool => tools.ContainsKey(tool.Definition.Name))];
    }

    // Upstream's grammarTools: createGrammarTools for the package's own callers, which also offer the project's tools.
    internal static IReadOnlyList<ToolLoopTool> GrammarTools(
        StepExecutorContext context,
        IReadOnlyDictionary<string, AgentTool>? tools,
        GrammarToolsOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        var host = context.Host
            ?? throw new InvalidOperationException(
                "The grammar tools drive the context of a step the runtime opened; they cannot run on a context built by hand."
            );
        var asserting = (options?.Kind ?? context.Step.Kind) == ExecutorStepKind.Assert;
        var verifyOnly = options?.VerifyOnly ?? context.VerifyOnly;
        // An assertion or a verify-only replay offers the project tools that read the app, and none that change it
        // (upstream's projectTools).
        var project = tools is null
            ? new Dictionary<string, AgentTool>()
            : tools
                .Where(pair =>
                    pair.Value.AppliesTo(context.Target.Platform) && (!(asserting || verifyOnly) || !pair.Value.Mutates)
                )
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var offered = project.Select(pair => Project(pair.Key, pair.Value)).ToList();
        var guard = options?.Guard;
        var act = new ActTools(
            host.Scope,
            host.Feed,
            DefaultAgent.PresenterFor(context),
            saveScreenshot: options?.SaveScreenshot
        );
        return GrammarToolDefinitions(
                host.Scope.EngineCapabilities,
                offered,
                host.Scope.ActionKinds,
                host.Scope.Target.PointerActions,
                host.Scope.Target.Verbs.Contains("dismissKeyboard"),
                options?.Secrets ?? context.Step.Secrets,
                options?.SecretsListedByCaller == true,
                options?.SaveScreenshot is not null,
                options?.InputParams ?? context.Step.InputParams
            )
            .Where(definition =>
                verifyOnly
                    ? (
                        project.TryGetValue(definition.Name, out var own)
                            ? !own.Mutates
                            : definition.Name is "observe" or ScreenshotName
                    )
                    : !asserting || AssertionOffers(definition.Name, project, context.Step.Vision)
            )
            .Select(definition =>
                MarkWaiting(
                    definition,
                    project,
                    options?.SaveScreenshot is null,
                    MarkRecorded(
                        definition,
                        project.TryGetValue(definition.Name, out var own) && !own.Mutates,
                        async (call, token) =>
                        {
                            // Upstream's schemaTool closes the schema of every grammar tool; a project tool's schema is the author's own.
                            if (!project.ContainsKey(definition.Name) && SchemaTool(definition, call) is { } refusal)
                            {
                                return new ToolLoopResult(refusal, Failed: true, ErrorText: true);
                            }

                            ToolOutcome? outcome = null;
                            async Task<string> Body()
                            {
                                outcome = await act.ExecuteAsync(
                                        call,
                                        context.Actions,
                                        host.Accounting,
                                        project,
                                        token,
                                        context
                                    )
                                    .ConfigureAwait(false);
                                return outcome.Content;
                            }

                            var content = guard is null
                                ? await Body().ConfigureAwait(false)
                                : await guard(Body).ConfigureAwait(false);

                            // A guard that answered in the body's place (the step is concluding) leaves no outcome: a failed call. Text the guard
                            // changed on a body that ran keeps the body's result and its screenshot.
                            return outcome is null
                                ? new ToolLoopResult(content, Failed: true, ErrorText: true)
                                : new ToolLoopResult(content, !outcome.Succeeded, outcome.Pixels, outcome.ErrorText);
                        }
                    )
                )
            )
            .ToList();
    }

    // Grammar tools run as actions and project tools through the budgets: both record their own calls, so the tool is marked with the handler that does.
    private static ToolLoopTool MarkRecorded(
        ModelTool definition,
        bool readOnly,
        Func<ModelToolCall, CancellationToken, Task<ToolLoopResult>> execute
    ) => new(definition, execute) { RecordedByHarness = execute, RunsBeside = readOnly };

    // Only the built-in observe and the plain screenshot just look, so waiting on a save by either is a wait. The screenshot variant that saves
    // a file is not marked, and neither is a project tool under either name.
    private static ToolLoopTool MarkWaiting(
        ModelTool definition,
        IReadOnlyDictionary<string, AgentTool> project,
        bool plainScreenshot,
        ToolLoopTool tool
    ) =>
        !project.ContainsKey(definition.Name)
        && (definition.Name == "observe" || (definition.Name == ScreenshotName && plainScreenshot))
            ? LoopGuards.MarkWaitingTool(tool)
            : tool;

    // An assertion only looks: the read-only tools, the project tools that read, and no screenshot when it asked for the tree alone.
    private static bool AssertionOffers(
        string name,
        IReadOnlyDictionary<string, AgentTool> project,
        VisionMode? vision
    ) =>
        project.ContainsKey(name)
        || (ActionNames.ReadOnlyGrammar.ContainsKey(name) && (name != "screenshot" || vision != VisionMode.Off));

    /// <summary>
    /// Upstream's <c>schemaTool</c>: the schema of a grammar tool and of the verdict tool is closed, so a field it does not declare fails validation and the call never runs.
    /// Returns the refusal the model reads in the call's place (the AI SDK's <c>Invalid input for tool</c> error over a zod <c>unrecognized_keys</c>
    /// issue), or null when the call declares nothing but what the tool does and every declared field has its declared type, one of its enum, and a value, length or size within its declared range, and a string that matches its declared pattern (a required field may not be missing).
    /// </summary>
    internal static string? SchemaTool(ModelTool definition, ModelToolCall call)
    {
        var hasDeclared =
            definition.Parameters.TryGetProperty("properties", out var declared)
            && declared.ValueKind == JsonValueKind.Object;
        // A tool with no fields reads a plain object as {} (upstream's z.preprocess): some models pad a no-input call and resend the
        // refusal until the step budget ends. Anything that is not an object still fails validation.
        if (hasDeclared && !declared.EnumerateObject().Any())
        {
            if (call.Arguments.ValueKind == JsonValueKind.Object)
            {
                return null;
            }

            var received = call.Arguments.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => "null",
                JsonValueKind.Array => "array",
                JsonValueKind.String => "string",
                JsonValueKind.Number => "number",
                _ => "boolean",
            };
            var invalid = JsonSerializer.Serialize(
                new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["expected"] = "object",
                        ["code"] = "invalid_type",
                        ["path"] = Array.Empty<string>(),
                        ["message"] = "Invalid input: expected object, received " + received,
                    },
                }
            );
            return "failed: Invalid input for tool "
                + definition.Name
                + ": Type validation failed: Value: "
                + (call.Arguments.ValueKind == JsonValueKind.Undefined ? "null" : call.Arguments.GetRawText())
                + ".\nError message: "
                + invalid;
        }

        if (call.Arguments.ValueKind != JsonValueKind.Object || !hasDeclared)
        {
            return null;
        }

        var issues = new List<Dictionary<string, object>>();
        var required =
            definition.Parameters.TryGetProperty("required", out var requiredNames)
            && requiredNames.ValueKind == JsonValueKind.Array
                ? requiredNames.EnumerateArray().Select(name => name.GetString()).ToHashSet()
                : [];
        foreach (var field in declared.EnumerateObject())
        {
            if (!call.Arguments.TryGetProperty(field.Name, out var value))
            {
                if (required.Contains(field.Name) && ExpectedType(field.Value) is { } missing)
                {
                    issues.Add(InvalidType(missing, "undefined", [field.Name]));
                }

                continue;
            }

            CheckValue(field.Value, value, [field.Name], issues);
        }

        var keys = call
            .Arguments.EnumerateObject()
            .Select(property => property.Name)
            .Where(name => !declared.TryGetProperty(name, out _))
            .ToList();
        if (keys.Count > 0)
        {
            issues.Add(
                new Dictionary<string, object>
                {
                    ["code"] = "unrecognized_keys",
                    ["keys"] = keys,
                    ["path"] = Array.Empty<string>(),
                    ["message"] =
                        "Unrecognized key"
                        + (keys.Count > 1 ? "s" : "")
                        + ": "
                        + string.Join(", ", keys.Select(key => "\"" + key + "\"")),
                }
            );
        }

        if (issues.Count == 0)
        {
            return null;
        }

        return "failed: Invalid input for tool "
            + definition.Name
            + ": Type validation failed: Value: "
            + call.Arguments.GetRawText()
            + ".\nError message: "
            + JsonSerializer.Serialize(issues);
    }

    private static string? ExpectedType(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object
        && schema.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
            ? type.GetString()
            : null;

    private static bool MatchesType(string expected, JsonElement value) =>
        expected switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "array" => value.ValueKind == JsonValueKind.Array,
            "object" => value.ValueKind == JsonValueKind.Object,
            _ => true,
        };

    private static string ReceivedType(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => "null",
            JsonValueKind.Array => "array",
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.Object => "object",
            _ => "boolean",
        };

    // Upstream's zod checks one field the way its schema declares it: the type first, then the enum, the range of a number, the length of a
    // string and the size of an array (and each element of it). A field of a type the schema does not name is not checked.
    private static void CheckValue(
        JsonElement schema,
        JsonElement value,
        object[] path,
        List<Dictionary<string, object>> issues
    )
    {
        if (ExpectedType(schema) is not { } expected)
        {
            return;
        }

        if (schema.TryGetProperty("enum", out var values) && values.ValueKind == JsonValueKind.Array)
        {
            var options = values.EnumerateArray().ToList();
            if (!options.Any(option => JsonElement.DeepEquals(option, value)))
            {
                var texts = options.Select(option => option.GetRawText()).ToList();
                issues.Add(
                    new Dictionary<string, object>
                    {
                        ["code"] = "invalid_value",
                        ["values"] = options
                            .Select(option => (object)JsonSerializer.Deserialize<object>(option.GetRawText())!)
                            .ToList(),
                        ["path"] = path,
                        ["message"] =
                            texts.Count == 1
                                ? "Invalid input: expected " + texts[0]
                                : "Invalid option: expected one of " + string.Join("|", texts),
                    }
                );
                return;
            }
        }

        if (!MatchesType(expected, value))
        {
            issues.Add(InvalidType(expected, ReceivedType(value), path));
            return;
        }

        switch (expected)
        {
            case "number" or "integer":
                CheckBound(schema, "minimum", value.GetDouble(), path, issues, "number", "number", null);
                CheckBound(schema, "maximum", value.GetDouble(), path, issues, "number", "number", null);
                break;
            case "string":
                var length = value.GetString()!.EnumerateRunes().Count();
                CheckBound(schema, "minLength", length, path, issues, "string", "string", "characters");
                CheckBound(schema, "maxLength", length, path, issues, "string", "string", "characters");
                CheckPattern(schema, value.GetString()!, path, issues);
                break;
            case "array":
                var size = value.GetArrayLength();
                CheckBound(schema, "minItems", size, path, issues, "array", "array", "items");
                CheckBound(schema, "maxItems", size, path, issues, "array", "array", "items");
                if (schema.TryGetProperty("items", out var items))
                {
                    var index = 0;
                    foreach (var element in value.EnumerateArray())
                    {
                        CheckValue(items, element, [.. path, index++], issues);
                    }
                }

                break;
            case "object":
                if (
                    value.ValueKind != JsonValueKind.Object
                    || !schema.TryGetProperty("properties", out var properties)
                    || properties.ValueKind != JsonValueKind.Object
                )
                {
                    break;
                }

                var requiredNames =
                    schema.TryGetProperty("required", out var nestedRequired)
                    && nestedRequired.ValueKind == JsonValueKind.Array
                        ? nestedRequired.EnumerateArray().Select(name => name.GetString()).ToHashSet()
                        : [];
                foreach (var property in properties.EnumerateObject())
                {
                    if (!value.TryGetProperty(property.Name, out var nestedValue))
                    {
                        if (requiredNames.Contains(property.Name) && ExpectedType(property.Value) is { } missing)
                        {
                            issues.Add(InvalidType(missing, "undefined", [.. path, property.Name]));
                        }

                        continue;
                    }

                    CheckValue(property.Value, nestedValue, [.. path, property.Name], issues);
                }

                if (
                    schema.TryGetProperty("additionalProperties", out var additional)
                    && additional.ValueKind == JsonValueKind.False
                )
                {
                    var nestedKeys = value
                        .EnumerateObject()
                        .Select(property => property.Name)
                        .Where(name => !properties.TryGetProperty(name, out _))
                        .ToList();
                    if (nestedKeys.Count > 0)
                    {
                        issues.Add(
                            new Dictionary<string, object>
                            {
                                ["code"] = "unrecognized_keys",
                                ["keys"] = nestedKeys,
                                ["path"] = path,
                                ["message"] =
                                    "Unrecognized key"
                                    + (nestedKeys.Count > 1 ? "s" : "")
                                    + ": "
                                    + string.Join(", ", nestedKeys.Select(key => "\"" + key + "\"")),
                            }
                        );
                    }
                }

                break;
        }
    }

    // Upstream's z.string().regex(/\.png$/i, 'a .png file'): a string that does not match the declared pattern is an invalid_format issue.
    private static void CheckPattern(
        JsonElement schema,
        string value,
        object[] path,
        List<Dictionary<string, object>> issues
    )
    {
        if (
            !schema.TryGetProperty("pattern", out var declared)
            || declared.ValueKind != JsonValueKind.String
            || declared.GetString() is not { } pattern
        )
        {
            return;
        }

        // JavaScript's $ ends the string; .NET's also matches before a trailing newline. An even run of backslashes before it leaves it unescaped.
        var slashes = pattern.Length - 1 - pattern[..^1].TrimEnd('\\').Length;
        var anchored = pattern.EndsWith('$') && slashes % 2 == 0 ? pattern[..^1] + "\\z" : pattern;
        try
        {
            if (Regex.IsMatch(value, anchored, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            {
                return;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            // A pattern .NET cannot read, or that runs too long, is not a refusal the model can act on: skip the check.
            return;
        }

        var png = pattern == PngPattern;
        issues.Add(
            new Dictionary<string, object>
            {
                ["origin"] = "string",
                ["code"] = "invalid_format",
                ["format"] = "regex",
                ["pattern"] = png ? "/\\.png$/i" : "/" + pattern + "/",
                ["path"] = path,
                ["message"] = png ? "a .png file" : "Invalid string: must match pattern /" + pattern + "/",
            }
        );
    }

    private static void CheckBound(
        JsonElement schema,
        string keyword,
        double actual,
        object[] path,
        List<Dictionary<string, object>> issues,
        string origin,
        string noun,
        string? unit
    )
    {
        if (!schema.TryGetProperty(keyword, out var limit) || limit.ValueKind != JsonValueKind.Number)
        {
            return;
        }

        var tooSmall = keyword.StartsWith("min", StringComparison.Ordinal);
        if (tooSmall ? actual >= limit.GetDouble() : actual <= limit.GetDouble())
        {
            return;
        }

        var text = limit.GetRawText();
        var issue = new Dictionary<string, object>
        {
            ["origin"] = origin,
            ["code"] = tooSmall ? "too_small" : "too_big",
            [tooSmall ? "minimum" : "maximum"] = JsonSerializer.Deserialize<object>(text)!,
        };
        if (unit is null)
        {
            issue["inclusive"] = true;
        }

        issue["path"] = path;
        issue["message"] =
            (tooSmall ? "Too small" : "Too big")
            + ": expected "
            + noun
            + (unit is null ? " to be " : " to have ")
            + (tooSmall ? ">=" : "<=")
            + text
            + (unit is null ? "" : " " + unit);
        issues.Add(issue);
    }

    private static Dictionary<string, object> InvalidType(string expected, string received, object[] path) =>
        new()
        {
            ["expected"] = expected == "integer" ? "int" : expected,
            ["code"] = "invalid_type",
            ["path"] = path,
            ["message"] =
                "Invalid input: expected " + (expected == "integer" ? "int" : expected) + ", received " + received,
        };

    /// <summary>
    /// The act tools an engine with these capabilities can honor, without the verdict tool. Scroll and back tools need their capability,
    /// and the pointer verbs (<c>long_press</c>, <c>right_click</c>, <c>hover</c>, <c>drag</c>) the locator action kind the engine declares for them.
    /// </summary>
    internal static IReadOnlyList<ModelTool> GrammarToolDefinitions(
        EngineCapabilities capabilities,
        IReadOnlyList<ModelTool>? project = null,
        IReadOnlyCollection<string>? actionKinds = null,
        IReadOnlyCollection<string>? pointerKinds = null,
        bool dismissKeyboard = false,
        IReadOnlyList<ExecutorSecret>? secrets = null,
        bool secretsListedByCaller = false,
        bool saveScreenshot = false,
        IReadOnlyList<string>? inputParams = null
    ) =>
        GrammarToolDefinitions(
            ActContext.VerbsOf(capabilities, actionKinds, pointerKinds ?? [], dismissKeyboard),
            capabilities.HasFlag(EngineCapabilities.TapModifiers),
            actionKinds,
            project,
            secrets,
            secretsListedByCaller,
            saveScreenshot,
            inputParams
        );

    /// <summary>The same over the verbs the engine's declarations unlock (upstream's <c>verbs</c> of <c>createGrammarTools</c>): each tool is shaped by them.</summary>
    internal static IReadOnlyList<ModelTool> GrammarToolDefinitions(
        IReadOnlySet<ExecutorVerb> verbs,
        bool tapModifiers = false,
        IReadOnlyCollection<string>? actionKinds = null,
        IReadOnlyList<ModelTool>? project = null,
        IReadOnlyList<ExecutorSecret>? secrets = null,
        bool secretsListedByCaller = false,
        bool saveScreenshot = false,
        IReadOnlyList<string>? inputParams = null
    )
    {
        var tools = new List<ModelTool> { Observe };
        var pointer = new List<ModelTool>();
        foreach (var (name, kind) in PointerToolKinds)
        {
            if (actionKinds?.Contains(kind) == true)
            {
                pointer.Add(
                    name switch
                    {
                        "long_press" => LongPress,
                        "right_click" => RightClick,
                        "hover" => Hover,
                        _ => Drag,
                    }
                );
            }
        }

        var keyboard = verbs.Contains(ExecutorVerb.TypeText) || verbs.Contains(ExecutorVerb.PressKey);
        var grammar = Verbs.Where(verb => OffersVerb(verb.Name, verbs)).Select(verb => NodeTool(verb, verbs)).ToList();
        // Offered only when the engine can fill, and otherwise only when the step declared secrets: an empty vocabulary is better than a tool the
        // model can only be rejected on. A caller that lists the secrets itself takes the refusal for a tool set that stays the same across steps.
        if (verbs.Contains(ExecutorVerb.TypeSecret) && (secretsListedByCaller || secrets is { Count: > 0 }))
        {
            grammar.Insert(
                grammar.FindIndex(verb => verb.Name == "type") + 1,
                FillSecret(secrets ?? [], secretsListedByCaller)
            );
        }

        // Upstream offers type_param when the step has fresh inputs, after type and type_secret.
        if (inputParams is not null && verbs.Contains(ExecutorVerb.Type))
        {
            var after = grammar.FindIndex(verb => verb.Name == "type_secret");
            grammar.Insert(
                (after >= 0 ? after : grammar.FindIndex(verb => verb.Name == "type")) + 1,
                FillParam(inputParams)
            );
        }

        tools.AddRange(tapModifiers ? grammar.Concat(pointer).Select(HoldingModifiers) : [.. grammar, .. pointer]);
        if (verbs.Contains(ExecutorVerb.Upload))
        {
            tools.Add(Upload);
        }

        if (verbs.Contains(ExecutorVerb.ScrollTo) || verbs.Contains(ExecutorVerb.ScrollUntil))
        {
            tools.Add(ScrollToTool(verbs.Contains(ExecutorVerb.ScrollTo), verbs.Contains(ExecutorVerb.ScrollUntil)));
        }

        // Node-targeted scrolling rides a tap; without it only the viewport scrolls.
        if (verbs.Contains(ExecutorVerb.Scroll))
        {
            tools.Add(ScrollTool(verbs.Contains(ExecutorVerb.Tap)));
        }

        if (verbs.Contains(ExecutorVerb.Navigate))
        {
            tools.Add(Navigate);
        }

        if (verbs.Contains(ExecutorVerb.Back))
        {
            tools.Add(Back);
        }

        if (verbs.Contains(ExecutorVerb.Resize))
        {
            tools.Add(ResizeViewport);
        }

        if (verbs.Contains(ExecutorVerb.SwitchTab))
        {
            tools.Add(SwitchTab);
        }

        if (verbs.Contains(ExecutorVerb.CloseTab))
        {
            tools.Add(CloseTab);
        }

        // Upstream offers dismiss_keyboard with the dismissKeyboard verb, which an engine with a keyboard that can be hidden lists.
        if (verbs.Contains(ExecutorVerb.DismissKeyboard))
        {
            tools.Add(DismissKeyboard);
        }

        tools.Add(saveScreenshot ? ScreenshotWithPath : Screenshot);
        tools.AddRange(CreatePointTools(verbs, keyboard));
        if (project is not null)
        {
            tools.AddRange(project);
        }

        return tools;
    }

    /// <summary>
    /// Upstream's <c>createPointTools</c>: the point-addressed fallback verbs, each taking a point in the latest screenshot for a target the
    /// tree does not list. <paramref name="verbs"/> are the verbs the engine's declarations unlock (<see cref="ActContext.VerbsOf"/>): a point
    /// verb is offered with its own pointer kind or with its node verb, and without the pointer kind says its bare point cannot be taken.
    /// <c>type_at</c> and <c>press_at</c> are offered with the keyboard too, <c>select_at</c> with <c>select</c>. With a
    /// <paramref name="keyboard"/>, <c>type_at</c> and <c>press_at</c> on a point on nothing listed tap it to focus it and go through the keyboard.
    /// </summary>
    private static List<ModelTool> CreatePointTools(IReadOnlySet<ExecutorVerb> verbs, bool keyboard)
    {
        var tools = new List<ModelTool>();
        foreach (var (tool, bareVerb, nodeVerb, does, byId) in PointTools)
        {
            var bare = verbs.Contains(bareVerb);
            if (!bare && !verbs.Contains(nodeVerb))
            {
                continue;
            }

            tools.Add(
                Tool(
                    tool,
                    does
                        + (bare ? "." : ", which this engine cannot do: the point must land on a listed control.")
                        + " Last resort: when the screen lists the target, "
                        + byId
                        + "."
                        + (
                            tool == "tap_at" && bare && verbs.Contains(ExecutorVerb.DismissKeyboard)
                                ? " If the keyboard blocks the tap by id and you cannot dismiss it or scroll the target clear, tap an exposed part only if you can clearly see it in a fresh screenshot."
                                : ""
                        ),
                    PointXY
                )
            );
        }

        var bareDrag = verbs.Contains(ExecutorVerb.DragAt);
        if (bareDrag || verbs.Contains(ExecutorVerb.Drag))
        {
            tools.Add(
                Tool(
                    "drag_at",
                    "Drag from one point in the latest screenshot to another, for a drag the screen does not list: a shape on a canvas, a pin on a map, a card dropped on an empty spot. Both points are pixel coordinates in that image (x from the left edge, y from the top edge). Start on the center of what you drag. The bare points are dragged"
                        + (
                            bareDrag
                                ? "."
                                : ", which this engine cannot do: the points must land on two different listed controls."
                        )
                        + " Last resort: when the screen lists what you drag and where it goes, use drag by id.",
                    Extend(
                        PointXY,
                        """
                        {
                          "to_x": { "type": "number", "description": "x of the drop point in the latest screenshot, pixels from the left edge" },
                          "to_y": { "type": "number", "description": "y of the drop point in the latest screenshot, pixels from the top edge" }
                        }
                        """,
                        "x",
                        "y",
                        "to_x",
                        "to_y"
                    )
                )
            );
        }

        // On a document platform a swipe along a path is the pointer drag drag_at already sends, so only an engine without the bare drag gets the tool.
        if (verbs.Contains(ExecutorVerb.SwipeAt) && !bareDrag)
        {
            tools.Add(
                Tool(
                    "swipe_at",
                    "Swipe a finger from one point in the latest screenshot to another, e.g. to reveal a row action (swipe the row far left), move a card, or dismiss a sheet. Both points are pixel coordinates in that image (x from the left edge, y from the top edge). To move through a list, use scroll.",
                    Extend(
                        PointXY,
                        """
                        {
                          "to_x": { "type": "number", "description": "x of the point the swipe ends on in the latest screenshot, pixels from the left edge" },
                          "to_y": { "type": "number", "description": "y of the point the swipe ends on in the latest screenshot, pixels from the top edge" }
                        }
                        """,
                        "x",
                        "y",
                        "to_x",
                        "to_y"
                    )
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.Type) || keyboard)
        {
            var canTapAt = verbs.Contains(ExecutorVerb.TapAt);
            tools.Add(
                Tool(
                    "type_at",
                    keyboard
                        ? "Type a plain-text value into the field at a point in the latest screenshot, for a field the screen does not list. A listed input under the point is acted on by id, replacing its value unless replace is false (which taps the control's center by id and inserts through the keyboard"
                            + (
                                canTapAt
                                    ? "; use tap_at then type without target to place the caret at an exact point"
                                    : ""
                            )
                            + "). Anything else is tapped at the point to focus it and typed into through the keyboard, inserting at the caret unless replace is set. Last resort: when the screen lists the field, type by id."
                        : "Type a plain-text value into the input at a point in the latest screenshot, replacing its value. Aim at the field itself; a point on nothing listed fails. Last resort: when the screen lists the field, type by id.",
                    keyboard
                        ? Extend(
                            PointXY,
                            new JsonObject
                            {
                                ["value"] = new JsonObject { ["type"] = "string" },
                                ["replace"] = new JsonObject
                                {
                                    ["type"] = "boolean",
                                    ["description"] = PointReplaceDescription(canTapAt),
                                },
                            }.ToJsonString(),
                            "x",
                            "y",
                            "value"
                        )
                        : Extend(PointXY, """{ "value": { "type": "string" } }""", "x", "y", "value")
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.Press) || verbs.Contains(ExecutorVerb.PressKey))
        {
            tools.Add(
                Tool(
                    "press_at",
                    "Send one key (e.g. \"Enter\", \"Escape\", \"Tab\") to the control at a point in the latest screenshot, for a control the screen does not list."
                        + (
                            keyboard
                                ? " A listed control under the point gets the key by id; anything else is tapped to focus it and the key goes through the keyboard."
                                : ""
                        )
                        + " Last resort: when the screen lists the control, press by id.",
                    Extend(
                        PointXY,
                        """{ "key": { "type": "string", "minLength": 1, "maxLength": 64 } }""",
                        "x",
                        "y",
                        "key"
                    )
                )
            );
        }

        if (verbs.Contains(ExecutorVerb.Select))
        {
            tools.Add(
                Tool(
                    "select_at",
                    "Pick one option, by its visible label, from the select-like control at a point in the latest screenshot. Last resort: when the screen lists the select, use select by id.",
                    Extend(PointXY, """{ "value": { "type": "string", "minLength": 1 } }""", "x", "y", "value")
                )
            );
        }

        return tools;
    }

    /// <summary>
    /// The tools the harness adds beside the grammar, each where it adds them: <c>report_finding</c> under <c>e2e explore</c>, and
    /// <c>locate</c>, <c>test_lines</c>, <c>start_recording</c>, and <c>stop_recording</c> under an e2e mcp session (the session
    /// catalog, <c>SessionCatalog.Create</c>; <c>run_code</c> is reserved, and the port has no tool of that name). A project tool named like one would be
    /// replaced there, so the name is refused. Upstream's <c>HARNESS_TOOL_NAMES</c>; the port's other harness tool, <c>complete_step</c>,
    /// is reserved with the grammar's names.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> HarnessToolNames = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["complete_step"] = "every agent step",
        [ExploreExecutor.FindingToolName] = "e2e explore",
        ["locate"] = ActionNames.McpSessionSurface,
        ["run_code"] = ActionNames.McpSessionSurface,
        ["test_lines"] = ActionNames.McpSessionSurface,
        ["start_recording"] = ActionNames.McpSessionSurface,
        ["stop_recording"] = ActionNames.McpSessionSurface,
    };

    /// <summary>True when <paramref name="name"/> is a tool the agent offers itself, whatever the engine.</summary>
    internal static bool IsReserved(string name) =>
        GrammarToolDefinitions(
                EngineCapabilities.Scroll
                    | EngineCapabilities.History
                    | EngineCapabilities.Resize
                    | EngineCapabilities.SwitchTab
                    | EngineCapabilities.CloseTab
                    | EngineCapabilities.Upload
                    | EngineCapabilities.Keyboard,
                null,
                EngineActionKinds.Locator,
                ["tap", "hover", "dragTo"],
                dismissKeyboard: true,
                secrets: [new ExecutorSecret("secret", "password")],
                inputParams: []
            )
            .Any(tool => string.Equals(tool.Name, name, StringComparison.Ordinal));

    /// <summary>The model's view of a project tool: its name, description, and input schema.</summary>
    internal static ModelTool Project(string name, AgentTool tool) =>
        Open(
            name,
            tool.Description,
            ToolDefinitions.SchemaOf(tool.InputSchema, $"the input schema of tool {JsonSerializer.Serialize(name)}")
        );

    // Upstream's schemaTool: the schema of every grammar tool and of the verdict tool is closed, so a provider receives
    // additionalProperties: false and refuses a field the tool does not declare.
    private static ModelTool Tool(string name, string description, JsonElement parameters) =>
        Open(name, description, Closed(parameters));

    // A tool whose schema is not the grammar's to close: a project tool's is the author's own.
    private static ModelTool Open(string name, string description, JsonElement parameters)
    {
        return new ModelTool
        {
            Name = name,
            Description = description,
            Parameters = parameters,
        };
    }

    private static JsonElement Closed(JsonElement schema)
    {
        if (JsonNode.Parse(schema.GetRawText()) is not JsonObject root || root.ContainsKey("additionalProperties"))
        {
            return schema;
        }

        root["additionalProperties"] = false;
        return JsonSerializer.SerializeToElement(root);
    }

    private static JsonElement VerdictSchema(
        string[] statuses,
        string[] codes,
        string? codeDescription = null,
        bool checks = false
    )
    {
        var codeProperty = new JsonObject
        {
            ["type"] = "string",
            ["enum"] = new JsonArray([.. codes.Select(code => (JsonNode)JsonValue.Create(code)!)]),
        };
        if (codeDescription is not null)
        {
            codeProperty["description"] = codeDescription;
        }

        var properties = new JsonObject
        {
            ["status"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray([.. statuses.Select(status => (JsonNode)JsonValue.Create(status)!)]),
            },
            ["summary"] = new JsonObject
            {
                ["type"] = "string",
                ["minLength"] = 1,
                ["maxLength"] = MaxVerdictSummaryChars,
                ["description"] =
                    "One to three sentences for the next step: what you did, what the screen shows now, and any value it will need (a name or id you created, a message you saw). No page narration; under 400 characters.",
            },
            ["errorCode"] = codeProperty,
        };
        if (checks)
        {
            properties["verify"] = VerifySchema();
        }

        return JsonSerializer.SerializeToElement(
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = new JsonArray("status", "summary"),
            }
        );
    }

    private static JsonElement WithValue(JsonElement target, string property)
    {
        using var document = JsonDocument.Parse(target.GetRawText());
        var properties = new Dictionary<string, object?>();
        foreach (var item in document.RootElement.GetProperty("properties").EnumerateObject())
        {
            properties[item.Name] = JsonSerializer.Deserialize<object>(item.Value.GetRawText());
        }

        properties[property] = new Dictionary<string, string> { ["type"] = "string" };
        return JsonSerializer.SerializeToElement(
            new Dictionary<string, object?>
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = BaseRequired(target).Append(property).ToArray(),
            }
        );
    }

    private static JsonElement Extend(JsonElement target, string properties, params string[] required)
    {
        var merged = new Dictionary<string, object?>();
        foreach (var item in target.GetProperty("properties").EnumerateObject())
        {
            merged[item.Name] = item.Value.Clone();
        }

        foreach (var item in Parse(properties).EnumerateObject())
        {
            merged[item.Name] = item.Value.Clone();
        }

        var schema = new Dictionary<string, object?> { ["type"] = "object", ["properties"] = merged };
        var all = BaseRequired(target).Concat(required).Distinct(StringComparer.Ordinal).ToArray();
        if (all.Length > 0)
        {
            schema["required"] = all;
        }

        return JsonSerializer.SerializeToElement(schema);
    }

    private static IEnumerable<string> BaseRequired(JsonElement schema) =>
        schema.TryGetProperty("required", out var required)
            ? required.EnumerateArray().Select(item => item.GetString()!)
            : [];

    // Upstream's `target.optional()`: the node is named, or the call acts on the viewport or whatever has focus.
    private static JsonElement WithOptionalTarget(JsonElement schema)
    {
        var parameters = JsonNode.Parse(schema.GetRawText())!.AsObject();
        if (parameters["required"] is JsonArray required)
        {
            var kept = required
                .Where(item => item?.GetValue<string>() != "target")
                .Select(item => item!.DeepClone())
                .ToArray();
            if (kept.Length == 0)
            {
                parameters.Remove("required");
            }
            else
            {
                parameters["required"] = new JsonArray(kept);
            }
        }

        return JsonSerializer.SerializeToElement(parameters);
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

/// <summary>What <see cref="AgentTools.CreateGrammarTools"/> runs a tool body under (upstream's <c>GrammarToolOptions</c>).</summary>
public sealed class GrammarToolsOptions
{
    /// <summary>
    /// Wraps every tool body. By default the body runs as it is, so a hard stop of the step (budget, timeout, cancel) propagates out of the
    /// tool, where the tool loop ends the step. Pass <c>body =&gt; helpers.GuardAsync(body)</c> to run each under the loop's policy instead,
    /// or your own wrapper. Upstream's is generic over the body's result; the port's bodies answer the text the model reads.
    /// </summary>
    public Func<Func<Task<string>>, Task<string>>? Guard { get; init; }

    /// <summary>
    /// The kind of step to offer tools for, when it is not the context's own: an assertion offers only the tools that read the app (upstream's
    /// <c>grammarTools</c> filters on <c>context.step.kind</c>; a session that lists its tools once for steps of both kinds builds the contexts with
    /// <c>Object.create</c>, which the port has no counterpart of). .NET-only.
    /// </summary>
    internal ExecutorStepKind? Kind { get; init; }

    /// <summary>
    /// Whether to offer the tools of a verify-only step, when it is not the context's own: an ACP session lists its tools once, the widest set,
    /// even from a first step that only verifies (upstream's <c>widestStep</c> builds that context with <c>Object.create</c>, which the port has
    /// no counterpart of). .NET-only.
    /// </summary>
    internal bool? VerifyOnly { get; init; }

    /// <summary>
    /// The secrets to offer <c>type_secret</c> for, in place of the context's own: the session of an ACP agent lists the widest toolset once
    /// (upstream's <c>listing</c> builds a context with a secret by <c>Object.create</c>, which the port has no counterpart of). .NET-only.
    /// </summary>
    internal IReadOnlyList<ExecutorSecret>? Secrets { get; init; }

    /// <summary>
    /// The inputs to offer <c>type_param</c> for, in place of the context's own: empty on the widest toolset an ACP session lists, as
    /// upstream's <c>widestStep</c>. .NET-only.
    /// </summary>
    internal IReadOnlyList<string>? InputParams { get; init; }

    /// <summary>
    /// Offers <c>type_secret</c> on every step the surface can fill a secret on, with a description that names no secret, so every act step of
    /// a target sends the same tools and a provider's prompt cache serves them. The caller lists the step's secrets in its own message; a call
    /// on a step that declares none fails like any undeclared name. Without it the tool is offered only to a step that declares secrets, and its
    /// description names them. Upstream's <c>secretsListedByCaller</c> (<c>GrammarToolSetup</c>, which the public grammar does not take).
    /// </summary>
    internal bool SecretsListedByCaller { get; init; }

    /// <summary>
    /// Saves a screenshot to a file, given as the caller wrote it, and returns the absolute path. With it, <c>screenshot</c> takes an optional
    /// <c>path</c>; <c>e2e mcp</c> sets it, the testing agent does not. Upstream's <c>saveScreenshot</c> (<c>GrammarToolSetup</c>, which the public
    /// grammar does not take); the port's takes the call's token too.
    /// </summary>
    internal Func<string, CancellationToken, Task<string>>? SaveScreenshot { get; init; }
}

/// <summary>Upstream's <c>VerdictToolOptions</c>: whether the conclusion tool offers <c>verify</c> beside the verdict.</summary>
public sealed class VerdictToolOptions
{
    /// <summary>Offers <c>verify</c>, validating each proposal with <c>readChecks</c> (upstream's <c>checks: true</c>).</summary>
    public bool Checks { get; init; }

    /// <summary>
    /// Offers <c>verify</c>, turning each proposal into durable checks with this callback (upstream's function form of
    /// <c>checks</c>). The session supplies it when recording.
    /// </summary>
    public RecordChecksDelegate? RecordChecks { get; init; }
}

/// <summary>
/// Upstream's <c>VerdictTool</c>: the conclusion tool, the policy that accepts or refuses the verdict a call carries, and the verdict it
/// collected. Made by <see cref="AgentTools.CreateVerdictTool"/>; the tool loop adds one to every vocabulary, so an executor of its own that
/// drives a model outside the loop is the only caller of <see cref="Execute"/>.
/// </summary>
public sealed class VerdictTool
{
    private readonly Lock _gate = new();
    private StepVerdict? _verdict;

    private readonly ExecutorStepKind? _kind;

    private readonly VerdictToolOptions? _options;

    internal VerdictTool(ModelTool tool, ExecutorStepKind? kind = null, VerdictToolOptions? options = null)
    {
        Tool = tool;
        _kind = kind;
        _options = options;
    }

    /// <summary>The name the model calls to end a step.</summary>
    public const string Name = "complete_step";

    /// <summary>The <c>complete_step</c> tool; offer it beside the grammar tools.</summary>
    public ModelTool Tool { get; }

    /// <summary>The verdict once the model called the tool with an accepted one. Upstream's <c>verdict()</c>.</summary>
    public StepVerdict? Verdict => _verdict;

    /// <summary>True once a verdict landed. Upstream's <c>concluded()</c>.</summary>
    public bool Concluded => _verdict is not null;

    /// <summary>
    /// Runs one call of the tool and answers what the model reads. The first accepted verdict is final. A code sent beside <c>passed</c> is
    /// dropped and the answer says so, never refused.
    /// </summary>
    public ToolLoopResult Execute(ModelToolCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var outcome = Decide(call);
        lock (_gate)
        {
            if (_verdict is not null)
            {
                return new ToolLoopResult("The step already concluded.");
            }

            if (!outcome.Done)
            {
                return new ToolLoopResult(outcome.Content, Failed: true, ErrorText: outcome.ErrorText);
            }

            _verdict = new StepVerdict(
                outcome.Status switch
                {
                    "passed" => StepVerdictStatus.Passed,
                    "blocked" => StepVerdictStatus.Blocked,
                    _ => StepVerdictStatus.Failed,
                },
                outcome.Summary ?? "",
                outcome.Code,
                outcome.Verify
            );
        }

        return new ToolLoopResult(outcome.Content);
    }

    // The model picks only from a closed set of codes, and the runtime assigns the rest. Stateless: the loop reads the outcome itself.
    internal ToolOutcome Decide(ModelToolCall call)
    {
        // The verdict tool's schema is closed too (upstream's schemaTool): a field it does not declare refuses the call.
        if (AgentTools.SchemaTool(Tool, call) is { } refusal)
        {
            return new ToolOutcome
            {
                Content = refusal,
                Succeeded = false,
                ErrorText = true,
            };
        }

        var status = Args.String(call.Arguments, "status");
        if (status is not ("passed" or "failed" or "blocked"))
        {
            return ToolOutcome.Reject("complete_step status must be passed, failed, or blocked.");
        }

        // Upstream's schema (summary: z.string().min(1).max(2000)) turns an empty or oversized summary back to the model.
        var summary = Args.String(call.Arguments, "summary");
        if (string.IsNullOrWhiteSpace(summary) || summary.Length > AgentTools.MaxVerdictSummaryChars)
        {
            return ToolOutcome.Reject(
                "complete_step summary must be a non-empty string of at most "
                    + AgentTools.MaxVerdictSummaryChars.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " characters: what you did and what the screen shows now."
            );
        }

        var code = Args.String(call.Arguments, "errorCode");
        // Upstream's schema makes errorCode an enum, so the note names only a code from the closed set; any other code is ignored without being echoed.
        var assertionOnly =
            _kind == ExecutorStepKind.Act
            && string.Equals(code, "ASSERTION_INCONCLUSIVE", StringComparison.Ordinal)
            && !string.Equals(status, "passed", StringComparison.Ordinal);
        var dropped =
            string.Equals(status, "passed", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(code)
                ? (AgentTools.ModelErrorCodes.Contains(code) ? code : "")
            : assertionOnly ? code
            : null;
        if (
            string.Equals(status, "passed", StringComparison.Ordinal)
            || assertionOnly
            || !AgentTools.ModelErrorCodes.Contains(code)
        )
        {
            code = null;
        }

        if (string.Equals(status, "blocked", StringComparison.Ordinal) && !AgentTools.BlockableCodes.Contains(code))
        {
            return ToolOutcome.Reject(
                "a blocked verdict requires errorCode naming what blocked you (one of "
                    + string.Join(", ", AgentTools.BlockableCodes)
                    + "). "
                    + "If the application itself misbehaved, use status failed instead."
            );
        }

        var withChecks =
            (_options?.Checks == true || _options?.RecordChecks is not null) && _kind != ExecutorStepKind.Assert;
        ReplayCheckDecision decision = new(null);
        if (withChecks && string.Equals(status, "passed", StringComparison.Ordinal))
        {
            JsonNode? proposal = null;
            if (
                call.Arguments.ValueKind == JsonValueKind.Object
                && call.Arguments.TryGetProperty("verify", out var verify)
                && verify.ValueKind != JsonValueKind.Undefined
            )
            {
                proposal = JsonNode.Parse(verify.GetRawText());
            }

            decision =
                proposal is not null && _options?.RecordChecks is { } recordChecks
                    ? recordChecks(proposal)
                    : new ReplayCheckDecision(proposal is null ? null : Checks.ReadChecks(proposal));
        }

        if (decision.Rejection is { } rejection)
        {
            return ToolOutcome.Reject(
                "Rejected: "
                    + rejection
                    + ". Do not repeat the action. Observe again, correct verify, or fail the step if the outcome is wrong. If successful but unverifiable, omit verify to finish uncached."
            );
        }

        var uncheckedStep =
            withChecks && string.Equals(status, "passed", StringComparison.Ordinal) && decision.Checks is null;
        return ToolOutcome.Finish(status, summary, code, dropped, assertionOnly, decision.Checks, uncheckedStep);
    }
}

internal static class Args
{
    public static string? String(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (
                string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.String
            )
            {
                return property.Value.GetString();
            }
        }

        return null;
    }

    /// <summary>A finite number argument, or null when it is absent or not a number.</summary>
    public static double? Number(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (
                string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.Number
                && property.Value.TryGetDouble(out var number)
                && double.IsFinite(number)
            )
            {
                return number;
            }
        }

        return null;
    }

    /// <summary>A boolean argument, or null when it is absent or not a boolean.</summary>
    public static bool? Bool(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (
                string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
            )
            {
                return property.Value.GetBoolean();
            }
        }

        return null;
    }

    public static int? Int(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var number))
            {
                return number;
            }

            if (
                property.Value.ValueKind == JsonValueKind.String
                && int.TryParse(
                    property.Value.GetString(),
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out number
                )
            )
            {
                return number;
            }
        }

        return null;
    }
}
