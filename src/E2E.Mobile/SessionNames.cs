// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Mobile;

/// <summary>
/// The shape of the agent-device sessions <see cref="DevicePool.SessionFor"/> and <see cref="DevicePool.ContextSessionFor"/> name, and the
/// reads of it that tell whether a session's owner is gone. Upstream's <c>HOST</c>, <c>OWNER</c>, <c>OWNED_TAIL</c>, <c>ownedTail</c>,
/// <c>ownedSession</c>, <c>sessionOwner</c>, <c>ambientDaemonIsLocal</c>, and <c>isDeadOwnedSession</c> (<c>pool.ts</c>).
/// </summary>
internal static partial class SessionNames
{
    /// <summary>
    /// This machine's tag in the sessions it names: a session on a daemon this machine hosts may belong to a runner elsewhere that shares
    /// it, whose pid says nothing here.
    /// </summary>
    private static readonly string Host = HexOf(Environment.MachineName, 6);

    /// <summary><c>h&lt;host&gt;-p&lt;pid&gt;</c>: the machine and the process that own a session this process names.</summary>
    internal static readonly string Owner = $"h{Host}-p{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>What follows <c>&lt;prefix&gt;</c> in a session <see cref="DevicePool.SessionFor"/> named: the owner, the run, the target's hash, the slot, and a context's suffix.</summary>
    [GeneratedRegex(
        @"^-h([0-9a-f]{6})-p([1-9][0-9]*)(-[A-Za-z0-9._]+-t[0-9a-f]{8}-[0-9]+)(?:-ctx-[0-9a-f]{8})?\z",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex OwnedTail();

    /// <summary>
    /// <c>-h&lt;host&gt;-p&lt;pid&gt;-boot-&lt;id&gt;</c>: the session <c>identify</c> boots a device under to learn its id; <c>-ctx-&lt;id&gt;</c> in place of
    /// <c>-boot-&lt;id&gt;</c>: a context opened beside a session e2e did not name. Upstream's <c>SCRATCH_TAIL</c>.
    /// </summary>
    [GeneratedRegex(
        @"^-h([0-9a-f]{6})-p([1-9][0-9]*)-(?:boot|ctx)-[0-9a-f]{8}\z",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ScratchTail();

    /// <summary>Any session named in the shape an e2e run uses, under any non-empty prefix. Upstream's <c>ANY_OWNED</c>.</summary>
    [GeneratedRegex(
        @"^.+-h[0-9a-f]{6}-p[1-9][0-9]*(?:-[A-Za-z0-9._]+-t[0-9a-f]{8}-[0-9]+(?:-ctx-[0-9a-f]{8})?|-(?:boot|ctx)-[0-9a-f]{8})\z",
        RegexOptions.Singleline,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AnyOwned();

    [GeneratedRegex(@"[^A-Za-z0-9._]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RunIdCharacters();

    /// <summary><c>-&lt;run&gt;-t&lt;target hash&gt;-&lt;slot&gt;</c>. The run id keeps no <c>-</c>, so no run id reads as another session's prefix and pid.</summary>
    internal static string OwnedTail(string runId, int slot, string targetName) =>
        $"-{RunIdCharacters().Replace(runId, "_")}-t{HexOf(targetName, 8)}-{slot.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The owner and the worker's tail of a session named, start to end, in the shape <c>sessionFor</c> and <c>contextSessionFor</c> give under <paramref name="prefix"/>.</summary>
    internal static OwnedSessionName? OwnedSession(string session, string prefix)
    {
        if (!session.StartsWith($"{prefix}-h", StringComparison.Ordinal))
        {
            return null;
        }

        var match = OwnedTail().Match(session[prefix.Length..]);
        return
            match.Success
            && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
            ? new OwnedSessionName(match.Groups[1].Value, pid, match.Groups[3].Value)
            : null;
    }

    /// <summary>Whether <paramref name="session"/> is named the way an e2e run names its own sessions, under any prefix. Upstream's <c>isOwnedShape</c>.</summary>
    internal static bool IsOwnedShape(string session) => AnyOwned().IsMatch(session);

    /// <summary>Whether a session holding a device is one a user opened, which a run could attach to: neither e2e's own nor a short-lived command's claim. Upstream's <c>isUserSession</c>.</summary>
    internal static bool IsUserSession(string session) =>
        !IsOwnedShape(session) && !session.StartsWith("transient:", StringComparison.Ordinal);

    /// <summary>Whether a client without a connection of its own reaches this machine's daemon: agent-device takes a remote one from <c>AGENT_DEVICE_DAEMON_BASE_URL</c>.</summary>
    internal static bool AmbientDaemonIsLocal(Func<string, string?>? read = null) =>
        string.IsNullOrWhiteSpace(
            read is null
                ? Environment.GetEnvironmentVariable("AGENT_DEVICE_DAEMON_BASE_URL")
                : read("AGENT_DEVICE_DAEMON_BASE_URL")
        );

    /// <summary>True when <paramref name="session"/> is an e2e-owned session of this machine, under <paramref name="prefix"/> or the default one, whose owner process is gone.</summary>
    internal static bool IsDeadOwnedSession(string session, string prefix)
    {
        var owner = OwnerOf(session, prefix) ?? OwnerOf(session, "e2e");
        if (owner is not { } found || found.Host != Host || found.Pid == Environment.ProcessId)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(found.Pid);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The process is there, but this one may not look at it: leave its session.
            return false;
        }
    }

    /// <summary>The owner of a session <c>sessionFor</c>, <c>contextSessionFor</c>, or <c>identify</c> named under <paramref name="prefix"/>.</summary>
    private static (string Host, int Pid)? OwnerOf(string session, string prefix)
    {
        if (OwnedSession(session, prefix) is { } owned)
        {
            return (owned.Host, owned.Pid);
        }

        if (!session.StartsWith($"{prefix}-h", StringComparison.Ordinal))
        {
            return null;
        }

        var boot = ScratchTail().Match(session[prefix.Length..]);
        return
            boot.Success
            && int.TryParse(boot.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
            ? (boot.Groups[1].Value, pid)
            : null;
    }

    private static string HexOf(string text, int length) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()[..length];
}

/// <summary>The machine tag, process, and worker tail of a session <see cref="DevicePool.SessionFor"/> named.</summary>
internal sealed record OwnedSessionName(string Host, int Pid, string Tail);
