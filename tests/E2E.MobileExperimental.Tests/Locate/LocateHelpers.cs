// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Subject = E2E.MobileExperimental.Locate;

namespace E2E.MobileExperimental.Tests.Locate;

/// <summary>The helpers of <c>packages/mobile-experimental/tests/unit/locate.test.ts</c>.</summary>
internal static class LocateHelpers
{
    public static LocatorExpression Query(string kind, string value) =>
        kind == "role" ? new() { Kind = kind, Role = value } : new() { Kind = kind, Value = value };

    public static List<string> Names(LocatorExpression expression) =>
        [
            .. Subject
                .ResolveExpression(expression, Project(SettingsNodes).Index, Platform.Ios)
                .Select(entry => entry.Node.Name ?? ""),
        ];

    public static List<string> TestIds(
        LocatorExpression expression,
        Platform platform = Platform.Android,
        IReadOnlyList<Node>? nodes = null
    ) =>
        [
            .. Subject
                .ResolveExpression(expression, Project(nodes ?? AndroidIdNodes).Index, platform)
                .Select(entry => entry.Node.TestId ?? ""),
        ];
}
