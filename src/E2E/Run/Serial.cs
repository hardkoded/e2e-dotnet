// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

/// <summary>One member of a serial group the runner finished, with the title and method that name its test.</summary>
/// <param name="Title">The member's title (its NUnit full name).</param>
/// <param name="Method">The member's test method, which its test id is made of.</param>
/// <param name="Member">The member's record in the group's attempt.</param>
internal sealed record SerialMemberEntry(string Title, string? Method, ReportSerialMember Member);

/// <summary>The serial group of a run (upstream's <c>run/serial.ts</c>).</summary>
internal static class Serial
{
    /// <summary>The report id of one serial group variant: a group runs once per agent and per repeat (upstream's <c>serialGroupId</c>).</summary>
    public static string SerialGroupId(string serialId, string targetName, string agent, int repeat)
    {
        var value = new JsonObject
        {
            ["serialId"] = serialId,
            ["targetId"] = targetName,
            ["agent"] = agent,
        };
        if (repeat != 0)
        {
            value["repeat"] = repeat;
        }

        return Ids.CanonicalDigest(value);
    }

    /// <summary>
    /// The skip of a member a failed predecessor kept from running (upstream's <c>predecessorFailed</c>).
    /// </summary>
    public static ReportSkip PredecessorFailed(int memberIndex) =>
        new("serial-predecessor-failed", $"member {memberIndex} failed in this group attempt");

    /// <summary>
    /// The status of each member's result once its group is decided (upstream's <c>memberResults</c>). A member carries no attempts of its own: its
    /// verdict is its record in the last attempt that counts. A member that skipped itself stays skipped whatever the group did.
    /// </summary>
    public static (ResultStatus Status, ReportSkip? Skip) MemberVerdict(ReportSerialGroup group, string testId)
    {
        ReportSerialMember? record = null;
        foreach (var attempt in group.Attempts.Where(attempt => !attempt.CutRetry))
        {
            record = attempt.Members.FirstOrDefault(member => member.TestId == testId) ?? record;
        }

        if (record?.Status == AttemptStatus.Skipped)
        {
            return (ResultStatus.Skipped, record.Skip);
        }

        if (group.Status is ResultStatus.Passed or ResultStatus.Flaky)
        {
            return (group.Status, null);
        }

        return record is null
            ? (
                ResultStatus.Skipped,
                new ReportSkip("serial-predecessor-failed", "group attempt did not reach this member")
            )
            : (ResultOf(record.Status), null);
    }

    private static ResultStatus ResultOf(AttemptStatus status) =>
        status switch
        {
            AttemptStatus.Passed => ResultStatus.Passed,
            AttemptStatus.TimedOut => ResultStatus.TimedOut,
            AttemptStatus.Interrupted => ResultStatus.Interrupted,
            AttemptStatus.Skipped => ResultStatus.Skipped,
            _ => ResultStatus.Failed,
        };
}
