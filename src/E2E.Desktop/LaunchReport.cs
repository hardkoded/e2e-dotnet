// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E.Desktop;

/// <summary>What one read of the app's windows came to: the windows it listed, and what reading them gave. Upstream's <c>WindowsRead</c>.</summary>
/// <param name="Windows">The windows the read listed.</param>
/// <param name="Candidates">How many of the listed windows the read was asked for.</param>
/// <param name="Failures">The failure of each window accessibility had no element for.</param>
/// <param name="Screen">The first window that could be read; null when none could, or none was asked for.</param>
internal sealed record WindowsRead(
    IReadOnlyList<RawWindow> Windows,
    int Candidates,
    IReadOnlyList<DriverFailure> Failures,
    ProjectedScreen? Screen = null
)
{
    /// <summary>Where the read went among the app's windows, for a read of the surface's own calls. .NET-only: upstream's <c>readWindows</c> returns <c>WindowsRead &amp; { where }</c>.</summary>
    public CallWindow? Where { get; init; }
}

/// <summary>What the launch wait says about the reads it made. Upstream's <c>launch-report.ts</c>.</summary>
internal static class LaunchReport
{
    /// <summary>
    /// One clause, for the error of an app whose window never became readable, on the newest read of the launch wait that finished: what it
    /// listed and could not read, or the failure of a read that listed nothing. <paramref name="cutOff"/> says a later read ran out of time, so
    /// the one described is not the last one made. Neither a read nor a failure is a wait none of whose reads finished. Upstream's <c>describeLastRead</c>.
    /// </summary>
    public static string DescribeLastRead(WindowsRead? read, DriverFailure? failure, bool cutOff = false)
    {
        var subject = cutOff ? "the last read that finished" : "the last read";
        if (read is null)
        {
            return failure is null ? "no read of its windows finished" : Failed(failure, subject);
        }

        var listed = read.Windows.Count;
        var unreadable = read.Windows.Count(window => window.Accessible == false) + read.Failures.Count;
        var rootless = read.Screen?.RootUnread == true ? ", 1 whose root element did not answer" : "";
        var dialogs = read.Windows.Count(window => window.System == true);
        var system =
            dialogs == 0
                ? ""
                : $", {(dialogs == 1 ? "1 a system dialog" : $"{dialogs.ToString(CultureInfo.InvariantCulture)} system dialogs")}";
        var last = read.Failures.Count == 0 ? null : read.Failures[^1];
        return $"{subject} listed {listed.ToString(CultureInfo.InvariantCulture)} {(listed == 1 ? "window" : "windows")}, {unreadable.ToString(CultureInfo.InvariantCulture)} unreadable{rootless}{system}{(last is null ? "" : $"; {Failed(last, "the last read")}")}";
    }

    /// <summary>
    /// What a copy that ran before the launch may explain, and what to do about it, after <paramref name="lead"/>; empty when none of
    /// <paramref name="before"/> still runs. Only the app knows whether it runs one copy at a time, so that stays a condition: the copy may be one
    /// another run launched. Upstream's <c>handOffClause</c>.
    /// </summary>
    public static string HandOffClause(string lead, IReadOnlyList<int> before)
    {
        var copies = before.Where(LaunchOwnership.Alive).ToList();
        if (copies.Count == 0)
        {
            return "";
        }

        var one = copies.Count == 1;
        var running = one
            ? $"a copy of it was already running (process {copies[0].ToString(CultureInfo.InvariantCulture)})"
            : $"copies of it were already running (processes {string.Join(", ", copies.Select(pid => pid.ToString(CultureInfo.InvariantCulture)))})";
        return $"{lead}{running}, and an app that runs one copy at a time hands the launch to {(one ? "that copy" : "a running copy")} and exits. If this app does, quit the running {(one ? "copy" : "copies")} first, or drive {(one ? "it" : "one")} with desktop({{ attach: true }}): otherwise the engine drives only a copy it launched";
    }

    /// <summary>
    /// What a copy that ran before a launch <c>open</c> refused may explain, after <paramref name="lead"/>; empty when none of
    /// <paramref name="before"/> still runs. An app that always runs, such as Finder, refuses a second copy (<c>Launchd job spawn failed</c>),
    /// and only attaching reaches the one that runs. The refusal has other causes, so that stays a condition. Attaching gives the running
    /// copy no launch arguments, so a target that declares some is told to drop them first. Upstream's <c>secondCopyClause</c>.
    /// </summary>
    public static string SecondCopyClause(string lead, IReadOnlyList<int> before, bool launchArguments)
    {
        var copies = before.Where(LaunchOwnership.Alive).ToList();
        if (copies.Count == 0)
        {
            return "";
        }

        var one = copies.Count == 1;
        var running = one
            ? $"a copy of it is already running (process {copies[0].ToString(CultureInfo.InvariantCulture)})"
            : $"copies of it are already running (processes {string.Join(", ", copies.Select(pid => pid.ToString(CultureInfo.InvariantCulture)))})";
        var attach = launchArguments
            ? "remove the target's launchArguments, which no running copy can be given, and work"
            : "work";
        return $"{lead}{running}, and an app that always runs, such as Finder, starts no second copy. If this app does, {attach} in the running {(one ? "copy" : "one")} with desktop({{ attach: true }})";
    }

    private static string Failed(DriverFailure failure, string by)
    {
        var message = failure.Message.EndsWith('.') ? failure.Message[..^1] : failure.Message;
        return $"{by} failed with {failure.Code} ({message})";
    }
}
