// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLog;

/// <summary>
/// .NET-only: <see cref="E2E.Engine.AppLog.ErrorParts"/> parses the error string Playwright .NET exposes, including the Firefox and WebKit forms that
/// upstream's <c>weberror</c> handler reads from Playwright's error object.
/// </summary>
public sealed class AppLogErrorPartsTests
{
    [Fact]
    public void Reads_Firefoxs_thrown_string_and_keeps_Playwrights_name_and_whole_message()
    {
        var stack =
            "uncaught exception: token:hunter2\n    at  (file:///app/thrown-values.html:5:20)\n    at setTimeout handler* (file:///app/thrown-values.html:5:11)";
        Assert.Equal(
            new ErrorParts("uncaught exception", "token:hunter2", stack),
            global::E2E.Engine.AppLog.ErrorParts(stack)
        );
    }

    [Fact]
    public void Reads_WebKits_stack_first_line_thrown_string_as_its_whole_text()
    {
        var stack = "token:hunter2\n    at unknown (file:///app/thrown-values.html:5:41)";
        Assert.Equal(new ErrorParts("", "token:hunter2", stack), global::E2E.Engine.AppLog.ErrorParts(stack));
    }

    [Fact]
    public void Reads_WebKits_Unhandled_Promise_Rejection_name_and_message()
    {
        Assert.Equal(
            new ErrorParts("Unhandled Promise Rejection", "Error: rejected", ""),
            global::E2E.Engine.AppLog.ErrorParts("Unhandled Promise Rejection: Error: rejected")
        );
    }
}
