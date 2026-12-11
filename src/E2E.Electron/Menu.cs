// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Desktop;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// What a path matched: the exact labels to press, with the labels of every item at each level of the reads they were chosen on,
/// or why it matched no single item that runs something. Port of upstream's <c>MenuMatch</c> in <c>menu.ts</c>.
/// </summary>
internal abstract record MenuMatch
{
    private MenuMatch() { }

    /// <summary>The item the path names: its exact labels, and the titles read at each level it was chosen on.</summary>
    public sealed record Item(IReadOnlyList<string> Labels, IReadOnlyList<IReadOnlyList<string>> Titles) : MenuMatch;

    /// <summary>Nothing to press yet: the item is missing, disabled, or opens a submenu. A later read may differ.</summary>
    public sealed record None(string Reason) : MenuMatch;

    /// <summary>A level that matched more than one item: the test must name one.</summary>
    public sealed record Ambiguous(string Reason) : MenuMatch;
}

/// <summary>
/// <c>electron.menu</c>: the app's menu bar as the desktop driver reads it on macOS, and the path of labels
/// <c>electron.menu.click()</c> names, matched against it. Port of upstream's <c>menu.ts</c>; the free functions are static members
/// here (.NET-only holder name: C# has no free functions), and a path level is a <see cref="TextMatch"/> — upstream's
/// <c>string | RegExp</c>, as <see cref="WindowMatcher"/> ports it — tested against the label as read, with no whitespace
/// normalization and no sticky or global state, which .NET regular expressions do not carry.
/// </summary>
internal static class Menu
{
    /// <summary>Whether a native press takes the shortcut: not one that quits, logs out, or force-quits.</summary>
    private static bool Pressable(string shortcut)
    {
        try
        {
            _ = NativeKeys.NativeCombo(shortcut);
            return true;
        }
        catch (EngineException)
        {
            return false;
        }
    }

    /// <summary>The menu bar as a test reads it, with a <c>shortcut</c> only where a native press can press it. Upstream's <c>menuItems</c>.</summary>
    public static IReadOnlyList<ElectronMenuItem> MenuItems(IReadOnlyList<RawMenuItem> raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        return
        [
            .. raw.Select(item => new ElectronMenuItem(
                item.Title,
                item.Enabled,
                item.Checked,
                item.Shortcut is { } shortcut && Pressable(shortcut) ? shortcut : null,
                item.Submenu is { } submenu ? MenuItems(submenu) : null
            )),
        ];
    }

    private static bool Matches(string label, TextMatch pattern) =>
        pattern.Text is not null ? label == pattern.Text : pattern.Pattern!.IsMatch(label);

    /// <summary>How a path level is shown in a reason: a string as itself, a regular expression as <c>/pattern/flags</c>, as upstream's <c>String(pattern)</c> shows it.</summary>
    internal static string PatternText(TextMatch pattern)
    {
        if (pattern.Text is not null)
        {
            return pattern.Text;
        }

        var regex = pattern.Pattern!;
        var flags = "";
        if ((regex.Options & RegexOptions.IgnoreCase) != 0)
        {
            flags += "i";
        }

        if ((regex.Options & RegexOptions.Multiline) != 0)
        {
            flags += "m";
        }

        if ((regex.Options & RegexOptions.Singleline) != 0)
        {
            flags += "s";
        }

        return $"/{regex}/{flags}";
    }

    /// <summary>Quotes a label as upstream's <c>JSON.stringify</c> does: non-ASCII stays as it is, rather than <c>\\u</c>-escaped as the default encoder writes it.</summary>
    private static readonly JsonSerializerOptions s_json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string Quoted(IEnumerable<string> path) =>
        string.Join(" > ", path.Select(label => JsonSerializer.Serialize(label, s_json)));

    /// <summary>
    /// Matches a path, one string (exact) or regular expression per level from the menu bar down, reading only the menus on it:
    /// <paramref name="readLevel"/> answers the items of the menu the labels matched so far open. The item it ends on must be
    /// enabled and run something rather than open a submenu. Upstream's <c>matchMenuPath</c>.
    /// </summary>
    public static async Task<MenuMatch> MatchMenuPathAsync(
        Func<IReadOnlyList<string>, Task<IReadOnlyList<RawMenuLevelItem>>> readLevel,
        IReadOnlyList<TextMatch> path
    )
    {
        ArgumentNullException.ThrowIfNull(readLevel);
        ArgumentNullException.ThrowIfNull(path);
        var labels = new List<string>();
        var titles = new List<IReadOnlyList<string>>();
        for (var index = 0; index < path.Count; index++)
        {
            var pattern = path[index];
            var level = await readLevel([.. labels]).ConfigureAwait(false);
            titles.Add([.. level.Select(item => item.Title)]);
            var found = level.Where(item => Matches(item.Title, pattern)).ToList();
            var shown = Quoted([.. labels, PatternText(pattern)]);
            if (found.Count > 1)
            {
                return new MenuMatch.Ambiguous(
                    $"{shown} matches {found.Count} items ({string.Join(", ", found.Select(item => JsonSerializer.Serialize(item.Title, s_json)))}): name one exactly"
                );
            }

            if (found.Count == 0)
            {
                return new MenuMatch.None($"the menu has no item {shown}");
            }

            var item = found[0];
            labels.Add(item.Title);
            var last = index == path.Count - 1;
            if (!last && !item.HasSubmenu)
            {
                return new MenuMatch.None($"{Quoted(labels)} opens no submenu");
            }

            if (last && item.HasSubmenu)
            {
                return new MenuMatch.None($"{Quoted(labels)} opens a submenu: name an item in it");
            }

            if (last && !item.Enabled)
            {
                return new MenuMatch.None($"{Quoted(labels)} is disabled");
            }
        }

        return new MenuMatch.Item(labels, titles);
    }

    /// <summary>
    /// <c>electron.menu.click(path)</c> within its budget: reads the menus on the path until it names an enabled item that runs
    /// something, then presses it. The driver checks each level against the read the path was matched on as it presses: when the
    /// menu changed in between, it presses nothing, and the path is matched again on a new read. A path one read matches twice is
    /// <c>INVALID_ARGUMENT</c>; one that never matches is <c>NOT_ACTIONABLE</c> at the wait's end, with the last reason. Upstream's
    /// <c>pressMenuPath</c>.
    /// </summary>
    public static async Task PressMenuPathAsync(
        IDesktopDriver driver,
        Budget budget,
        int pid,
        IReadOnlyList<TextMatch> path
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(path);
        var reason = "the menu bar was not read in time";
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = budget.Waits,
                    Clock = budget.Clock,
                    Token = budget.Operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        MenuMatch match;
                        try
                        {
                            match = await MatchMenuPathAsync(
                                    labels =>
                                        DesktopDriverCalls.DriverCallAsync(driver, budget, false, call =>
                                            driver.MenuLevelAsync(
                                                new MenuLevelRequest(pid, [.. labels], call.TimeoutMs)
                                            )
                                        ),
                                    path
                                )
                                .ConfigureAwait(false);
                        }
                        catch (EngineException cause) when (cause.Code == EngineErrorCodes.NotActionable)
                        {
                            // An app still starting has no menu bar yet, a busy one may not answer, and a menu may change
                            // between two reads: read again.
                            reason = cause.Message;
                            return false;
                        }

                        if (match is MenuMatch.Ambiguous ambiguous)
                        {
                            throw new TestException("INVALID_ARGUMENT", $"electron.menu.click: {ambiguous.Reason}");
                        }

                        if (match is MenuMatch.None none)
                        {
                            reason = none.Reason;
                            return false;
                        }

                        var item = (MenuMatch.Item)match;
                        try
                        {
                            await DesktopDriverCalls
                                .DriverCallAsync(driver, budget, true, call =>
                                    driver.MenuClickAsync(
                                        new MenuClickRequest(
                                            pid,
                                            item.Labels,
                                            item.Titles,
                                            call.InputId,
                                            call.TimeoutMs
                                        )
                                    )
                                )
                                .ConfigureAwait(false);
                        }
                        catch (EngineException cause) when (cause.Code == EngineErrorCodes.NotActionable)
                        {
                            // Refused with nothing pressed: a level of the path changed since the read, or the item went
                            // or was disabled.
                            reason = cause.Message;
                            return false;
                        }

                        return true;
                    },
                    OnTimeout = _ => ElectronErrors.NotActionable($"electron.menu.click: {reason}"),
                }
            )
            .ConfigureAwait(false);
    }
}
