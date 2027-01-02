// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Cli.SessionTools;

/// <summary>One credential as a test line names it: the name <c>Credentials.User</c> takes, its username, and its password secret's name (upstream's <c>TestLineFills.credentials</c>).</summary>
internal sealed record TestLineCredential(string Name, string Username, string Password);

/// <summary>The names a test fills values from, as the config declares them (upstream's <c>TestLineFills</c>).</summary>
internal sealed record TestLineFills(
    IReadOnlyList<TestLineCredential> Credentials,
    IReadOnlyCollection<string> Secrets
);

/// <summary>What a session's test lines need of the session around them. Upstream's <c>TestLineOptions</c>.</summary>
internal sealed class TestLineOptions
{
    /// <summary>The newest observation's tree: the screen the agent's node ids name. Null when nothing was observed yet.</summary>
    public required Func<IReadOnlyList<SemanticNode>?> Newest { get; init; }

    /// <summary>
    /// The tab the newest observation showed, numbered as <c>switch_tab</c> counts them; null with one tab open. Upstream's <c>SessionTestLines.tab</c>, which the
    /// class keeps off each observation it is told of.
    /// </summary>
    public Func<int?>? Tab { get; init; }

    /// <summary>Whether the action targets the test's pinned screen, if the engine addresses screens; null when it does not. Upstream's <c>isPrimary</c>.</summary>
    public Func<CancellationToken, Task<bool?>>? IsPrimary { get; init; }

    /// <summary>
    /// Starts the resolving of the locators tried for one action, which share one look at the live screen when the engine does not
    /// locate. The function it returns lists every node a locator matches; tests count the tries through it.
    /// </summary>
    public required Func<
        Func<LocatorExpression, CancellationToken, Task<IReadOnlyList<SemanticNode>>>
    > Resolve { get; init; }

    /// <summary>The attempt's secret ledger, for what a node says before it goes into a line.</summary>
    public required Func<string, string> Redact { get; init; }

    /// <summary>
    /// A point in the latest screenshot's pixels, as the point tools take it, in the viewport pixels a hit test takes; null before
    /// the session's first screenshot, when a point tool does nothing. Upstream's <c>pointOf</c>.
    /// </summary>
    public Func<double, double, Point?>? PointOf { get; init; }

    /// <summary>What the newest observation lists at a viewport point, through the step's own hit test. Upstream's <c>context.actions.hitTest</c>.</summary>
    public Func<Point, CancellationToken, Task<PointHit>>? HitTest { get; init; }

    /// <summary>The verbs the session's engine takes: <c>back</c> and the bare-point verbs <c>tapAt</c>, <c>hoverAt</c>, <c>dragAt</c>, and <c>swipeAt</c> decide which lines a test can have (upstream's <c>target.verbs</c>).</summary>
    public IReadOnlySet<ExecutorVerb>? Verbs { get; init; }

    /// <summary>The app's base URL, which a navigation line is made relative to.</summary>
    public Uri? AppBase { get; init; }

    /// <summary>The configured credentials and secrets a fill is written with (upstream's <c>fills</c>).</summary>
    public TestLineFills? Fills { get; init; }

    /// <summary>The full name of the test the session ran before it went live: the lines carry on from where it stopped. Upstream's <c>testRan</c> (<c>file:line</c> there).</summary>
    public string? TestRan { get; init; }

    /// <summary>Whether the session's agent has a model or custom executor, so tests can call <c>Agent.ActAsync</c>. Upstream's <c>hasAgent</c>.</summary>
    public bool? HasAgent { get; init; }

    /// <summary>Which gateway serves the session, for where the guide pointer directs the reader. Upstream's <c>gateway</c>.</summary>
    public SessionGateway? Gateway { get; init; }
}

/// <summary>
/// The test line each grammar action of an <c>e2e mcp</c> session answers with: the <c>Screen.*</c> or <c>App.*</c> call that
/// repeats the action in a test, so a coding agent can write the test while it walks the flow instead of calling
/// <c>locate</c> for every control afterwards. The locator comes from the target as the newest observation listed it, read
/// before the action runs, since the action may remove it. It is tried in the order the skill recommends (role and name,
/// label, placeholder, text, then the live node's test id) against the live screen, as <c>locate</c> tries one: a locator that matches the target
/// and nothing else is printed, one that matches its twins too is narrowed (to the nodes that render, under a container, or
/// by position, in that order), and otherwise the result says why there is no line. The point tools print the line of the
/// listed control they act on by id, or <c>Screen.TapAtAsync</c> for a bare tap, and say why there is none otherwise. The
/// session keeps the lines in order, and
/// <c>test_lines</c> returns them as a draft test body or lines that continue a resumed test. Upstream's <c>session-tools/test-lines.ts</c>.
/// </summary>
internal sealed partial class SessionTestLines(TestLineOptions options)
{
    /// <summary>
    /// Locators tried per target before giving up on a line. Upstream spends one engine resolve on each, a whole snapshot on a
    /// device. The port looks once per target, so the bound only keeps a control nothing names from trying every narrowing.
    /// </summary>
    private const int MaxTries = 10;

    /// <summary>Containers tried, nearest first, to narrow a locator that matches the target's twins too.</summary>
    private const int MaxContainers = 3;

    /// <summary>The most matches a probe reads to tell twins apart. Upstream's <c>MAX_READ_MATCHES</c>.</summary>
    private const int MaxReadMatches = 50;

    /// <summary>CSS pixels a match's center may sit outside the target's box and still be the target.</summary>
    private const double BoxSlack = 1;

    /// <summary>The roles <c>GetByRole</c> takes, so a node read as <c>generic</c> never becomes a role query.</summary>
    private static readonly HashSet<string> Roles = new(
        [
            "button",
            "link",
            "textbox",
            "searchbox",
            "combobox",
            "listbox",
            "option",
            "checkbox",
            "radio",
            "radiogroup",
            "switch",
            "slider",
            "spinbutton",
            "progressbar",
            "meter",
            "image",
            "heading",
            "tab",
            "tablist",
            "tabpanel",
            "menu",
            "menubar",
            "menuitem",
            "menuitemcheckbox",
            "menuitemradio",
            "toolbar",
            "tooltip",
            "tree",
            "treeitem",
            "list",
            "listitem",
            "table",
            "grid",
            "row",
            "rowgroup",
            "rowheader",
            "cell",
            "gridcell",
            "columnheader",
            "separator",
            "group",
            "article",
            "figure",
            "form",
            "status",
            "alert",
            "dialog",
            "alertdialog",
            "main",
            "navigation",
            "banner",
            "contentinfo",
            "complementary",
            "region",
        ],
        StringComparer.Ordinal
    );

    /// <summary>The grammar tools that print a line or say why they print none.</summary>
    private static readonly HashSet<string> LineTools = new(
        [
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
            "scroll",
            "scroll_to",
            "navigate",
            "back",
            "resize_viewport",
            "switch_tab",
            "close_tab",
            "dismiss_keyboard",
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

    /// <summary>The locator method each node verb's tool repeats as.</summary>
    private static readonly Dictionary<string, string> NodeMethods = new(StringComparer.Ordinal)
    {
        ["tap"] = "TapAsync",
        ["double_tap"] = "DoubleTapAsync",
        ["long_press"] = "LongPressAsync",
        ["right_click"] = "SecondaryTapAsync",
        ["hover"] = "HoverAsync",
        ["check"] = "CheckAsync",
        ["uncheck"] = "UncheckAsync",
        ["clear"] = "ClearAsync",
    };

    private readonly TestLineOptions _options = options;
    private readonly List<Entry> _entries = [];

    /// <summary>The tools whose results carry a line, so a new grammar verb needs a line or a reason.</summary>
    public static bool HasLine(string tool) => LineTools.Contains(tool);

    /// <summary>Records the session's opening of the app, which a test does with <c>App.OpenAsync()</c>.</summary>
    public void Opened(string? path = null) =>
        _entries.Add(
            new Entry(
                "open_session",
                path is null ? "await App.OpenAsync();" : NavigationLine(path, _options.AppBase),
                null
            )
        );

    /// <summary>A grammar tool that works out its line before the action and adds it to the result after.</summary>
    public CatalogTool Wrap(string name, CatalogTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        if (!LineTools.Contains(name) || tool.Execute is not { } execute)
        {
            return tool;
        }

        return new CatalogTool
        {
            Description = tool.Description,
            InputSchema = tool.InputSchema,
            ToModelOutput = tool.ToModelOutput,
            Execute = async (args, token) =>
            {
                var planned = await PlanAsync(name, args, token).ConfigureAwait(false);
                var plan = await ForActiveScreenAsync(planned, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var output = await execute(args, token).ConfigureAwait(false);
                return output is string text ? Annotate(name, text, plan) : output;
            },
        };
    }

    /// <summary>Check before the action can move focus. A surviving tab can be number one without being the pinned screen.</summary>
    private async Task<LinePlan?> ForActiveScreenAsync(LinePlan? planned, CancellationToken token)
    {
        if (planned is not { Line: not null })
        {
            return planned;
        }

        // Read before the action: it ran on the tab shown then, which a `switch_tab` leaves.
        var tab = _options.Tab?.Invoke();
        try
        {
            var primary = _options.IsPrimary is { } isPrimary ? await isPrimary(token).ConfigureAwait(false) : null;
            if (primary ?? (tab ?? 1) == 1)
            {
                return planned;
            }
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return LinePlan.None("could not confirm which screen was active; check context.screens()");
        }

        return tab switch
        {
            null => LinePlan.None(
                "it ran on another screen, not the test's pinned screen. Find the screen with context.screens()"
            ),
            1 => LinePlan.None(
                "it ran on tab 1, which may not be the test's pinned screen. Find the tab with context.screens()"
            ),
            _ => LinePlan.None(
                "it ran on tab "
                    + tab.Value.ToString(CultureInfo.InvariantCulture)
                    + ", and a test's screen and app stay on the first tab; take that tab from context.screens() and call it on that screen"
            ),
        };
    }

    /// <summary>The read-only <c>test_lines</c> catalog tool.</summary>
    public CatalogTool Tool()
    {
        var guidance = _options.TestRan is not null
            ? "Use these lines to continue the existing test where it stopped. Keep the test's outcome checks together at the end."
            : "Split the draft into tests, one behavior each. Arrange the starting state, act, then check the outcome at the end. A check of a screen the flow later leaves belongs to its own test. Name a locator a test repeats.";
        return new CatalogTool
        {
            Description =
                "The test lines this session's actions printed so far, in order, as a draft test body. They are the Screen.* and App.* calls that repeat each action, with a comment where an action has none. "
                + guidance
                + " See "
                + Guide()
                + ".",
            InputSchema = JsonSerializer.SerializeToElement(
                new
                {
                    type = "object",
                    properties = new { },
                    additionalProperties = false,
                }
            ),
            Execute = (_, _) => Task.FromResult<object?>(Draft()),
        };
    }

    /// <summary>The recorded lines with placement guidance for a fresh draft or a resumed test.</summary>
    public string Draft()
    {
        if (_entries.Count == 0)
        {
            return "No test lines yet. Each action (tap, type, select, check, and the rest) prints the line that repeats it in a test, and this tool returns them in order.";
        }

        var body = _entries.Select(entry => entry.Line ?? "// " + entry.Tool + ": no test line: " + entry.Reason);
        var frameImport = _entries.Any(entry =>
            entry.Line?.Contains(".FrameLocator(", StringComparison.Ordinal) == true
        )
            ? " For ((WindowScreen)Screen).Members<WebScreenMembers>(), add using E2E.Engine;"
            : "";
        var count =
            "in order ("
            + _entries.Count(entry => entry.Line is not null).ToString(CultureInfo.InvariantCulture)
            + " lines):";

        var agentGuidance =
            _options.HasAgent == true
                ? " Prefer Agent.ActAsync for user flows (keep Screen lines for low-level mechanics under test or a sign-in setup). Give the agent the steps for one test goal, and split into calls when a later step needs a known screen state, risks MaxSteps or MaxModelCalls budgets, or needs a middle step boundary. Wait for the intermediate screen state before continuing."
                : "";

        // A session that ran a test, holds only lines from that point onward (upstream's draft).
        var (lead, place) = _options.TestRan is { } ran
            ? (
                "Test lines from this session's actions after test " + ran + " stopped, " + count,
                "Put them in that test where it stopped, in place of the line that failed or after its last step. Keep the test's checks together at its end, with one that checks its outcome. See "
                    + Guide()
                    + "."
                    + frameImport
            )
            : (
                "Draft test body from this session's actions, " + count,
                "Split these lines into tests, one behavior each: its arrange lines, the act under test, then its checks together at the end. Every test needs a check of its outcome; add one where none is here. A check of a screen the flow later leaves belongs to its own test. Name a locator a test uses twice."
                    + agentGuidance
                    + frameImport
                    + " See "
                    + Guide()
                    + "."
            );
        return string.Join('\n', [lead, "", .. body, "", place]);
    }

    /// <summary>Where the session's opening and draft point the reader: the e2e-dotnet skill for the CLI, the guide topic over MCP.</summary>
    private string Guide() =>
        _options.Gateway == SessionGateway.Cli
            ? "the e2e-dotnet skill: " + SessionHints.CliSkillGuide
            : "topic writing-tests, Structure";

    /// <summary>
    /// The queries a node's own fields give, in the order the skill recommends: role and name, then label, placeholder, text,
    /// Upstream's <c>nodeQueries</c>. A test id is not one of them: it is read off the live node the queries reach.
    /// </summary>
    internal static IReadOnlyList<LocateArgs> NodeQueries(SemanticNode node, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(redact);
        var queries = new List<LocateArgs>();
        var name = Clean(node.Name, redact);
        if (name is not null && node.Role is { } role && Roles.Contains(role))
        {
            queries.Add(new LocateArgs { Role = role, Name = name });
        }

        if (name is not null)
        {
            queries.Add(new LocateArgs { Label = name });
        }

        if (Clean(node.Attributes?.GetValueOrDefault("placeholder"), redact) is { } placeholder)
        {
            queries.Add(new LocateArgs { Placeholder = placeholder });
        }

        foreach (var text in new[] { Clean(node.Text, redact), name }.OfType<string>().Distinct(StringComparer.Ordinal))
        {
            queries.Add(new LocateArgs { Text = text });
        }

        return queries;
    }

    /// <summary>
    /// The <c>App.OpenAsync</c> line for a navigation: a URL on the app's origin as its path, so the line holds on the port the
    /// next run gets, the base URL itself as <c>App.OpenAsync()</c>, anything else as given.
    /// </summary>
    internal static string NavigationLine(string url, Uri? appBase)
    {
        if (appBase is not null && Uri.TryCreate(appBase, url, out var resolved))
        {
            if (resolved.AbsoluteUri == appBase.AbsoluteUri)
            {
                return "await App.OpenAsync();";
            }

            if (resolved.GetLeftPart(UriPartial.Authority) == appBase.GetLeftPart(UriPartial.Authority))
            {
                return "await Screen.NavigateAsync("
                    + SessionCatalog.Quote(resolved.PathAndQuery + resolved.Fragment)
                    + ");";
            }
        }

        return "await Screen.NavigateAsync(" + SessionCatalog.Quote(url) + ");";
    }

    /// <summary>Records a performed action's line and puts it after the result's lead; a call that did not act (a point tool before any screenshot) prints and records nothing.</summary>
    private string Annotate(string tool, string text, LinePlan? plan)
    {
        if (plan is null)
        {
            return text;
        }

        // A type whose node took the value through the keyboard has no line, whatever the plan found (upstream's annotate).
        if ((tool is "type" or "type_at") && ActTools.TypedThroughKeyboard(text))
        {
            plan = LinePlan.None(
                "the node is not an input and took the value through the keyboard, which no locator line repeats"
            );
        }

        _entries.Add(new Entry(tool, plan.Line, plan.Reason));
        var note = plan.Line is { } line ? "Test line: " + line : "No test line: " + plan.Reason + ".";
        var cut = text.IndexOf('\n', StringComparison.Ordinal);
        return cut < 0 ? text + "\n" + note : text[..cut] + "\n" + note + text[cut..];
    }

    /// <summary>The line an action will print, worked out before it runs, while its target is still on screen; null for a call that does not act.</summary>
    private async Task<LinePlan?> PlanAsync(string name, JsonElement args, CancellationToken token)
    {
        try
        {
            return await BuildAsync(name, args, token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A line that cannot be worked out is a reason the action still runs with, never a failure of the action.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return LinePlan.None("trying its locator failed: " + TextRules.Normalize(Tools.CodedMessage(cause)));
        }
    }

    private async Task<LinePlan?> BuildAsync(string name, JsonElement args, CancellationToken token)
    {
        var target = Field(args, "target");
        if (NodeMethods.TryGetValue(name, out var method))
        {
            if (
                name is "tap" or "double_tap" or "right_click"
                && args.TryGetProperty("modifiers", out var held)
                && held.ValueKind == JsonValueKind.Array
                && held.GetArrayLength() > 0
            )
            {
                return LinePlan.None("a locator " + name.Replace('_', ' ') + " takes no modifier keys");
            }

            return await OnTargetAsync(target, locator => locator + "." + method + "()", token).ConfigureAwait(false);
        }

        switch (name)
        {
            case "type":
            {
                // A value the ledger rewrites is a secret: the line would fill the placeholder, not the secret.
                var text = Field(args, "text") ?? "";
                if (target is null)
                {
                    return LinePlan.None(
                        "the value went to the focused field; type into a listed node by id for a line"
                    );
                }

                return _options.Redact(text) != text
                    ? LinePlan.None("the text holds a secret value; fill it with type_secret for a line")
                    : await TypedAsync(target, text, args, token).ConfigureAwait(false);
            }

            case "type_secret":
            {
                return SecretExpression(Field(args, "name") ?? "") is { } secret
                    ? await OnTargetAsync(
                            target,
                            locator => locator + ".FillAsync(" + secret + ")",
                            token,
                            ReplayInput.Secret
                        )
                        .ConfigureAwait(false)
                    : LinePlan.None("the secret is neither a credential password nor a config secret");
            }

            case "press":
                if (target is null)
                {
                    return LinePlan.None(
                        "the key went to whatever had focus; press it on a listed node by ref for a line"
                    );
                }

                // A key pressed several times in one call has no one-line equivalent (upstream's press case).
                if (
                    args.ValueKind == JsonValueKind.Object
                    && args.TryGetProperty("times", out var times)
                    && times.ValueKind == JsonValueKind.Number
                    && times.TryGetInt32(out var count)
                    && count > 1
                )
                {
                    return LinePlan.None(
                        "a key pressed several times in one call has no one-line equivalent; press it once per call for lines"
                    );
                }

                return await OnTargetAsync(
                        target,
                        locator => locator + ".PressAsync(" + SessionCatalog.Quote(Field(args, "key") ?? "Enter") + ")",
                        token
                    )
                    .ConfigureAwait(false);
            case "select":
                return await OnTargetAsync(
                        target,
                        locator =>
                            locator + ".SelectOptionAsync(" + SessionCatalog.Quote(Field(args, "value") ?? "") + ")",
                        token
                    )
                    .ConfigureAwait(false);
            case "upload":
            {
                var files = Strings(args, "files");
                if (files.Any(file => file.StartsWith(SampleFiles.SamplePrefix, StringComparison.Ordinal)))
                {
                    return LinePlan.None(
                        "a sample file exists only for the agent; save a file in the project and upload its path for a line"
                    );
                }

                var paths =
                    files.Count == 1
                        ? SessionCatalog.Quote(files[0])
                        : "[" + string.Join(", ", files.Select(SessionCatalog.Quote)) + "]";
                return await OnTargetAsync(
                        target,
                        locator => locator + ".SetInputFilesAsync(" + paths + ")",
                        token,
                        ReplayInput.Upload
                    )
                    .ConfigureAwait(false);
            }
            case "scroll_to":
                return target is not null && Field(args, "text") is null
                    ? await OnTargetAsync(target, locator => locator + ".ScrollIntoViewAsync()", token)
                        .ConfigureAwait(false)
                    : LinePlan.None("scrolling to a text has none; a test action brings its node into view");
            case "scroll":
                return LinePlan.None("a test action brings its node into view itself");
            case "dismiss_keyboard":
                return LinePlan.None("a test hides the keyboard only when it covers the next control");
            case "drag":
                return await DragAsync(target, Field(args, "to"), token).ConfigureAwait(false);
            case "navigate":
                return LinePlan.Of(NavigationLine(Field(args, "url") ?? "", _options.AppBase));
            case "back":
                return _options.Verbs?.Contains(ExecutorVerb.Back) == true
                    ? LinePlan.Of("await Screen.BackAsync();")
                    : LinePlan.None("this engine does not support Screen.BackAsync() in a test");
            case "resize_viewport":
                return LinePlan.None(
                    "set "
                        + Side(args, "width")
                        + "x"
                        + Side(args, "height")
                        + " with the engine fixture's viewport call"
                );
            case "switch_tab":
                return LinePlan.None(
                    "a test's screen stays on the first tab; take tab "
                        + Side(args, "tab")
                        + " from context.screens() and act on that screen"
                );
            case "close_tab":
                return LinePlan.None("take tab " + Side(args, "tab") + " from context.screens() and close() it");
            case "tap_at":
            case "hover_at":
                return await PointVerbAsync(name, args, token).ConfigureAwait(false);
            case "drag_at":
                return await PointDragAsync(args, token).ConfigureAwait(false);
            case "swipe_at":
                return await PointSwipeAsync(args, token).ConfigureAwait(false);
            case "type_at":
            case "press_at":
            case "select_at":
                return await PointControlAsync(name, args, token).ConfigureAwait(false);
            default:
                return LinePlan.None(name + " has no test line");
        }
    }

    /// <summary>
    /// A point tap or hover: <c>Screen.TapAtAsync</c> where the engine takes the bare point, as the step then does, else the line of
    /// the listed control under the point, which the step acts on by id (upstream's <c>pointVerb</c>).
    /// </summary>
    private async Task<LinePlan?> PointVerbAsync(string name, JsonElement args, CancellationToken token)
    {
        var (hit, reason) = await HitAtAsync(args, "x", "y", token).ConfigureAwait(false);
        if (reason is not null)
        {
            return LinePlan.None(reason);
        }

        if (hit is null)
        {
            return null;
        }

        var tap = name == "tap_at";
        if (_options.Verbs?.Contains(tap ? ExecutorVerb.TapAt : ExecutorVerb.HoverAt) == true)
        {
            if (!tap)
            {
                return LinePlan.None(
                    "a hover at a bare point has no screen call; hover a listed node by id for a line"
                );
            }

            return LinePlan.Of(
                "await Screen.TapAtAsync("
                    + PointCode(hit.Point)
                    + "); // a bare point holds only while the layout does; tap a listed node by id for a locator line"
            );
        }

        if (hit.ControlId is null)
        {
            return LinePlan.None("no listed control is at the point");
        }

        return await OnTargetAsync(
                hit.ControlId,
                locator => locator + "." + (tap ? "TapAsync" : "HoverAsync") + "()",
                token
            )
            .ConfigureAwait(false);
    }

    /// <summary>A point drag: the line of the two listed controls the step drags between by id; a drag between bare points has no screen call (upstream's <c>pointDrag</c>).</summary>
    private async Task<LinePlan?> PointDragAsync(JsonElement args, CancellationToken token)
    {
        var (from, fromReason) = await HitAtAsync(args, "x", "y", token).ConfigureAwait(false);
        if (fromReason is not null)
        {
            return LinePlan.None(fromReason);
        }

        if (from is null)
        {
            return null;
        }

        var (to, toReason) = await HitAtAsync(args, "to_x", "to_y", token).ConfigureAwait(false);
        if (toReason is not null)
        {
            return LinePlan.None(toReason);
        }

        if (to is null)
        {
            return null;
        }

        if (_options.Verbs?.Contains(ExecutorVerb.DragAt) == true)
        {
            return LinePlan.None(
                "a drag between bare points has no screen call; drag a listed node onto another by id for a line"
            );
        }

        if (from.ControlId is null || to.ControlId is null || from.ControlId == to.ControlId)
        {
            return LinePlan.None("the points are not on two different listed controls");
        }

        return await DragAsync(from.ControlId, to.ControlId, token).ConfigureAwait(false);
    }

    /// <summary>A point swipe: <c>Screen.SwipeAsync</c> between the two points, the call the step's engine runs it through (upstream's <c>pointSwipe</c>).</summary>
    private async Task<LinePlan?> PointSwipeAsync(JsonElement args, CancellationToken token)
    {
        var (from, fromReason) = await HitAtAsync(args, "x", "y", token).ConfigureAwait(false);
        if (fromReason is not null)
        {
            return LinePlan.None(fromReason);
        }

        if (from is null)
        {
            return null;
        }

        var (to, toReason) = await HitAtAsync(args, "to_x", "to_y", token).ConfigureAwait(false);
        if (toReason is not null)
        {
            return LinePlan.None(toReason);
        }

        if (to is null)
        {
            return null;
        }

        return LinePlan.Of(
            "await Screen.SwipeAsync(new SwipePathOptions { From = "
                + PointCode(from.Point)
                + ", To = "
                + PointCode(to.Point)
                + " }); // bare points hold only while the layout does"
        );
    }

    /// <summary>
    /// A point type, key press, or select: the line of the listed control under the point, which the step acts on by id. A point on
    /// nothing listed was tapped and given the keys, which no locator line repeats (upstream's <c>pointControl</c>).
    /// </summary>
    private async Task<LinePlan?> PointControlAsync(string name, JsonElement args, CancellationToken token)
    {
        var (hit, reason) = await HitAtAsync(args, "x", "y", token).ConfigureAwait(false);
        if (reason is not null)
        {
            return LinePlan.None(reason);
        }

        if (hit is null)
        {
            return null;
        }

        if (hit.ControlId is null)
        {
            return LinePlan.None(
                name == "select_at"
                    ? "no listed control is at the point"
                    : "no listed control is at the point: it was tapped to focus what is there and the keys went through the keyboard, which no locator line repeats"
            );
        }

        var value = Field(args, "value") ?? "";
        if (name == "type_at")
        {
            // As the type case: a value the ledger rewrites is a secret, and the line would fill the placeholder, not the secret.
            if (_options.Redact(value) != value)
            {
                return LinePlan.None("the text holds a secret value; fill it with type_secret for a line");
            }

            return await TypedAsync(hit.ControlId, value, args, token).ConfigureAwait(false);
        }

        if (name == "select_at")
        {
            return await OnTargetAsync(
                    hit.ControlId,
                    locator => locator + ".SelectOptionAsync(" + SessionCatalog.Quote(value) + ")",
                    token
                )
                .ConfigureAwait(false);
        }

        return await OnTargetAsync(
                hit.ControlId,
                locator => locator + ".PressAsync(" + SessionCatalog.Quote(Field(args, "key") ?? "") + ")",
                token
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// What the newest screen lists at a point tool's point, through the step's own hit test, which the tool's action resolves its
    /// target through too; neither a point nor a reason before the session's first screenshot, when the tool does nothing
    /// (upstream's <c>hitAt</c>).
    /// </summary>
    private async Task<(PointAt? At, string? Reason)> HitAtAsync(
        JsonElement args,
        string xKey,
        string yKey,
        CancellationToken token
    )
    {
        if (Number(args, xKey) is not { } x || Number(args, yKey) is not { } y)
        {
            return (null, "the point is not two numbers");
        }

        if (_options.PointOf is null || _options.HitTest is null)
        {
            return (null, "this session does not place points");
        }

        if (_options.PointOf(x, y) is not { } point)
        {
            return (null, null);
        }

        var hit = await _options.HitTest(point, token).ConfigureAwait(false);
        return (new PointAt(hit.Point, hit.Control?.Id), null);
    }

    /// <summary>A viewport point as a test writes it, to the hundredth of a pixel (upstream's <c>pointCode</c>).</summary>
    private static string PointCode(Point point) =>
        "new Point(" + Coordinate(point.X) + ", " + Coordinate(point.Y) + ")";

    private static string Coordinate(double value) =>
        (Math.Round(value * 100) / 100).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A drag's line: both ends need a locator (upstream's <c>drag</c>).</summary>
    private async Task<LinePlan> DragAsync(string? source, string? destination, CancellationToken token)
    {
        var from = await LocatorAsync(source, token).ConfigureAwait(false);
        if (from.Reason is { } reason)
        {
            return LinePlan.None(reason);
        }

        var to = await LocatorAsync(destination, token).ConfigureAwait(false);
        if (to.Reason is { } dropReason)
        {
            return LinePlan.None("the drop target: " + dropReason);
        }

        var comments = new[] { from.Comment, to.Comment }.Where(comment => comment is not null).ToList();
        return LinePlan.Of(
            "await "
                + from.Code
                + ".DragToAsync("
                + to.Code
                + ");"
                + (comments.Count == 0 ? "" : " // " + string.Join("; ", comments))
        );
    }

    /// <summary>
    /// A typed value as the line spells it: a credential's username by its name, anything else as written. With <c>replace</c> false the
    /// line taps the node and types at the caret, as the step did (upstream's <c>typed</c>).
    /// </summary>
    private async Task<LinePlan> TypedAsync(string? reference, string value, JsonElement args, CancellationToken token)
    {
        var credential = _options.Fills?.Credentials.FirstOrDefault(candidate => candidate.Username == value);
        var expression = credential is null
            ? SessionCatalog.Quote(value)
            : "Credentials.User(" + SessionCatalog.Quote(credential.Name) + ").Username";
        var insert = args.TryGetProperty("replace", out var replace) && replace.ValueKind == JsonValueKind.False;
        return await OnTargetAsync(
                reference,
                locator =>
                    insert
                        ? locator + ".TapAsync(); await Screen.Keyboard.TypeAsync(" + expression + ")"
                        : locator + ".FillAsync(" + expression + ")",
                token,
                credential is null ? null : ReplayInput.CredentialUsername
            )
            .ConfigureAwait(false);
    }

    /// <summary>How a test names a secret <c>type_secret</c> filled: a credential's password, or a config secret (upstream's <c>secretExpression</c>).</summary>
    private string? SecretExpression(string name)
    {
        var credential = _options.Fills?.Credentials.FirstOrDefault(candidate => candidate.Password == name);
        if (credential is not null)
        {
            return "Credentials.User(" + SessionCatalog.Quote(credential.Name) + ").Password";
        }

        return _options.Fills?.Secrets.Contains(name) == true
            ? "Secrets.Get(" + SessionCatalog.Quote(name) + ")"
            : null;
    }

    /// <summary>A line acting on one target, or why there is none.</summary>
    private async Task<LinePlan> OnTargetAsync(
        string? reference,
        Func<string, string> act,
        CancellationToken token,
        string? input = null
    )
    {
        var found = await LocatorAsync(reference, token, input).ConfigureAwait(false);
        return found.Reason is { } reason
            ? LinePlan.None(reason)
            : LinePlan.Of("await " + act(found.Code!) + ";" + (found.Comment is null ? "" : " // " + found.Comment));
    }

    /// <summary>
    /// The locator a test line uses for a target ref: the first query from the node's own fields that matches it alone; else the
    /// query that matched it among its twins, kept to the nodes that render or scoped under a container that tells them apart;
    /// else that query by position, with a comment saying so, when its place among the twins is certain. A node with no field
    /// to query is found by its role the same way.
    /// </summary>
    private async Task<Found> LocatorAsync(string? reference, CancellationToken token, string? input = null)
    {
        if (reference is null)
        {
            return Found.None("the action names no node");
        }

        var listed = Listed(reference);
        if (listed is null)
        {
            return Found.None("node " + reference + " is not on the newest screen");
        }

        var resolve = _options.Resolve();
        if (listed.Node.FramePath is not { Count: > 0 } framePath)
        {
            return await FindLocatorAsync(resolve, listed, token).ConfigureAwait(false);
        }

        // A verified frame selector can point to a different site when the test runs.
        if (input is not null)
        {
            return Found.None("replay cannot verify the destination of " + input + " inside a frame");
        }

        if (
            framePath.Any(selector =>
                selector.Contains("<secret:", StringComparison.Ordinal) || _options.Redact(selector) != selector
            )
        )
        {
            return Found.None("a frame selector contains a secret");
        }

        if (framePath.Any(selector => selector == "" || selector.Contains(" >>> ", StringComparison.Ordinal)))
        {
            return Found.None("the frame path cannot be replayed in the light DOM");
        }

        var found = await FindLocatorAsync(resolve, listed, token).ConfigureAwait(false);
        if (found.Located is not { } located)
        {
            return found;
        }

        // A sibling may have taken the frame's position while we narrowed the query.
        if ((await ResolveAsync(resolve, located.Expression, listed.Node, token).ConfigureAwait(false)).Count != 1)
        {
            return Found.None("the frame path or locator changed while checking the target");
        }

        if (!located.Code.StartsWith("Screen", StringComparison.Ordinal))
        {
            return Found.None("the frame path cannot be written onto this locator");
        }

        var root = framePath.Aggregate("((WindowScreen)Screen).Members<WebScreenMembers>()", (code, selector) =>
            code + ".FrameLocator(" + SessionCatalog.Quote("css:light=" + selector) + ")"
        );
        var position = framePath.Any(selector => PositionalFrame().IsMatch(selector))
            ? "frame selected by position"
            : null;
        var comment = string.Join("; ", new[] { position, found.Comment }.Where(part => !string.IsNullOrEmpty(part)));
        return new Found(
            located with
            {
                Code = root + located.Code["Screen".Length..],
            },
            comment == "" ? null : comment,
            null
        );
    }

    /// <summary>A frame selector that ends in a position, which a sibling can take.</summary>
    [GeneratedRegex(@":nth-child\(\d+\)\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PositionalFrame();

    /// <summary>
    /// Keeps the observation id in live probes only. Engines that ignore the scope cannot supply a verified path: a match must carry
    /// the target's own frame path. Upstream's <c>resolve</c>.
    /// </summary>
    private static async Task<IReadOnlyList<SemanticNode>> ResolveAsync(
        Func<LocatorExpression, CancellationToken, Task<IReadOnlyList<SemanticNode>>> resolve,
        LocatorExpression source,
        SemanticNode target,
        CancellationToken token
    )
    {
        if (target.FramePath is not { Count: > 0 } framePath)
        {
            return await resolve(source, token).ConfigureAwait(false);
        }

        var nodes = await resolve(
                new LocatorExpression
                {
                    Kind = "custom",
                    Type = FrameProbe.Type,
                    CustomValue = new CustomLocatorValue(
                        new JsonArray([.. new[] { target.Ref.Id }.Concat(framePath).Select(part => (JsonNode?)part)])
                    ),
                    Source = source,
                },
                token
            )
            .ConfigureAwait(false);
        return nodes.All(node => node.FramePath is { } path && path.SequenceEqual(framePath, StringComparer.Ordinal))
            ? nodes
            : [];
    }

    /// <summary>Probes each complete candidate inside the target's document, including narrowed queries. Upstream's <c>findLocator</c>.</summary>
    private async Task<Found> FindLocatorAsync(
        Func<LocatorExpression, CancellationToken, Task<IReadOnlyList<SemanticNode>>> resolve,
        ListedNode listed,
        CancellationToken token
    )
    {
        var tries = MaxTries;
        async Task<Probe?> Attempt(LocatorExpression expression, IReadOnlyList<SemanticNode>? within = null)
        {
            if (tries <= 0)
            {
                return null;
            }

            tries--;
            return await ProbeOf(resolve, expression, listed, within ?? listed.Roots, token).ConfigureAwait(false);
        }

        (Located Located, Probe Probe)? twins = null;
        var queries = NodeQueries(listed.Node, _options.Redact);
        // The live node the queries reached, whose test id the observation may not list.
        SemanticNode? match = null;
        var matchCertain = false;
        foreach (var query in queries)
        {
            var located = Located.Of(SessionCatalog.LocateQuery(query));
            var probe = await Attempt(located.Expression).ConfigureAwait(false);
            if (probe is null)
            {
                break;
            }

            if (probe.Count == 1 && probe.Index == 0)
            {
                return Found.Of(located);
            }

            if (probe.Index < 0)
            {
                continue;
            }

            if (match is null || (probe.Certain && !matchCertain))
            {
                match = probe.Matches[probe.Index];
                matchCertain = probe.Certain;
            }

            if (probe.Count > 1 && (twins is null || (probe.Certain && !twins.Value.Probe.Certain)))
            {
                twins = (located, probe);
            }
        }

        // A control nothing names is found by its role: alone when it is the only one, else told from the others of its role
        // as named twins are.
        (Located Located, Probe Probe)? byRole = null;
        if (match is null && listed.Node.Role is { } nodeRole && Roles.Contains(nodeRole))
        {
            var located = Located.Of(SessionCatalog.LocateQuery(new LocateArgs { Role = nodeRole }));
            var probe = await Attempt(located.Expression).ConfigureAwait(false);
            if (probe is { Index: >= 0 })
            {
                match = probe.Matches[probe.Index];
                matchCertain = probe.Certain;
                byRole = (located, probe);
            }
        }

        var testId = matchCertain ? Clean(match?.TestId, _options.Redact) : null;
        if (testId is not null)
        {
            var located = Located.Of(SessionCatalog.LocateQuery(new LocateArgs { TestId = testId }));
            if (
                await Attempt(located.Expression).ConfigureAwait(false) is { Count: 1 } probe
                && probe.Matches[0].TestId == match?.TestId
            )
            {
                return Found.Of(located);
            }
        }

        if (queries.Count == 0 && byRole is { } named)
        {
            if (named.Probe.Count == 1 && named.Probe.Index == 0)
            {
                var where = listed.Node.FramePath is { Count: > 0 } ? "in this frame" : "on the screen";
                return new Found(
                    named.Located,
                    "the only "
                        + listed.Node.Role
                        + " "
                        + where
                        + ", found by its role alone; a name or test id holds up better",
                    null
                );
            }

            twins = named;
        }

        if (twins is not { } best)
        {
            if (tries <= 0)
            {
                return Found.None(
                    "no locator found it alone within "
                        + MaxTries.ToString(CultureInfo.InvariantCulture)
                        + " tries; try locate"
                );
            }

            return Found.None(
                queries.Count == 0 && testId is null
                    ? "the node has no name, text, placeholder, or test id to find it by"
                    : "no locator from its role and name, label, placeholder, text, or test id finds it on the live screen; try locate"
            );
        }

        if (
            VisibleOnly(best.Located) is { } visible
            && (await Attempt(visible.Expression).ConfigureAwait(false)) is { Count: 1, Index: 0 }
        )
        {
            return Found.Of(visible);
        }

        foreach (var scope in ContainerScopes(listed))
        {
            if (best.Located.Expression is not { Kind: not ("filter" or "index"), Parent: null } child)
            {
                break;
            }

            var probe = await Attempt(child with { Parent = scope.Located.Expression }, scope.Within)
                .ConfigureAwait(false);
            if (probe is null)
            {
                break;
            }

            if (probe.Count == 1 && probe.Index == 0)
            {
                return Found.Of(
                    new Located(
                        child with
                        {
                            Parent = scope.Located.Expression,
                        },
                        scope.Located.Code + best.Located.Code["Screen".Length..]
                    )
                );
            }
        }

        var (count, index, certain) = (best.Probe.Count, best.Probe.Index, best.Probe.Certain);

        // A position is only as good as the evidence for it: a box from the observation may have moved onto a twin since.
        if (!certain)
        {
            return Found.None(
                "it shares "
                    + best.Located.Code
                    + " with "
                    + (count - 1).ToString(CultureInfo.InvariantCulture)
                    + " other nodes, and nothing on the screen tells it apart for certain"
            );
        }

        return new Found(
            new Located(
                new LocatorExpression
                {
                    Kind = "index",
                    Source = best.Located.Expression,
                    Index = index,
                },
                best.Located.Code
                    + (index == 0 ? ".First()" : ".Nth(" + index.ToString(CultureInfo.InvariantCulture) + ")")
            ),
            (index + 1).ToString(CultureInfo.InvariantCulture)
                + " of "
                + count.ToString(CultureInfo.InvariantCulture)
                + " matches, by position; a unique name or test id holds up better",
            null
        );
    }

    /// <summary>
    /// How many nodes a locator matches now, and which of them is the target. When the matches that read like the target are the
    /// twins the observation listed under <paramref name="within"/>, each where it was or all moved together, the target's place
    /// is certain: the twin in its turn, or, when the engine lists them in another order than the observation (light DOM before
    /// shadow roots), the one still in its box. Otherwise it is the one match centered in its box from the observation, as an
    /// inner text element sits inside the button it names, and the place is not certain.
    /// </summary>
    private async Task<Probe> ProbeOf(
        Func<LocatorExpression, CancellationToken, Task<IReadOnlyList<SemanticNode>>> resolve,
        LocatorExpression expression,
        ListedNode listed,
        IReadOnlyList<SemanticNode> within,
        CancellationToken token
    )
    {
        var nodes = await ResolveAsync(resolve, expression, listed.Node, token).ConfigureAwait(false);
        var matches = nodes.Take(MaxReadMatches).ToList();
        var count = nodes.Count;
        var target = listed.Node;
        // An engine may answer a locator with more text than its observation lists (a desktop container reads what it holds), so the text
        // counts only where the observation shows one of its own.
        var text = Clean(target.Text, _options.Redact);
        var withText = text is not null && text != Clean(target.Name, _options.Redact);
        var self = Identity(target, withText, _options.Redact);
        var alike = Enumerable
            .Range(0, matches.Count)
            .Where(index => Identity(matches[index], withText, _options.Redact) == self)
            .ToList();
        var twins = TwinsOf(within, target, withText, _options.Redact);
        if (matches.Count == count && alike.Count == twins.Count)
        {
            var turn = twins.FindIndex(twin => ReferenceEquals(twin, target));
            var likes = alike.Select(index => matches[index]).ToList();
            if (twins.Count == 1 || MovedTogether(twins, likes))
            {
                return new Probe(count, alike[turn], true, matches);
            }

            var still = alike.Where(index => CenteredIn(matches[index], target)).ToList();
            if (still.Count == 1 && StayedPut(twins, likes))
            {
                return new Probe(count, still[0], true, matches);
            }
        }

        var boxed = Enumerable.Range(0, matches.Count).Where(index => CenteredIn(matches[index], target)).ToList();
        return new Probe(count, boxed.Count == 1 ? boxed[0] : -1, false, matches);
    }

    /// <summary>The node a ref names on the newest screen, with its ancestors, nearest first, and the screen's root.</summary>
    private ListedNode? Listed(string reference)
    {
        if (_options.Newest() is not { Count: > 0 } roots)
        {
            return null;
        }

        var parents = new Dictionary<SemanticNode, SemanticNode?>(ReferenceEqualityComparer.Instance);
        SemanticNode? found = null;
        void Walk(SemanticNode node, SemanticNode? parent)
        {
            parents[node] = parent;
            if (string.Equals(node.Ref.Id, reference, StringComparison.Ordinal))
            {
                found = node;
            }

            foreach (var child in node.Children ?? [])
            {
                Walk(child, node);
            }
        }

        foreach (var root in roots)
        {
            Walk(root, null);
        }

        if (found is null)
        {
            return null;
        }

        // The ancestors stop where the document changes: a node in a frame has its frame's document for a root.
        var framed = found.FramePath?.Count ?? 0;
        var ancestors = new List<SemanticNode>();
        var cut = false;
        for (var parent = parents[found]; parent is not null; parent = parents[parent])
        {
            if ((parent.FramePath?.Count ?? 0) != framed)
            {
                cut = true;
                break;
            }

            ancestors.Add(parent);
        }

        return new ListedNode(found, ancestors, cut ? [ancestors.Count > 0 ? ancestors[^1] : found] : roots);
    }

    /// <summary>
    /// The containers a locator can be scoped under to tell the target from its twins, nearest first: an ancestor with a role, by
    /// its name, or by the first text it holds outside the target, the way a test scopes the "Delete" button of one row.
    /// </summary>
    private List<(Located Located, IReadOnlyList<SemanticNode> Within)> ContainerScopes(ListedNode listed)
    {
        var scopes = new List<(Located Located, IReadOnlyList<SemanticNode> Within)>();
        var containers = 0;
        foreach (var ancestor in listed.Ancestors)
        {
            if (ancestor.Role is not { } role || !Roles.Contains(role))
            {
                continue;
            }

            if (containers >= MaxContainers)
            {
                break;
            }

            containers++;
            var name = Clean(ancestor.Name, _options.Redact);
            if (name is not null)
            {
                scopes.Add(
                    (Located.Of(SessionCatalog.LocateQuery(new LocateArgs { Role = role, Name = name })), [ancestor])
                );
            }

            var text = FirstText(ancestor, listed.Node) ?? Clean(ancestor.Text, _options.Redact);
            if (text is not null && text != name)
            {
                var root = SessionCatalog.LocateQuery(new LocateArgs { Role = role });
                TextMatch? hasText = text;
                scopes.Add(
                    (
                        new Located(
                            new LocatorExpression
                            {
                                Kind = "filter",
                                Source = root.Query,
                                HasText = hasText,
                            },
                            root.Code + ".Filter(" + SessionCatalog.Quote(text) + ")"
                        ),
                        [ancestor]
                    )
                );
            }
        }

        return scopes;
    }

    /// <summary>The first text a container holds, depth first, outside the subtree of <paramref name="skip"/>.</summary>
    private string? FirstText(SemanticNode node, SemanticNode skip)
    {
        foreach (var child in node.Children ?? [])
        {
            if (ReferenceEquals(child, skip))
            {
                continue;
            }

            if (child.Children is null or { Count: 0 })
            {
                if ((Clean(child.Text, _options.Redact) ?? Clean(child.Name, _options.Redact)) is { } own)
                {
                    return own;
                }

                continue;
            }

            if (FirstText(child, skip) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    /// <summary>
    /// A bare query kept to the nodes that render, the way a test steps past a hidden twin (<c>Visible = true</c>); null for
    /// anything else.
    /// </summary>
    private static Located? VisibleOnly(Located located)
    {
        var (expression, code) = (located.Expression, located.Code);
        if (
            expression is not { Kind: not ("filter" or "index"), Parent: null }
            || code.Contains('{', StringComparison.Ordinal)
        )
        {
            return null;
        }

        var options = expression.Kind == "role" ? "RoleOptions" : "TextMatchOptions";
        return new Located(
            expression with
            {
                Visible = true,
            },
            code[..^1] + ", new " + options + " { Visible = true })"
        );
    }

    /// <summary>Whether a live node sits with its center inside the target's box from the observation.</summary>
    private static bool CenteredIn(SemanticNode match, SemanticNode target)
    {
        if (target.Rect is not { } box || match.Rect is not { } found)
        {
            return false;
        }

        var x = found.X + (found.Width / 2);
        var y = found.Y + (found.Height / 2);
        return x >= box.X - BoxSlack
            && x <= box.X + box.Width + BoxSlack
            && y >= box.Y - BoxSlack
            && y <= box.Y + box.Height + BoxSlack;
    }

    /// <summary>What a node reads as: its role, name, text, and placeholder, in the one-line form, through the ledger.</summary>
    private static string Identity(SemanticNode node, bool withText, Func<string, string> redact)
    {
        string Field(string? value) => Clean(value, redact) ?? "";
        return string.Join(
            '\0',
            node.Role ?? "",
            Field(node.Name),
            withText ? Field(node.Text) : "",
            Field(node.Attributes?.GetValueOrDefault("placeholder"))
        );
    }

    /// <summary>The nodes under <paramref name="roots"/> that read like the target, in the observation's order, the target among them.</summary>
    private static List<SemanticNode> TwinsOf(
        IEnumerable<SemanticNode> roots,
        SemanticNode target,
        bool withText,
        Func<string, string> redact
    )
    {
        var self = Identity(target, withText, redact);
        var frame = target.FramePath ?? [];
        var twins = new List<SemanticNode>();
        void Walk(SemanticNode node)
        {
            if (
                Identity(node, withText, redact) == self
                && (node.FramePath ?? []).SequenceEqual(frame, StringComparer.Ordinal)
            )
            {
                twins.Add(node);
            }

            foreach (var child in node.Children ?? [])
            {
                Walk(child);
            }
        }

        foreach (var root in roots)
        {
            Walk(root);
        }

        return twins;
    }

    /// <summary>Whether each live twin, taken in turn, sits where its observed twin sat, every one moved by the same offset.</summary>
    private static bool MovedTogether(IReadOnlyList<SemanticNode> observed, IReadOnlyList<SemanticNode> live)
    {
        (double X, double Y)? shift = null;
        for (var index = 0; index < observed.Count; index++)
        {
            if (observed[index].Rect is not { } was || live[index].Rect is not { } now)
            {
                return false;
            }

            var moved = (X: now.X - was.X, Y: now.Y - was.Y);
            shift ??= moved;
            if (Math.Abs(moved.X - shift.Value.X) > BoxSlack || Math.Abs(moved.Y - shift.Value.Y) > BoxSlack)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether every live twin is centered in the box of exactly one observed twin, each box taken once: the same twins, none moved.</summary>
    private static bool StayedPut(IReadOnlyList<SemanticNode> observed, IReadOnlyList<SemanticNode> live)
    {
        var taken = new HashSet<SemanticNode>(ReferenceEqualityComparer.Instance);
        foreach (var match in live)
        {
            var boxes = observed.Where(twin => CenteredIn(match, twin)).ToList();
            if (boxes.Count != 1 || !taken.Add(boxes[0]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Text in the one-line form a locator matches against, or null for none.</summary>
    internal static string? Clean(string? text, Func<string, string> redact)
    {
        if (text is null)
        {
            return null;
        }

        var collapsed = TextRules.Normalize(redact(text));
        return collapsed.Length == 0 ? null : collapsed;
    }

    private static string? Field(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object
        && args.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Number(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object
        && args.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    // The string items of a list field, as upload's files: the ones that are not strings are left out, as the policy never sees them.
    private static List<string> Strings(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object
        && args.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Array
            ?
            [
                .. value
                    .EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!),
            ]
            : [];

    // A viewport side or a tab number as the model sent it, for the reason a resize or a tab call has no line.
    private static string Side(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value)
            ? value.ToString()
            : "undefined";

    /// <summary>Values a test would read from its own environment at replay time (upstream's <c>ReplayInput</c>).</summary>
    private static class ReplayInput
    {
        public const string CredentialUsername = "a credential username";
        public const string Secret = "a secret";
        public const string Upload = "an upload";
    }

    /// <summary>One recorded action: its line, or why it has none.</summary>
    private sealed record Entry(string Tool, string? Line, string? Reason);

    /// <summary>What an action prints: the line, or why there is none.</summary>
    private sealed record LinePlan(string? Line, string? Reason)
    {
        public static LinePlan Of(string line) => new(line, null);

        public static LinePlan None(string reason) => new(null, reason);
    }

    /// <summary>A locator: its expression for the resolver and its code for the test.</summary>
    private sealed record Located(LocatorExpression Expression, string Code)
    {
        public static Located Of(LocateQuery query) => new(query.Query, query.Code);
    }

    /// <summary>What a hit test found at a point tool's point: the viewport point, and the listed control under it by id, if any.</summary>
    private sealed record PointAt(Point Point, string? ControlId);

    /// <summary>What a locator search found: the locator and how the line comments on it, or why there is none.</summary>
    private sealed record Found(Located? Located, string? Comment, string? Reason)
    {
        public string? Code => Located?.Code;

        public static Found Of(Located located) => new(located, null, null);

        public static Found None(string reason) => new(null, null, reason);
    }

    /// <summary>A node the newest observation listed, with its ancestors, nearest first, and the roots of its document (the screen's roots, or the one document a frame's node is in).</summary>
    private sealed record ListedNode(
        SemanticNode Node,
        IReadOnlyList<SemanticNode> Ancestors,
        IReadOnlyList<SemanticNode> Roots
    );

    /// <summary>What one locator matched: how many nodes, which of them is the target (-1 when none is placed as it), and whether that place is certain.</summary>
    private sealed record Probe(int Count, int Index, bool Certain, IReadOnlyList<SemanticNode> Matches);
}
