// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Screens;

/// <summary>
/// What the <c>describe</c> blocks of upstream's <c>screens.test.ts</c> share: its file-level helpers (<c>operation</c>, <c>scriptedApp</c>,
/// <c>launched</c>, <c>read</c>, <c>inputs</c>, <c>active</c>) and the two windows <c>MAIN</c> and <c>PANEL</c>. .NET-only holder: C# has no
/// free functions.
/// </summary>
public abstract class ScreensTestBase : SurfaceTestBase
{
    /// <summary>The failure of a call that names a window that closed: the text, anchored.</summary>
    internal static readonly string Closed = Anchored("the screen has closed; context.screens() lists the open ones");

    /// <summary>The failure of a call that names the first window once it closed.</summary>
    internal static readonly string FirstClosed = Anchored(
        "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones"
    );

    /// <summary>The windows of the app, as the scripted app lists them. Upstream's <c>MAIN</c>.</summary>
    internal static JsonObject Main =>
        new()
        {
            ["id"] = "101",
            ["title"] = "Main",
            ["is_focused"] = true,
            ["bounds"] = new JsonObject
            {
                ["x"] = 100,
                ["y"] = 100,
                ["width"] = 400,
                ["height"] = 300,
            },
        };

    /// <summary>Upstream's <c>PANEL</c>.</summary>
    internal static JsonObject Panel =>
        new()
        {
            ["id"] = "102",
            ["title"] = "Panel",
            ["bounds"] = new JsonObject
            {
                ["x"] = 600,
                ["y"] = 100,
                ["width"] = 300,
                ["height"] = 200,
            },
        };

    /// <summary>A pattern that matches a whole text, for <see cref="SurfaceTestBase.Rejects(Task, string?, string?, bool?)"/>.</summary>
    internal static string Anchored(string text) => "^" + Regex.Escape(text) + "$";

    /// <summary>A window with fields set, as upstream's <c>{ ...window, id: '99' }</c> does.</summary>
    internal static JsonObject With(JsonObject window, params (string Key, JsonNode? Value)[] changes)
    {
        var copy = (JsonObject)window.DeepClone();
        foreach (var (key, value) in changes)
        {
            copy[key] = value;
        }

        return copy;
    }

    /// <summary>A window with an id and a title, as upstream's <c>{ id: '103', title: 'Again' }</c> writes it.</summary>
    internal static JsonObject Win(string id, string? title = null, bool? focused = null)
    {
        var window = new JsonObject { ["id"] = id };
        if (title is not null)
        {
            window["title"] = title;
        }

        if (focused is not null)
        {
            window["is_focused"] = focused;
        }

        return window;
    }

    /// <summary>An operation on the window <paramref name="screen"/> names when it is given. Upstream's <c>operation</c> of <c>screens.test.ts</c>.</summary>
    internal static DesktopOperation OperationOn(string? screen = null) => Operation(screen: screen);

    /// <summary>The app a scenario scripts: the windows it has open, which a test changes as it goes. Upstream's <c>scriptedApp</c>.</summary>
    internal sealed class ScriptedApp(IEnumerable<JsonObject> initial)
    {
        /// <summary>The windows every listing answers with.</summary>
        public List<JsonObject> Open { get; set; } = [.. initial];
    }

    /// <summary>
    /// A scripted app whose windows a test changes as it goes: every listing answers with <c>Open</c>, every snapshot is the form in the window
    /// asked for, and bringing a window forward gives it the keyboard unless <paramref name="keepsKeyboard"/>. Upstream's <c>scriptedApp</c>.
    /// </summary>
    internal static (ScriptedApp App, Scenario Scenario) ScriptedAppOf(
        IEnumerable<JsonObject> initial,
        bool keepsKeyboard = false
    )
    {
        var app = new ScriptedApp(initial);
        var scenario = new Scenario
        {
            ["listWindows"] =
            [
                Scripted.From(
                    (fake, _) =>
                        Ok(
                            new JsonArray([
                                .. app.Open.Select(window =>
                                {
                                    var listed = (JsonObject)window.DeepClone();
                                    if (!listed.ContainsKey("pid"))
                                    {
                                        listed["pid"] = fake.Pid;
                                    }

                                    return (JsonNode?)listed;
                                }),
                            ])
                        )
                ),
            ],
            ["snapshot"] =
            [
                Scripted.From(
                    (_, args) =>
                        Replaced(SnapshotAnswer("macos/appkit-form"), "w-8032", ((SnapshotRequest)args[0]!).WindowId)
                ),
            ],
            ["focusWindow"] =
            [
                Scripted.From(
                    (_, args) =>
                    {
                        if (!keepsKeyboard)
                        {
                            app.Open =
                            [
                                .. app.Open.Select(window =>
                                    With(window, ("is_focused", (string)window["id"]! == (string)args[1]!))
                                ),
                            ];
                        }

                        return Ok(new { });
                    }
                ),
            ],
        };
        return (app, scenario);
    }

    /// <summary>A surface with the scripted app launched. Upstream's <c>launched</c> of <c>screens.test.ts</c>.</summary>
    internal async Task<(DesktopSurface Surface, FakeDriver Fake, ScriptedApp App, Scenario Scenario)> LaunchedApp(
        IEnumerable<JsonObject> initial,
        bool physicalInput = false,
        bool keepsKeyboard = false
    )
    {
        var (app, scenario) = ScriptedAppOf(initial, keepsKeyboard);
        var (surface, fake, _) = await Launched(
            scenario,
            new LaunchOptions
            {
                Observe = false,
                Options = new DesktopOptions { PhysicalInput = physicalInput },
            }
        );
        return (surface, fake, app, scenario);
    }

    /// <summary>The window the newest snapshot read. Upstream's <c>read</c>.</summary>
    internal static string? ReadOf(FakeDriver fake) =>
        (fake.Of("snapshot").LastOrDefault()?.Args[0] as SnapshotRequest)?.WindowId;

    /// <summary>The input the surface sent: actions, keys, pointer input, and windows brought forward. Upstream's <c>inputs</c>.</summary>
    internal static List<string> InputsOf(FakeDriver fake) =>
        [
            .. fake.Calls.SelectMany(call =>
                call.Method switch
                {
                    "act" => [((ActRequest)call.Args[0]!).Action],
                    "press" =>
                    [
                        $"press {((PressRequest)call.Args[0]!).Combo} in {((PressRequest)call.Args[0]!).WindowId}",
                    ],
                    "focusWindow" => new[] { $"raise {call.Args[1]}" },
                    "pointer" => ["pointer"],
                    _ => Array.Empty<string>(),
                }
            ),
        ];

    /// <summary>The id of the active window. Upstream's <c>active</c>.</summary>
    internal static async Task<string?> ActiveOf(DesktopSurface surface) =>
        (await surface.WindowsAsync(OperationOn())).FirstOrDefault(window => window.Active)?.Id;

    /// <summary>The ids of the screens, each with whether it is the first. Upstream's <c>.map((screen) =&gt; [screen.id, screen.first])</c>.</summary>
    internal static async Task<List<(string Id, bool First)>> FirstFlags(DesktopSurface surface) =>
        [.. (await surface.ScreensAsync(OperationOn())).Select(screen => (screen.Id, screen.First))];
}
