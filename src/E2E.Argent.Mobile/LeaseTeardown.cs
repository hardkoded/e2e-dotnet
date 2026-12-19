// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Argent.Mobile;

/// <summary>A process by group, start time and command line: a process that later has the same pid has another start time (upstream's <c>Identity</c>).</summary>
internal sealed record Identity(long Group, string Start, string Command);

/// <summary>A process of a daemon's group other than the leader, with its start time (upstream's <c>Member</c> tuple).</summary>
internal sealed record Member(int Pid, long Group, string Start);

/// <summary>A lease's agent-device daemon, and the other processes of its group while it ran, such as a recorder it left (upstream's <c>Daemon</c>).</summary>
internal sealed record RegisteredDaemon(int Pid, Identity Identity, IReadOnlyList<Member> Others);

/// <summary>
/// Process teardown shared by <c>ArgentDevices.ReleaseAsync</c> and the lease watchdog: finding a lease's agent-device daemon, and
/// stopping it and the processes it left without signalling a process that took over one of their pids (upstream's <c>teardown.ts</c>).
/// The functions are members of this class, since C# has no free functions.
/// </summary>
internal sealed partial class LeaseTeardown(ProcessTable table)
{
    /// <summary>Written in a lease directory by release when it could not log out: the watchdog then logs out at once, not when the owner exits (upstream's <c>UNRELEASED</c>).</summary>
    public const string Unreleased = "unreleased";

    public static LeaseTeardown Default { get; } = new(ProcessTable.Default);

    /// <summary>
    /// The agent-device daemon registered in <paramref name="stateDirectory"/>, if it still runs. A daemon whose start was
    /// interrupted registers a moment later, so this waits up to 5 s for one. Its pid counts only while it is a process agent-device
    /// started for the directory: one that exited may have passed its pid on (upstream's <c>registeredDaemon</c>).
    /// </summary>
    public async Task<RegisteredDaemon?> RegisteredDaemonAsync(
        string stateDirectory,
        CancellationToken cancellationToken = default
    )
    {
        for (
            var deadline = Environment.TickCount64 + 5000;
            DaemonPid(stateDirectory) is null && Directory.Exists(stateDirectory) && Environment.TickCount64 < deadline;

        )
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            await Task.Delay(200, CancellationToken.None).ConfigureAwait(false);
        }

        if (DaemonPid(stateDirectory) is not { } pid)
        {
            return null;
        }

        var identity = await IdentifyAsync(pid).ConfigureAwait(false);
        if (identity is null || !await StartedForAsync(pid, stateDirectory).ConfigureAwait(false))
        {
            return null;
        }

        // agent-device starts its daemon detached, so it leads its own process group, and a shim child it left running (a recorder)
        // is still in that group. Read while the daemon still runs, by which a group whose leader is gone is still known; trusted
        // only if the daemon is still the same after, as is the check above.
        var read = identity.Group == pid ? await MembersAsync(pid).ConfigureAwait(false) : [];
        return await SameAsync(pid, identity.Group, identity.Start).ConfigureAwait(false)
            ? new RegisteredDaemon(pid, identity, read)
            : null;
    }

    /// <summary>
    /// Stops <paramref name="daemon"/> and then its process group. It is given <paramref name="grace"/> to exit on its own (after
    /// <c>agent-device daemon stop</c>), then SIGTERM, then SIGKILL. Each signal goes only to a process that is still the one identified
    /// (upstream's <c>reap</c>).
    /// </summary>
    public async Task ReapAsync(RegisteredDaemon daemon, TimeSpan grace)
    {
        var (pid, identity, others) = daemon;
        if (
            !await ExitedAsync(pid, grace).ConfigureAwait(false)
            && await SameAsync(pid, identity.Group, identity.Start).ConfigureAwait(false)
        )
        {
            table.Signal(pid, Posix.Sigterm);
            if (
                !await ExitedAsync(pid, TimeSpan.FromSeconds(5)).ConfigureAwait(false)
                && await SameAsync(pid, identity.Group, identity.Start).ConfigureAwait(false)
            )
            {
                table.Signal(pid, Posix.Sigkill);
            }
        }

        if (identity.Group != pid)
        {
            return;
        }

        // The group is the daemon's while its leader, or a process that was in it while the daemon ran, still runs: its id is not
        // reused before all of them exit. A leaderless group with none of them left may be another one with the same id, so it is left alone.
        async Task<bool> Ours()
        {
            foreach (var member in new[] { new Member(pid, identity.Group, identity.Start) }.Concat(others))
            {
                if (await SameAsync(member.Pid, member.Group, member.Start).ConfigureAwait(false))
                {
                    return true;
                }
            }

            return false;
        }

        if (!await Ours().ConfigureAwait(false))
        {
            return;
        }

        // SIGINT first: a recorder then stops its remote recording, which would otherwise keep the simulator busy.
        if (!table.Signal(-pid, Posix.Sigint))
        {
            return;
        }

        if (
            !await ExitedAsync(-pid, TimeSpan.FromSeconds(5)).ConfigureAwait(false)
            && await Ours().ConfigureAwait(false)
        )
        {
            table.Signal(-pid, Posix.Sigkill);
        }
    }

    /// <summary>Whether a runner xcodebuild shim of the lease in <paramref name="directory"/>, or its janitor, still runs (upstream's <c>shimRunning</c>).</summary>
    public async Task<bool> ShimRunningAsync(string directory)
    {
        string[] entries;
        try
        {
            entries = Directory
                .EnumerateFileSystemEntries(directory)
                .Select(static entry => Path.GetFileName(entry))
                .Where(static name => name.StartsWith("argent-xcodebuild-", StringComparison.Ordinal))
                .ToArray();
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        foreach (var entry in entries)
        {
            JsonElement state;
            try
            {
                using var document = JsonDocument.Parse(
                    await File.ReadAllTextAsync(Path.Combine(directory, entry, "state.json")).ConfigureAwait(false)
                );
                state = document.RootElement.Clone();
            }
            catch (Exception cause) when (cause is IOException or JsonException or UnauthorizedAccessException)
            {
                continue;
            }

            if (state.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var key in new[] { "pid", "janitor" })
            {
                if (
                    state.TryGetProperty(key, out var value)
                    && value.ValueKind == JsonValueKind.Number
                    && value.TryGetInt32(out var pid)
                    && Alive(pid)
                )
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The process group, start time and command line of <paramref name="pid"/>: from /proc on Linux, where <c>ps</c> may be
    /// missing, else from <c>ps</c>. A process that later has the same pid has another start time. A zombie has exited: it has none
    /// (upstream's <c>identify</c>).
    /// </summary>
    public async Task<Identity?> IdentifyAsync(int pid)
    {
        try
        {
            if (table.IsLinux)
            {
                var fields = ProcStat(table.ReadText($"/proc/{pid}/stat"));
                if (fields[0] == "Z")
                {
                    return null;
                }

                var command = table.ReadText($"/proc/{pid}/cmdline").Replace('\0', ' ');
                return new Identity(
                    long.Parse(fields[2], System.Globalization.CultureInfo.InvariantCulture),
                    fields.ElementAtOrDefault(19) ?? "",
                    command
                );
            }

            // In the C locale, lstart is always 24 characters: "Fri Dec  4 12:39:54 2026".
            var stdout = await table
                .PsAsync(
                    [
                        "-o",
                        "pgid=,lstart=,command=",
                        "-p",
                        pid.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ],
                    CancellationToken.None
                )
                .ConfigureAwait(false);
            var match = PsLine().Match(stdout);
            return match.Success
                ? new Identity(
                    long.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    match.Groups[2].Value,
                    match.Groups[3].Value
                )
                : null;
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="pid"/> runs (a zombie does not), or for a negative pid, whether any process of that group does (upstream's <c>alive</c>).</summary>
    public bool Alive(int pid)
    {
        if (!table.Exists(pid))
        {
            return false;
        }

        if (pid <= 0 || !table.IsLinux)
        {
            return true;
        }

        try
        {
            return ProcStat(table.ReadText($"/proc/{pid}/stat"))[0] != "Z";
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Signalled a moment ago, so it ran then.
            return true;
        }
    }

    /// <summary>The fields of /proc/&lt;pid&gt;/stat after <c>pid (comm)</c>, from the state on: comm may hold spaces and parentheses (upstream's <c>procStat</c>).</summary>
    private static string[] ProcStat(string stat) => stat[(stat.LastIndexOf(')') + 2)..].Split(' ');

    /// <summary>Whether agent-device started <paramref name="pid"/> as the daemon of <paramref name="stateDirectory"/>: it names that directory in the daemon's environment.</summary>
    private async Task<bool> StartedForAsync(int pid, string stateDirectory)
    {
        var variable = $"AGENT_DEVICE_STATE_DIR={stateDirectory}";
        try
        {
            if (table.IsLinux)
            {
                return table.ReadText($"/proc/{pid}/environ").Split('\0').Contains(variable);
            }

            // -E appends the environment of this user's own processes to their command line.
            var stdout = await table
                .PsAsync(
                    [
                        "-ww",
                        "-E",
                        "-o",
                        "command=",
                        "-p",
                        pid.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ],
                    CancellationToken.None
                )
                .ConfigureAwait(false);
            return $" {stdout.Trim()} ".Contains($" {variable} ", StringComparison.Ordinal);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>The processes of <paramref name="group"/> other than its leader, with their start times: from /proc on Linux, else from <c>ps</c>.</summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private async Task<IReadOnlyList<Member>> MembersAsync(int group)
    {
        try
        {
            var found = new List<Member>();
            if (table.IsLinux)
            {
                foreach (var entry in table.ProcEntries())
                {
                    if (
                        !int.TryParse(
                            entry,
                            System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out var pid
                        )
                        || pid == group
                    )
                    {
                        continue;
                    }

                    try
                    {
                        var fields = ProcStat(table.ReadText($"/proc/{pid}/stat"));
                        if (long.Parse(fields[2], System.Globalization.CultureInfo.InvariantCulture) == group)
                        {
                            found.Add(new Member(pid, group, fields.ElementAtOrDefault(19) ?? ""));
                        }
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        // Exited meanwhile.
                        System.Diagnostics.Debug.WriteLine(cause.Message);
                    }
                }

                return found;
            }

            var stdout = await table
                .PsAsync(["-A", "-o", "pid=,pgid=,lstart="], CancellationToken.None)
                .ConfigureAwait(false);
            foreach (var line in stdout.Split('\n'))
            {
                var match = PsMember().Match(line);
                if (
                    match.Success
                    && long.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) == group
                    && int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) != group
                )
                {
                    found.Add(
                        new Member(
                            int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                            group,
                            match.Groups[3].Value
                        )
                    );
                }
            }

            return found;
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>Whether <paramref name="pid"/> is still the process identified as <paramref name="group"/> and <paramref name="start"/>: checked right before each signal, as the pid may be reused meanwhile (upstream's <c>same</c>).</summary>
    private async Task<bool> SameAsync(int pid, long group, string start)
    {
        var now = await IdentifyAsync(pid).ConfigureAwait(false);
        return now is not null && now.Start == start && now.Group == group;
    }

    private static int? DaemonPid(string stateDirectory)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(stateDirectory, "daemon.json")));
            return
                document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("pid", out var pid)
                && pid.ValueKind == JsonValueKind.Number
                && pid.TryGetInt32(out var value)
                ? value
                : null;
        }
        catch (Exception cause) when (cause is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<bool> ExitedAsync(int pid, TimeSpan within)
    {
        for (
            var deadline = Environment.TickCount64 + (long)within.TotalMilliseconds;
            ;
            await Task.Delay(200).ConfigureAwait(false)
        )
        {
            if (!Alive(pid))
            {
                return true;
            }

            if (Environment.TickCount64 >= deadline)
            {
                return false;
            }
        }
    }

    [GeneratedRegex(@"^\s*(\d+)\s+(.{24})\s+(.*)$", RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PsLine();

    [GeneratedRegex(@"^\s*(\d+)\s+(\d+)\s+(.{24})", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PsMember();
}
