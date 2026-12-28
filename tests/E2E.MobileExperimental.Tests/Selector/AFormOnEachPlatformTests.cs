// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Selector;

namespace E2E.MobileExperimental.Tests.Selector;

/// <summary>
/// <c>describe('a form on each platform')</c> of <c>packages/mobile-experimental/tests/unit/selector.test.ts</c>, with its
/// <c>describe(platform)</c> blocks as theory rows.
/// </summary>
public sealed class AFormOnEachPlatformTests
{
    private static readonly Rect s_rect = new(0, 100, 200, 40);

    [Theory]
    [InlineData("ios")]
    [InlineData("android")]
    public void Matches_text_by_the_first_non_empty_label_value_or_identifier(string platform) =>
        Assert.Equal(["username-input"], Ids(platform, "text=username-input"));

    [Theory]
    [InlineData("ios", new[] { "username-input", "pin-input" })]
    [InlineData("android", new[] { "username-input", "pin-input", "notes-input" })]
    public void Matches_role_by_the_node_kind_not_the_getByRole_role(string platform, string[] fields)
    {
        Assert.Equal(fields, Ids(platform, "role=text-field"));
        Assert.Empty(Ids(platform, "role=textbox"));
    }

    [Fact]
    public void Rejects_a_ref_which_is_not_a_selector() =>
        Assert.Equal(
            "ENGINE_FAILURE",
            Assert.Throws<EngineException>(() => Subject.CompileSelector("@e3", Platform.Ios)).Code
        );

    private static IEnumerable<string?> Ids(string platform, string selector) =>
        Subject
            .CompileSelector(selector, platform == "ios" ? Platform.Ios : Platform.Android)(
                Project(Inputs(platform)).Index
            )
            .Select(entry => entry.Raw.Identifier);

    private static Node[] Inputs(string platform)
    {
        var ios = platform == "ios";
        Node Input(string iosRole, string identifier) =>
            new(ios ? iosRole : "android.widget.EditText")
            {
                Identifier = identifier,
                Editable = true,
                Rect = s_rect,
            };
        return
        [
            new(ios ? "StaticText" : "android.widget.TextView") { Label = "Username", Rect = s_rect },
            Input("TextField", "username-input"),
            Input("SecureTextField", "pin-input") with
            {
                Secure = true,
            },
            Input("TextView", "notes-input"),
            new(ios ? "Button" : "android.widget.Button") { Label = "Save", Rect = s_rect },
        ];
    }
}
