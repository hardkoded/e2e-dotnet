// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>Upstream's <c>internal/shell.ts</c>.</summary>
internal static partial class Shell
{
    /// <summary>
    /// A path as the user will paste it into their shell: bare while every character is safe, otherwise quoted for the
    /// platform (single quotes for POSIX shells, double quotes for cmd and PowerShell), so <c>apps/my web</c> stays one argument.
    /// Upstream's <c>shellArgument</c>.
    /// </summary>
    public static string ShellArgument(string value, bool windows)
    {
        if (SafeShellText().IsMatch(value))
        {
            return value;
        }

        return windows
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_./@%+=:,-]+\z")]
    private static partial Regex SafeShellText();
}
