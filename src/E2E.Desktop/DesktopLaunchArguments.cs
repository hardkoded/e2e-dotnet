// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// Launch arguments after the checks: a list of strings, or an object of argument name to value (upstream's <c>ResolvedLaunchArguments</c>,
/// <c>readonly string[] | LaunchArgumentValues</c>). Exactly one of <see cref="List"/> and <see cref="Values"/> is set. .NET-only holder: C# has no union type.
/// </summary>
public sealed class ResolvedLaunchArguments
{
    internal ResolvedLaunchArguments(
        IReadOnlyList<string>? list,
        IReadOnlyDictionary<string, LaunchArgumentValue>? values
    )
    {
        List = list;
        Values = values;
    }

    /// <summary>The arguments as a list of strings, or null for the object form.</summary>
    public IReadOnlyList<string>? List { get; }

    /// <summary>The arguments as an object of argument name to value, in declaration order, or null for the list form.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue>? Values { get; }

    /// <summary>The list form of <paramref name="list"/>.</summary>
    public static ResolvedLaunchArguments Of(IReadOnlyList<string> list) => new(list, null);

    /// <summary>The object form of <paramref name="values"/>.</summary>
    public static ResolvedLaunchArguments Of(IReadOnlyDictionary<string, LaunchArgumentValue> values) =>
        new(null, values);
}

/// <summary>
/// A desktop target's <c>app.launchArguments</c>: the shape check at config load, and the object form spelled as macOS user defaults (upstream's
/// <c>desktop/src/launch-arguments.ts</c>: <c>checkLaunchArguments</c>, <c>appleUserDefaults</c>, <c>launchArgumentList</c>). .NET-only holder name: C# has no free functions.
/// </summary>
public static partial class DesktopLaunchArguments
{
    private const double MaxSafeInteger = 9007199254740991;

    private const string Shape =
        "an array of strings or an object of argument name to string, number, boolean, or array of strings";

    /// <summary>The process arguments of a macOS launch: upstream's <c>launchArgumentList(app, 'macos')</c>. .NET-only overload, kept for callers that drive a Mac.</summary>
    public static IReadOnlyList<string> LaunchArgumentList(EngineAppInfo app) => LaunchArgumentList(app, "macos");

    /// <summary>
    /// The process arguments of a launch on <paramref name="platform"/>: the target's list as it is, and on macOS its object spelled as Apple
    /// user defaults (<c>-name value</c>), as <c>NSUserDefaults</c> reads them. An object on Windows is <c>INVALID_CONFIG</c>, which has no such
    /// reader. Upstream's <c>launchArgumentList</c>.
    /// </summary>
    public static IReadOnlyList<string> LaunchArgumentList(EngineAppInfo app, string platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        // Upstream's `desktopApp` checks the declaration wherever the engine reads it, so a target that skipped `validate` is held to it too.
        var launchArguments = CheckLaunchArguments(
            "app.launchArguments",
            app.LaunchArguments,
            app.LaunchArgumentValues?.ToDictionary(
                pair => pair.Key,
                pair => (LaunchArgumentValue?)pair.Value,
                StringComparer.Ordinal
            )
        );
        if (launchArguments is null)
        {
            return [];
        }

        if (launchArguments.Values is not null && platform != "macos")
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.launchArguments is an object, which only a macOS app reads; a Windows desktop() target takes a list of command-line arguments"
            );
        }

        return AppleUserDefaults(launchArguments);
    }

    /// <summary>
    /// Checks launch arguments as declared in code: a list of strings, or an object of argument name (non-empty, no leading dash, no control characters, no
    /// whitespace but spaces inside it) to string, finite number below 2^53 in magnitude, boolean, or list of strings, none holding a NUL character. A
    /// null value is the entry left out. A malformed one fails with <c>INVALID_CONFIG</c>. Declaring both <paramref name="list"/> and <paramref name="values"/> is refused: .NET-only, since upstream's
    /// one property holds one form.
    /// </summary>
    public static ResolvedLaunchArguments? CheckLaunchArguments(
        string label,
        IReadOnlyList<string>? list,
        IReadOnlyDictionary<string, LaunchArgumentValue?>? values
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        if (list is not null && values is not null)
        {
            throw Fail(
                label
                    + " is declared as both a list and an object of values: declare one of LaunchArguments and LaunchArgumentValues"
            );
        }

        if (list is not null)
        {
            for (var index = 0; index < list.Count; index++)
            {
                if (list[index] is null)
                {
                    throw Fail($"{label} must be {Shape}; item {index} is null");
                }

                if (list[index].Contains('\0', StringComparison.Ordinal))
                {
                    throw Fail($"{label} item {index} holds a NUL character");
                }
            }

            return ResolvedLaunchArguments.Of(list);
        }

        if (values is null)
        {
            return null;
        }

        var entries = new Dictionary<string, LaunchArgumentValue>(StringComparer.Ordinal);
        foreach (var (name, declared) in values)
        {
            if (declared is not { } value)
            {
                continue;
            }

            CheckName(label, name);
            switch (value.Kind)
            {
                case LaunchArgumentValueKind.Number:
                    CheckNumber(label, name, value.Number!.Value);
                    break;
                case LaunchArgumentValueKind.List:
                    for (var index = 0; index < value.Items!.Count; index++)
                    {
                        if (value.Items[index] is null)
                        {
                            throw Fail(
                                $"{label}.{name} must be a string, number, boolean, or array of strings; item {index} is null"
                            );
                        }
                    }

                    break;
            }

            CheckNul(label, name, value);
            entries[name] = value;
        }

        return ResolvedLaunchArguments.Of(new ReadOnlyDictionary<string, LaunchArgumentValue>(entries));
    }

    /// <summary>
    /// Launch arguments as Apple process arguments. A list stays as it is. An object becomes <c>-name value</c> for each entry, as
    /// <c>NSUserDefaults</c> reads it: <c>YES</c> or <c>NO</c> for a boolean, an old-style plist array for a list, and a quoted plist string for a
    /// value the parser would otherwise misread, such as <c>(draft)</c> or <c>-1</c>. Upstream's <c>appleUserDefaults</c>.
    /// </summary>
    public static IReadOnlyList<string> AppleUserDefaults(ResolvedLaunchArguments launchArguments)
    {
        ArgumentNullException.ThrowIfNull(launchArguments);
        if (launchArguments.List is { } list)
        {
            return list;
        }

        var arguments = new List<string>();
        foreach (var (name, value) in launchArguments.Values!)
        {
            arguments.Add("-" + name);
            arguments.Add(AppleUserDefault(value));
        }

        return arguments;
    }

    private static string AppleUserDefault(LaunchArgumentValue value) =>
        value.Kind switch
        {
            LaunchArgumentValueKind.Boolean => value.Flag == true ? "YES" : "NO",
            LaunchArgumentValueKind.List => "(" + string.Join(", ", value.Items!.Select(PlistString)) + ")",
            _ => PlistString(value.ToString()),
        };

    /// <summary>An old-style plist string: bare when its characters allow and it does not open a <c>//</c> comment, else quoted with <c>\</c> and <c>"</c> escaped.</summary>
    private static string PlistString(string item) =>
        PlistUnquoted().IsMatch(item) && !item.StartsWith("//", StringComparison.Ordinal)
            ? item
            : "\""
                + item.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
                + "\"";

    /// <summary>What an old-style plist string may hold unquoted. <c>NSUserDefaults</c> reads a bare value that starts with <c>-</c> as the next argument's name.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_$/:.][A-Za-z0-9_$/:.-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlistUnquoted();

    private static void CheckName(string label, string name)
    {
        if (name.Length == 0)
        {
            throw Fail($"{label} has an empty argument name");
        }

        if (name.Any(IsControlOrNonSpaceWhitespace))
        {
            throw Fail(
                $"{label} argument name {Quote(name)} must have no control characters and no whitespace other than a space"
            );
        }

        if (name[0] == ' ' || name[^1] == ' ')
        {
            throw Fail($"{label} argument name {Quote(name)} must not start or end with a space");
        }

        if (name[0] == '-')
        {
            throw Fail($"{label} argument name {Quote(name)} starts with a dash; remove the dash, the engine adds it");
        }
    }

    /// <summary>What an argument name may not hold (upstream's <c>CONTROL_OR_NON_SPACE_WHITESPACE</c>): a control character, or whitespace other than a plain space.</summary>
    private static bool IsControlOrNonSpaceWhitespace(char character) =>
        character != ' ' && (char.IsWhiteSpace(character) || char.IsControl(character) || character == '\uFEFF');

    private static void CheckNumber(string label, string name, double number)
    {
        if (double.IsFinite(number) && Math.Abs(number) <= MaxSafeInteger)
        {
            return;
        }

        var described =
            double.IsNaN(number) ? "NaN"
            : double.IsFinite(number) ? "a number beyond 2^53 - 1"
            : number > 0 ? "Infinity"
            : "-Infinity";
        throw Fail($"{label}.{name} must be a string, number, boolean, or array of strings, got {described}");
    }

    private static void CheckNul(string label, string name, LaunchArgumentValue value)
    {
        var holds = value.Kind switch
        {
            LaunchArgumentValueKind.String => value.Text!.Contains('\0', StringComparison.Ordinal),
            LaunchArgumentValueKind.List => value.Items!.Any(item => item.Contains('\0', StringComparison.Ordinal)),
            _ => false,
        };
        if (holds)
        {
            throw Fail($"{label}.{name} holds a NUL character");
        }
    }

    /// <summary>.NET-only: JavaScript's <c>JSON.stringify</c> of a string, which upstream's messages use to quote an argument name.</summary>
    private static string Quote(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (var character in text)
        {
            quoted.Append(
                character switch
                {
                    '"' => "\\\"",
                    '\\' => "\\\\",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\t' => "\\t",
                    '\b' => "\\b",
                    '\f' => "\\f",
                    < ' ' => "\\u" + ((int)character).ToString("x4", CultureInfo.InvariantCulture),
                    _ => character.ToString(),
                }
            );
        }

        return quoted.Append('"').ToString();
    }

    private static ConfigurationException Fail(string message) => new("INVALID_CONFIG", message);
}
