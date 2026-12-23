// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The command a <c>server()</c> starts: a program and its arguments, never a shell line. The executable is started directly and each
/// argument is passed as it is.
/// </summary>
internal sealed class CommandConfig
{
    /// <summary>The program to start. Required.</summary>
    public required string Executable { get; init; }

    /// <summary>Its arguments, passed one by one.</summary>
    public IReadOnlyList<string>? Args { get; init; }

    /// <summary>The working directory, relative to the config's directory. Unset, that directory.</summary>
    public string? Cwd { get; init; }

    /// <summary>Variables the process gets, on top of <see cref="InheritEnv"/>.</summary>
    public IReadOnlyDictionary<string, string>? Env { get; init; }

    /// <summary>
    /// Variable names, or prefixes ending in <c>*</c>, copied from the environment of the run. The process gets only these,
    /// <see cref="Env"/>, and <c>PATH</c>, <c>HOME</c>, <c>TMPDIR</c>, <c>TMP</c>, <c>TEMP</c>, <c>SystemRoot</c>, and <c>COMSPEC</c>.
    /// </summary>
    public IReadOnlyList<string>? InheritEnv { get; init; }

    /// <summary>How long the app has to become ready. 60 seconds when unset.</summary>
    public TimeSpan? StartupTimeout { get; init; }

    /// <summary>How long the app has to stop before it is killed. 10 seconds when unset.</summary>
    public TimeSpan? ShutdownTimeout { get; init; }

    /// <summary>A file inside the config's directory that takes the output of the process, appended to across runs.</summary>
    public string? Log { get; init; }

    /// <summary>Attach to an app that already answers at the readiness URL instead of failing. Ignored in CI.</summary>
    public bool? ReuseExisting { get; init; }
}

/// <summary>
/// The checks of a command's values (upstream's <c>config/command.ts</c>), so the rest only ever sees checked values.
/// </summary>
internal static partial class Command
{
    private const long MaxTimerMs = int.MaxValue;

    /// <summary>A <c>log</c> must be a file inside the project root: a log outside it would let config write anywhere (upstream's <c>checkLog</c>).</summary>
    public static void CheckLog(CommandConfig command, string label, string projectRoot)
    {
        if (command.Log is { } log && !Paths.InsideProjectRoot(projectRoot, Path.GetFullPath(log, projectRoot)))
        {
            throw Invalid(label + ".log must be a file inside the project root, got " + JsonSerializer.Serialize(log));
        }
    }

    /// <summary>A value as the author wrote it, for messages that quote the offending input (upstream's <c>describeValue</c>).</summary>
    internal static string DescribeValue(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => JsonSerializer.Serialize(value.GetString()),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => "null",
            JsonValueKind.Array => "an array",
            _ => "an object",
        };

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", message);

    /// <summary>
    /// One <c>inheritEnv</c> entry: a variable name, or a prefix ending in <c>*</c> (upstream's <c>inheritPattern</c>). A <c>*</c> anywhere
    /// else, an <c>=</c> or whitespace, and a bare <c>*</c> are <c>INVALID_CONFIG</c>; a bare <c>*</c> would pass every variable, model keys
    /// included.
    /// </summary>
    internal static string InheritPattern(string? text, string label)
    {
        if (text is null)
        {
            throw Invalid(label + " must be a string, got null");
        }

        if (text == "*")
        {
            throw Invalid(
                label
                    + " cannot be \"*\": it would pass every variable to the app, model keys included; list the names or prefixes it needs"
            );
        }

        if (!InheritName().IsMatch(text))
        {
            throw Invalid(
                label
                    + " must be a variable name or a prefix ending in * (such as \"STRIPE_*\"), got "
                    + JsonSerializer.Serialize(text)
            );
        }

        return text;
    }

    /// <summary>The <c>args</c> of a command given as strings: no null entry (upstream's <c>commandArgs</c>).</summary>
    internal static IReadOnlyList<string> CommandArgs(IReadOnlyList<string>? args, string label) =>
        args is null
            ? throw Invalid(label + " must be an array of strings")
            : args.Select(
                    (item, index) =>
                        item is null
                            ? throw Invalid(label + "[" + Number(index) + "] must be a string, got null")
                            : NoPortPlaceholder(item, label + "[" + Number(index) + "]")
                )
                .ToList()
                .AsReadOnly();

    /// <summary>The variables of a command: a null value is dropped, so the process keeps what it inherits (upstream's <c>envVariables</c>).</summary>
    internal static IReadOnlyDictionary<string, string> EnvVariables(IReadOnlyDictionary<string, string?> env) =>
        new ReadOnlyDictionary<string, string>(
            env.Where(entry => entry.Value is not null)
                .ToDictionary(
                    entry => entry.Key,
                    entry => NoPortPlaceholder(entry.Value!, "server().env." + entry.Key),
                    StringComparer.Ordinal
                )
        );

    // A `server()` takes no placeholder: its port reaches a function (upstream's `commandString`).
    private static string NoPortPlaceholder(string value, string label) =>
        value.Contains("{port}", StringComparison.Ordinal)
            ? throw Invalid(
                label
                    + " uses {port}, which is not a placeholder; build the value from context.Port in ArgsFunction or EnvFunction"
            )
            : value;

    internal static TimeSpan? PositiveMs(JsonElement? value, string label)
    {
        if (value is not { } raw)
        {
            return null;
        }

        // JS numbers: `1e3` is 1000, and anything past 2^53 - 1 is not a safe integer (upstream's Number.isSafeInteger).
        if (
            raw.ValueKind != JsonValueKind.Number
            || !raw.TryGetDouble(out var number)
            || !double.IsInteger(number)
            || Math.Abs(number) > 9007199254740991d
            || number <= 0
        )
        {
            throw Invalid(label + " must be a positive safe integer of milliseconds, got " + DescribeValue(raw));
        }

        var ms = (long)number;

        // A .NET timer cannot wait longer than int.MaxValue milliseconds.
        return ms > MaxTimerMs
            ? throw Invalid(
                label
                    + " must be at most "
                    + MaxTimerMs.ToString(CultureInfo.InvariantCulture)
                    + " milliseconds, got "
                    + ms.ToString(CultureInfo.InvariantCulture)
            )
            : TimeSpan.FromMilliseconds(ms);
    }

    /// <summary>
    /// Upstream's <c>timerMs</c> for a flag (<c>--action-timeout</c>, <c>--assertion-timeout</c>): the same bounds as the config key it replaces, a
    /// positive safe integer a timer can wait. Null stays null.
    /// </summary>
    internal static TimeSpan? PositiveMsFlag(double? value, string label)
    {
        if (value is not { } number)
        {
            return null;
        }

        var shown = number.ToString("R", CultureInfo.InvariantCulture);
        if (!double.IsInteger(number) || Math.Abs(number) > 9007199254740991d || number <= 0)
        {
            throw Invalid(label + " must be a positive safe integer of milliseconds, got " + shown);
        }

        return number > MaxTimerMs
            ? throw Invalid(
                label
                    + " must be at most "
                    + MaxTimerMs.ToString(CultureInfo.InvariantCulture)
                    + " milliseconds, got "
                    + shown
            )
            : TimeSpan.FromMilliseconds(number);
    }

    [GeneratedRegex(@"\A[^*=\s]+\*?\z", RegexOptions.CultureInvariant)]
    private static partial Regex InheritName();
}
