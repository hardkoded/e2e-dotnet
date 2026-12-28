// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>A key as the soft keyboard takes it. Upstream's <c>SoftKey</c>.</summary>
internal abstract record SoftKey
{
    internal sealed record Enter : SoftKey;

    internal sealed record Delete : SoftKey;

    internal sealed record Text(string Value) : SoftKey;
}

/// <summary>Upstream's <c>keyboard.ts</c>.</summary>
internal static class Keyboard
{
    public static bool? KeyboardShownIn(RawSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Keyboard is not KeyboardInfo.Unknown)
        {
            return snapshot.Keyboard is KeyboardInfo.Visible;
        }

        return Nodes.KeyboardOnScreen(snapshot.Nodes, snapshot.Viewport) ? true : null;
    }

    public static SoftKey SoftKeyFor(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var parsed = KeyGrammar.ParseKey(key)
            ?? throw Support.Unsupported(
                $"\"{key}\" is not a key: press takes one key in the form [Modifier+]...Key, a named key ({string.Join(", ", KeyGrammar.KeyNames)}) or one character"
            );
        if (parsed.Modifiers.Count > 0)
        {
            throw Support.Unsupported(
                $"a device surface cannot hold {string.Join('+', parsed.Modifiers)}; press the key alone"
            );
        }

        if (parsed.Character is { } character)
        {
            return new SoftKey.Text(character);
        }

        return parsed.Name switch
        {
            "Enter" => new SoftKey.Enter(),
            "Space" => new SoftKey.Text(" "),
            "Backspace" => new SoftKey.Delete(),
            _ => throw Support.Unsupported(
                $"a device surface cannot press {parsed.Name}; only Enter, Space, Backspace, and single characters reach the soft keyboard"
            ),
        };
    }

    public static bool TypesIntoNode(SemanticNode node, bool takesText)
    {
        ArgumentNullException.ThrowIfNull(node);
        return takesText && (node.Role != "combobox" || node.States?.Readonly == false);
    }

    public static bool DeletesFromNode(SemanticNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Role is "textbox" or "searchbox" || (node.Role == "combobox" && node.States?.Readonly == false);
    }

    public static string DescribeField(SemanticNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var role = node.Role ?? "unknown";
        if (node.States?.Disabled == true)
        {
            return $"a disabled {role}";
        }

        return node.States?.Readonly == true ? $"a read-only {role}" : role;
    }

    public static Task<Envelope<object?>> SendSoftKey(IOpenMobileDriver driver, SoftKey key, DriverCall call)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(key);
        return key is SoftKey.Text text
            ? driver.TypeText(new TypeParams { Text = text.Value, Sensitive = false }, call)
            : driver.PressKey(
                new PressKeyParams { Key = key is SoftKey.Enter ? Core.Key.Enter : Core.Key.Backspace },
                call
            );
    }
}
