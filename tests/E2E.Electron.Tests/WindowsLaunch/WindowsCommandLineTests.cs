// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.WindowsLaunch;

/// <summary>.NET-only (no upstream <c>it</c>): the command line and environment block of the Windows start (#2805), which run on any OS.</summary>
public sealed class WindowsCommandLineTests
{
    [Fact]
    public void Leaves_a_plain_argument_as_it_is_and_quotes_an_empty_one()
    {
        Assert.Equal("--inspect=0", WindowsCommandLine.QuoteArgument("--inspect=0"));
        Assert.Equal("\"\"", WindowsCommandLine.QuoteArgument(""));
    }

    [Fact]
    public void Quotes_an_argument_with_spaces_and_doubles_the_backslashes_before_the_closing_quote()
    {
        Assert.Equal("\"C:\\My App\\\\\"", WindowsCommandLine.QuoteArgument("C:\\My App\\"));
    }

    [Fact]
    public void Escapes_a_quote_and_the_backslashes_before_it()
    {
        Assert.Equal("\"a\\\\\\\"b\"", WindowsCommandLine.QuoteArgument("a\\\"b"));
    }

    [Fact]
    public void Builds_the_command_line_from_the_executable_and_its_arguments()
    {
        Assert.Equal(
            "\"C:\\Program Files\\app.exe\" --flag \"two words\"",
            WindowsCommandLine.Build("C:\\Program Files\\app.exe", ["--flag", "two words"])
        );
    }

    [Fact]
    public void Writes_the_environment_sorted_by_name_with_a_last_NUL()
    {
        Assert.Equal(
            "A=1\0b=2\0\0",
            WindowsCommandLine.EnvironmentBlock(new Dictionary<string, string> { ["b"] = "2", ["A"] = "1" })
        );
    }
}
