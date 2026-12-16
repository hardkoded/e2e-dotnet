// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop.Tests.LaunchArguments;

/// <summary><c>describe('checkLaunchArguments')</c> of <c>packages/desktop/tests/unit/launch-arguments.test.ts</c>.</summary>
public sealed class CheckLaunchArgumentsTests
{
    private const string Shape =
        "app.launchArguments must be an array of strings or an object of argument name to string, number, boolean, or array of strings";

    private const string ValueShape = "must be a string, number, boolean, or array of strings";

    /// <summary>
    /// Partial: the port types the declaration, so a string, a null, a Map, a <c>Date</c>, a nested object, a sparse array, and a non-string list item
    /// cannot be written to the check; <c>e2e.config.json</c> refuses them as it reads the JSON (<c>LaunchArgumentsJson</c>, .NET-only).
    /// </summary>
    [Fact]
    public void Partial_Checks_launch_arguments_as_an_object_of_name_to_string_number_boolean_or_list_of_strings_and_leaves_out_an_undefined_value()
    {
        var launchArguments = Check(
            ("AppleLanguages", new[] { "fr" }),
            ("AppleLocale", "fr_FR"),
            ("e2e", true),
            ("retries", 3),
            ("skipOnboarding", null)
        );
        Assert.Equal(["AppleLanguages", "AppleLocale", "e2e", "retries"], launchArguments!.Values!.Keys);
        Assert.Equal(["fr"], launchArguments.Values["AppleLanguages"].Items);
        Assert.Equal("fr_FR", launchArguments.Values["AppleLocale"].Text);
        Assert.Equal(true, launchArguments.Values["e2e"].Flag);
        Assert.Equal(3d, launchArguments.Values["retries"].Number);
        Assert.Empty(Check()!.Values!);
        Assert.Equal(
            ["0, 0, 200, 600"],
            Check(("NSSplitView Subview Frames Main", new[] { "0, 0, 200, 600" }))!
                .Values!["NSSplitView Subview Frames Main"]
                .Items
        );

        Assert.Equal("app.launchArguments has an empty argument name", Fail(("", "x")));
        foreach (var name in new[] { " AppleLocale", "AppleLocale " })
        {
            Assert.Equal(
                $"app.launchArguments argument name \"{name}\" must not start or end with a space",
                Fail((name, "fr_FR"))
            );
        }

        foreach (var name in new[] { "Apple\tLocale", "Apple\u00a0Locale", "Apple\u2028Locale" })
        {
            var quoted = name == "Apple\tLocale" ? "\"Apple\\tLocale\"" : $"\"{name}\"";
            Assert.Equal(
                $"app.launchArguments argument name {quoted} must have no control characters and no whitespace other than a space",
                Fail((name, "fr_FR"))
            );
        }

        Assert.Equal(
            "app.launchArguments argument name \"-AppleLocale\" starts with a dash; remove the dash, the engine adds it",
            Fail(("-AppleLocale", "fr_FR"))
        );
        Assert.Contains(
            "argument name \"a\\u0000b\" must have no control characters and no whitespace other than a space",
            Fail(("a\0b", "x")),
            StringComparison.Ordinal
        );
        Assert.Equal("app.launchArguments.env holds a NUL character", Fail(("env", "a\0")));
        Assert.Equal("app.launchArguments.tags holds a NUL character", Fail(("tags", new[] { "a", "b\0" })));
        Assert.Equal(
            "app.launchArguments item 1 holds a NUL character",
            Assert
                .Throws<ConfigurationException>(() =>
                    DesktopLaunchArguments.CheckLaunchArguments("app.launchArguments", ["-a", "b\0"], null)
                )
                .Message
        );

        Assert.Equal($"app.launchArguments.retries {ValueShape}, got NaN", Fail(("retries", double.NaN)));
        Assert.Equal(
            $"app.launchArguments.retries {ValueShape}, got a number beyond 2^53 - 1",
            Fail(("retries", Math.Pow(2, 53)))
        );
        Assert.Equal($"app.launchArguments.ratio {ValueShape}, got a number beyond 2^53 - 1", Fail(("ratio", -1e300)));
        var edge = Check(("retries", Math.Pow(2, 53) - 1), ("ratio", -1.5))!.Values!;
        Assert.Equal(Math.Pow(2, 53) - 1, edge["retries"].Number);
        Assert.Equal(-1.5, edge["ratio"].Number);
    }

    /// <summary>.NET-only: a target that skipped <c>validate</c> (a <c>DesktopTest</c> fixture) is held to the same check where the engine reads the launch arguments.</summary>
    [Fact]
    public void Checks_the_launch_arguments_where_the_engine_reads_them_too()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            DesktopLaunchArguments.LaunchArgumentList(
                new EngineAppInfo
                {
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue> { ["-bad"] = true },
                }
            )
        );
        Assert.Equal(
            "app.launchArguments argument name \"-bad\" starts with a dash; remove the dash, the engine adds it",
            error.Message
        );
    }

    private static ResolvedLaunchArguments? Check(params (string Name, LaunchArgumentValue? Value)[] entries) =>
        DesktopLaunchArguments.CheckLaunchArguments(
            "app.launchArguments",
            null,
            entries.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal)
        );

    private static string Fail(params (string Name, LaunchArgumentValue? Value)[] entries) =>
        Assert.Throws<ConfigurationException>(() => Check(entries)).Message;
}
