// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace E2E.Mobile;

/// <summary>
/// Launch arguments after the checks: a list of strings, or an object of argument name to value (upstream's <c>ResolvedLaunchArguments</c> in <c>mobile/src/launch-arguments.ts</c>,
/// <c>readonly string[] | Record&lt;string, LaunchArgumentValue&gt;</c>). Exactly one of <see cref="List"/> and <see cref="Values"/> is set. .NET-only holder: C# has no union type.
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
/// What a device does with launch arguments (upstream's <c>mobile/src/launch-arguments.ts</c>: <c>launchArgumentsForOpen</c>,
/// <c>assertLaunchArgumentsFor</c>, <c>launchArgumentList</c>, <c>checkLaunchArguments</c>, <c>appleUserDefaults</c>). .NET-only holder name: C# has no free functions.
/// </summary>
public static partial class DeviceLaunchArguments
{
    /// <summary>The Apple user-defaults arguments a suite is likely to set; Android reads none of them. A name not listed here passes.</summary>
    private static readonly HashSet<string> IosOnlyArguments = new(StringComparer.Ordinal)
    {
        "AppleLanguages",
        "AppleLocale",
        "AppleKeyboards",
        "AppleMeasurementUnits",
        "AppleMetricUnits",
        "AppleTemperatureUnit",
        "AppleFirstWeekday",
        "AppleTextDirection",
        "AppleICUForce24HourTime",
        "AppleICUForce12HourTime",
        "NSDoubleLocalizedStrings",
        "NSShowNonLocalizedStrings",
        "NSForceRightToLeftWritingDirection",
    };

    /// <summary>Java's <c>int</c> range; <c>am start</c> parses <c>--ei</c> with <c>Integer.parseInt</c>.</summary>
    private const double Int32Min = int.MinValue;

    private const double Int32Max = int.MaxValue;

    private const double MaxSafeInteger = 9007199254740991;

    private const string Shape =
        "an array of strings or an object of argument name to string, number, boolean, or array of strings";

    /// <summary>
    /// The launch arguments of one <c>context.openApp</c>: checked as declared, and against the platform. A test's own launch fails with
    /// <c>INVALID_ARGUMENT</c>. Upstream's <c>launchArgumentsForOpen</c>.
    /// </summary>
    public static ResolvedLaunchArguments? LaunchArgumentsForOpen(
        MobilePlatform platform,
        IReadOnlyList<string>? list,
        IReadOnlyDictionary<string, LaunchArgumentValue?>? values
    )
    {
        const string label = "context.openApp({ launchArguments })";
        var launchArguments = CheckLaunchArguments(label, list, values, "INVALID_ARGUMENT");
        AssertLaunchArgumentsFor(platform, label, launchArguments, "INVALID_ARGUMENT");
        return launchArguments;
    }

    /// <summary>
    /// Refuses an object Android cannot carry as declared: one of Apple's arguments, or a list <c>am start</c> would read back changed.
    /// <c>--esa</c> splits its value on every comma and keeps a backslash before one, so an item holds no comma and ends in no backslash; an empty
    /// value arrives as one empty item, so neither the list nor an item is empty. Upstream's <c>assertLaunchArgumentsFor</c>.
    /// </summary>
    public static void AssertLaunchArgumentsFor(
        MobilePlatform platform,
        string label,
        ResolvedLaunchArguments? launchArguments,
        string code = "INVALID_CONFIG"
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        if (platform != MobilePlatform.Android || launchArguments?.Values is not { } values)
        {
            return;
        }

        foreach (var (name, value) in values)
        {
            if (IosOnlyArguments.Contains(name))
            {
                throw Fail(
                    code,
                    $"{label}.{name} is an iOS launch argument, and Android reads none of Apple's; set the device's language before the run, or language and locale on a hosted device provider"
                );
            }

            if (value.Kind != LaunchArgumentValueKind.List)
            {
                continue;
            }

            if (AndroidListProblem(value.Items!) is { } problem)
            {
                throw Fail(code, $"{label}.{name} {problem}: am start splits a list extra on commas");
            }
        }
    }

    /// <summary>The process arguments of a launch on <paramref name="platform"/>; null for none. Upstream's <c>launchArgumentList</c>.</summary>
    public static IReadOnlyList<string>? LaunchArgumentList(
        MobilePlatform platform,
        ResolvedLaunchArguments? launchArguments
    )
    {
        if (launchArguments is null)
        {
            return null;
        }

        var list =
            platform == MobilePlatform.Android ? AndroidArguments(launchArguments) : AppleUserDefaults(launchArguments);
        return list.Count == 0 ? null : list;
    }

    private static string? AndroidListProblem(IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            return "is an empty list, which Android reads as one empty item";
        }

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item.Length == 0)
            {
                return $"item {index} is empty";
            }

            if (item.Contains(',', StringComparison.Ordinal))
            {
                return $"item {index} holds a comma";
            }

            if (item.EndsWith('\\'))
            {
                return $"item {index} ends in a backslash";
            }
        }

        return null;
    }

    private static IReadOnlyList<string> AndroidArguments(ResolvedLaunchArguments launchArguments) =>
        launchArguments.List ?? [.. launchArguments.Values!.SelectMany(pair => AndroidExtra(pair.Key, pair.Value))];

    /// <summary>
    /// The extra of the value's type, so the app reads it with the matching <c>Intent</c> getter: <c>--ez</c> boolean, <c>--ei</c> int, <c>--el</c>
    /// long, <c>--ef</c> float, <c>--es</c> string, and <c>--esa</c> for a list, whose items <c>am</c> splits on commas.
    /// </summary>
    private static string[] AndroidExtra(string name, LaunchArgumentValue value) =>
        value.Kind switch
        {
            LaunchArgumentValueKind.Boolean => ["--ez", name, value.ToString()],
            LaunchArgumentValueKind.Number => [AndroidNumberFlag(value.Number!.Value), name, value.ToString()],
            LaunchArgumentValueKind.String => ["--es", name, value.ToString()],
            _ => ["--esa", name, value.ToString()],
        };

    private static string AndroidNumberFlag(double value)
    {
        if (Math.Floor(value) != value)
        {
            return "--ef";
        }

        return value is >= Int32Min and <= Int32Max ? "--ei" : "--el";
    }

    /// <summary>
    /// Checks launch arguments as declared in code: a list of strings, or an object of argument name (non-empty, no leading dash, no control characters, no
    /// whitespace but spaces inside it) to string, finite number below 2^53 in magnitude, boolean, or list of strings, none holding a NUL character. A
    /// null value is the entry left out. <paramref name="code"/> picks the error: a target's config fails with <c>INVALID_CONFIG</c>, a test's own
    /// launch with <c>INVALID_ARGUMENT</c>. Declaring both <paramref name="list"/> and <paramref name="values"/> is refused: .NET-only, since upstream's
    /// one property holds one form.
    /// </summary>
    public static ResolvedLaunchArguments? CheckLaunchArguments(
        string label,
        IReadOnlyList<string>? list,
        IReadOnlyDictionary<string, LaunchArgumentValue?>? values,
        string code = "INVALID_CONFIG"
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        if (list is not null && values is not null)
        {
            throw Fail(
                code,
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
                    throw Fail(code, $"{label} must be {Shape}; item {index} is null");
                }

                if (list[index].Contains('\0', StringComparison.Ordinal))
                {
                    throw Fail(code, $"{label} item {index} holds a NUL character");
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

            CheckName(code, label, name);
            switch (value.Kind)
            {
                case LaunchArgumentValueKind.Number:
                    CheckNumber(code, label, name, value.Number!.Value);
                    break;
                case LaunchArgumentValueKind.List:
                    for (var index = 0; index < value.Items!.Count; index++)
                    {
                        if (value.Items[index] is null)
                        {
                            throw Fail(
                                code,
                                $"{label}.{name} must be a string, number, boolean, or array of strings; item {index} is null"
                            );
                        }
                    }

                    break;
            }

            CheckNul(code, label, name, value);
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

    private static void CheckName(string code, string label, string name)
    {
        if (name.Length == 0)
        {
            throw Fail(code, $"{label} has an empty argument name");
        }

        if (name.Any(IsControlOrNonSpaceWhitespace))
        {
            throw Fail(
                code,
                $"{label} argument name {JsonText.Quote(name)} must have no control characters and no whitespace other than a space"
            );
        }

        if (name[0] == ' ' || name[^1] == ' ')
        {
            throw Fail(code, $"{label} argument name {JsonText.Quote(name)} must not start or end with a space");
        }

        if (name[0] == '-')
        {
            throw Fail(
                code,
                $"{label} argument name {JsonText.Quote(name)} starts with a dash; remove the dash, the engine adds it"
            );
        }
    }

    /// <summary>What an argument name may not hold (upstream's <c>CONTROL_OR_NON_SPACE_WHITESPACE</c>): a control character, or whitespace other than a plain space.</summary>
    private static bool IsControlOrNonSpaceWhitespace(char character) =>
        character != ' ' && (char.IsWhiteSpace(character) || char.IsControl(character) || character == '\uFEFF');

    private static void CheckNumber(string code, string label, string name, double number)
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
        throw Fail(code, $"{label}.{name} must be a string, number, boolean, or array of strings, got {described}");
    }

    private static void CheckNul(string code, string label, string name, LaunchArgumentValue value)
    {
        var holds = value.Kind switch
        {
            LaunchArgumentValueKind.String => value.Text!.Contains('\0', StringComparison.Ordinal),
            LaunchArgumentValueKind.List => value.Items!.Any(item => item.Contains('\0', StringComparison.Ordinal)),
            _ => false,
        };
        if (holds)
        {
            throw Fail(code, $"{label}.{name} holds a NUL character");
        }
    }

    private static Exception Fail(string code, string message) =>
        code == "INVALID_CONFIG" ? new ConfigurationException(code, message) : new TestException(code, message);
}
