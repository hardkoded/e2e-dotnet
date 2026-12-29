// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>An open agent-device session, resolved to the address <c>--session</c> must carry. Upstream's <c>OpenSession</c> (<c>attach.ts</c>).</summary>
internal record OpenSession(
    string Name,
    string Address,
    string Platform,
    string DeviceId,
    string DeviceName,
    string? Kind
);

/// <summary>An open session resolved and checked for a target to attach to. Upstream's <c>AttachedSession</c>.</summary>
internal sealed record AttachedSession(
    string Name,
    string Address,
    string Platform,
    string DeviceId,
    string DeviceName,
    string? Kind,
    string Requested
) : OpenSession(Name, Address, Platform, DeviceId, DeviceName, Kind);

/// <summary>What else of the run an attached session is checked against. Upstream's <c>AttachContext</c>.</summary>
internal sealed record AttachContext
{
    /// <summary>The device a launch names for itself.</summary>
    public string? Device { get; init; }

    /// <summary>Devices other targets of the run hold.</summary>
    public IReadOnlySet<string>? ReservedDevices { get; init; }

    public string? TargetName { get; init; }

    /// <summary>The run's environment, where <c>e2e run --device</c> leaves <c>E2E_DEVICE</c>. Unset, the process environment is read.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }
}

/// <summary>
/// Attaching a local mobile target to an already-open agent-device session (<c>AGENT_DEVICE_SESSION</c>, or <see cref="MobileOptions.Session"/>
/// when a session of that name is open on the target's platform): read-only discovery through <c>sessions.list</c>, validation before touching
/// any device, in-process exclusivity, and <see cref="PrepareAttached"/> beside the leased and local prepares. Nothing here starts a daemon,
/// boots a device, or closes the user's session. Upstream's <c>mobile/src/attach.ts</c>.
/// </summary>
/// <remarks>
/// The listing and the worker of an attached session reach the daemon agent-device's own CLI uses: a daemon already running in
/// <c>AGENT_DEVICE_STATE_DIR</c> (or <c>~/.agent-device</c> when unset), over either transport it advertises, or a remote daemon at
/// <c>AGENT_DEVICE_DAEMON_BASE_URL</c>. They never start one.
/// </remarks>
internal static class MobileAttach
{
    /// <summary>The environment variable <c>e2e run --device</c> sets: checked against the attached session's device.</summary>
    private const string DeviceVariable = "E2E_DEVICE";

    /// <summary>agent-device's own variable for the session its commands run in: a run inside one attaches to it.</summary>
    private const string SessionVariable = "AGENT_DEVICE_SESSION";

    /// <summary>An active claim on one attached session: owner (<c>runId\0targetName</c>), total holds (provision + worker), and whether a worker is driving or draining it.</summary>
    private sealed class ClaimEntry(string owner, bool busy)
    {
        public string Owner { get; } = owner;

        public int Refs { get; set; } = 1;

        public bool Busy { get; set; } = busy;
    }

    /// <summary>The attached sessions targets and workers in this process drive, by daemon scope and address. Upstream keeps them on <c>globalThis</c>.</summary>
    private static readonly Dictionary<string, ClaimEntry> Claims = [];

    /// <summary>The keys of the claims held now, for a test to read. Upstream's tests read <c>Symbol.for('e2e.mobile.attachedSessions')</c>.</summary>
    internal static IReadOnlyCollection<string> ClaimKeys
    {
        get
        {
            lock (Claims)
            {
                return [.. Claims.Keys];
            }
        }
    }

    /// <summary>The claim key of an attached session in the daemon this process reaches, for a test to read.</summary>
    internal static string ClaimKey(MobileRuntime runtime, string address) => $"{DaemonScope(runtime)}\0{address}";

    /// <summary>A value from the environment or options, trimmed; null when unset or blank.</summary>
    private static string? NonBlank(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>Which daemon a session address belongs to, canonicalized from agent-device's env vars. Upstream's <c>daemonScope</c>.</summary>
    private static string DaemonScope(MobileRuntime runtime)
    {
        var read = runtime.ReadEnvironment;
        if (NonBlank(read("AGENT_DEVICE_DAEMON_BASE_URL")) is { } url)
        {
            return url.TrimEnd('/');
        }

        var stateDir = NonBlank(read("AGENT_DEVICE_STATE_DIR"));
        var home = NonBlank(read("HOME")) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var raw =
            stateDir is null ? Path.Combine(home, ".agent-device")
            : stateDir == "~" || stateDir.StartsWith("~/", StringComparison.Ordinal)
                ? Path.Combine(home, stateDir[1..].TrimStart('/'))
            : stateDir;
        var resolved = Path.GetFullPath(raw);
        try
        {
            return Realpath(resolved);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return resolved;
        }
    }

    /// <summary>The path with every link on it resolved, as <c>realpathSync</c>; the path as it was when it does not exist.</summary>
    private static string Realpath(string path)
    {
        if (!Directory.Exists(path) && !File.Exists(path))
        {
            return path;
        }

        var root = Path.GetPathRoot(path) ?? "";
        var current = root;
        foreach (
            var part in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
        )
        {
            current = Path.Combine(current, part);
            var target = new DirectoryInfo(current).ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null)
            {
                current = target.FullName;
            }
        }

        return current;
    }

    /// <summary>The sessions the daemon <paramref name="client"/> reaches has open, each with its device. Upstream's <c>listSessions</c>.</summary>
    private static async Task<List<OpenSession>> ListSessionsAsync(
        IDeviceClient client,
        CancellationToken cancellationToken
    )
    {
        var listed = await DeviceErrors
            .RunCommandAsync(
                "session list",
                token => client.CallAsync(DeviceMethods.SessionsList, null, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        var sessions = new List<OpenSession>();
        if (listed is not JsonArray array)
        {
            return sessions;
        }

        foreach (var entry in array.OfType<JsonObject>())
        {
            if (Text(entry["name"]) is not { } name || entry["device"] is not JsonObject device)
            {
                continue;
            }

            if (Text(device["id"]) is not { } id || Text(device["platform"]) is not { } platform)
            {
                continue;
            }

            var address = Text(entry["address"]);
            var deviceName = Text(device["name"]);
            sessions.Add(
                new OpenSession(
                    name,
                    string.IsNullOrEmpty(address) ? name : address,
                    platform,
                    id,
                    string.IsNullOrEmpty(deviceName) ? id : deviceName,
                    Text(device["kind"])
                )
            );
        }

        return sessions;
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary><c>"&lt;address&gt;" (&lt;device&gt;)</c>: how an error lists an open session. Upstream's <c>listedSession</c>.</summary>
    private static string ListedSession(OpenSession session) => $"\"{session.Address}\" ({session.DeviceName})";

    /// <summary>The open session <paramref name="requested"/> addresses exactly, else the one of that name; null for none, <c>ENGINE_FAILURE</c> for several of that name. Upstream's <c>matchSession</c>.</summary>
    private static OpenSession? MatchSession(string requested, IReadOnlyList<OpenSession> open)
    {
        if (open.FirstOrDefault(entry => entry.Address == requested) is { } byAddress)
        {
            return byAddress;
        }

        var byName = open.Where(entry => entry.Name == requested).ToList();
        return byName.Count > 1
            ? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{byName.Count} open agent-device sessions are named \"{requested}\" ({string.Join(", ", byName.Select(ListedSession))}); pass one by its address",
                retryable: false
            )
            : byName.FirstOrDefault();
    }

    /// <summary>
    /// The open agent-device session the target attaches to, resolved and checked, or null when the run opens sessions of its own. A
    /// non-blank <c>AGENT_DEVICE_SESSION</c> names one explicitly and fails closed when it is not open. Without it, the <c>session</c>
    /// option attaches only when an open session of that name on the target's platform exists; when none does, or no daemon is running,
    /// the option stays the prefix of the run's own sessions. Read-only: nothing here starts a daemon. Upstream's <c>attachTarget</c>.
    /// </summary>
    internal static async Task<AttachedSession?> AttachTargetAsync(
        MobileRuntime runtime,
        CancellationToken cancellationToken,
        AttachContext? context = null
    )
    {
        context ??= new AttachContext();
        var read = runtime.ReadEnvironment;
        if (!runtime.Pool.DrivesLocalDevices)
        {
            return null;
        }

        var explicitName = NonBlank(read(SessionVariable));
        var requested = explicitName ?? NonBlank(runtime.Options.Session);
        if (requested is null)
        {
            return null;
        }

        List<OpenSession> open;
        try
        {
            var listing = requested == "e2e-inventory" ? "e2e-session-list" : "e2e-inventory";
            var connection = new DeviceConnection { AttachOnly = true, ReadEnvironment = runtime.ReadEnvironment };
            open = await ListSessionsAsync(runtime.CreateClient(listing, connection), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (explicitName is null
                && !cancellationToken.IsCancellationRequested
                && DeviceErrors.IsDaemonUnavailable(cause)
            )
        {
            return null;
        }

        var platform = runtime.Options.Platform.WireName();

        // Under the `session` option, sessions on the other platform are not ours: ignore them before checking ambiguity.
        IReadOnlyList<OpenSession> eligible = explicitName is null
            ? [.. open.Where(entry => entry.Platform == platform)]
            : open;
        var matched = MatchSession(requested, eligible);
        if (matched is null)
        {
            if (explicitName is null)
            {
                return null;
            }

            var candidates = open.Where(entry =>
                    entry.Platform == platform && !SessionNames.IsOwnedShape(entry.Address)
                )
                .ToList();
            var listed =
                candidates.Count == 0
                    ? $"no {platform} session is open"
                    : $"open {platform} sessions: {string.Join(", ", candidates.Select(ListedSession))}";
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"agent-device session \"{requested}\" (AGENT_DEVICE_SESSION) is not open ({listed}); open it first (`npx agent-device open <app> --session {requested}`), or unset AGENT_DEVICE_SESSION",
                retryable: false
            );
        }

        if (SessionNames.IsOwnedShape(matched.Address) || SessionNames.IsOwnedShape(matched.Name))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"cannot attach to \"{matched.Address}\" because it is a session an e2e run opened for itself; name a session you opened"
            );
        }

        if (matched.Platform != platform)
        {
            var target = context.TargetName is null
                ? $"this {platform} target"
                : $"target \"{context.TargetName}\" ({platform})";
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"agent-device session \"{requested}\" runs on {matched.DeviceName}, an {matched.Platform} device, but {target} drives {platform}; pick an {matched.Platform} target with --target, or attach an {platform} session"
            );
        }

        var pinned = context.Device
            ?? NonBlank(context.Env?.GetValueOrDefault(DeviceVariable))
            ?? NonBlank(read(DeviceVariable));
        if (
            pinned is not null
            && !string.Equals(pinned, matched.DeviceId, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(pinned, matched.DeviceName, StringComparison.OrdinalIgnoreCase)
        )
        {
            var source = context.Device is null ? "E2E_DEVICE (e2e run --device) names" : "the launch names";
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"agent-device session \"{requested}\" runs on {matched.DeviceName} ({matched.DeviceId}), but {source} device \"{pinned}\"; drop one of the two"
            );
        }

        if (
            context.ReservedDevices?.Contains(DeviceBindings.ReservationId(runtime.Options.Platform, matched.DeviceId))
            == true
        )
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"agent-device session \"{requested}\" runs on {matched.DeviceName}, which already runs another target in this run; run one target with --target"
            );
        }

        return new AttachedSession(
            matched.Name,
            matched.Address,
            matched.Platform,
            matched.DeviceId,
            matched.DeviceName,
            matched.Kind,
            requested
        );
    }

    /// <summary>
    /// Claims an attached session for one target or worker in this process; <c>UNSUPPORTED_CAPABILITY</c> when another owner or an
    /// active/draining worker already drives it. A worker starting on <c>provision</c>'s resource shares the same owner and holds its own
    /// reference until all in-flight commands settle, so neither <c>provision</c>'s dispose nor a replacement worker can collide with
    /// pending device work. The returned release only drops this caller's hold. Upstream's <c>claimAttached</c>.
    /// </summary>
    internal static Action ClaimAttached(
        MobileRuntime runtime,
        string address,
        string owner,
        ClaimKind kind,
        string? label = null
    )
    {
        var key = ClaimKey(runtime, address);
        ClaimEntry entry;
        lock (Claims)
        {
            if (!Claims.TryGetValue(key, out var existing))
            {
                entry = new ClaimEntry(owner, kind == ClaimKind.Worker);
                Claims[key] = entry;
            }
            else if (kind == ClaimKind.Worker && existing.Owner == owner && !existing.Busy)
            {
                existing.Refs++;
                existing.Busy = true;
                entry = existing;
            }
            else
            {
                throw new ConfigurationException(
                    "UNSUPPORTED_CAPABILITY",
                    $"agent-device session \"{label ?? address}\" is already driven by another active mobile target or session in this process"
                );
            }
        }

        var held = 1;
        return () =>
        {
            if (Interlocked.Exchange(ref held, 0) == 0)
            {
                return;
            }

            lock (Claims)
            {
                if (kind == ClaimKind.Worker)
                {
                    entry.Busy = false;
                }

                entry.Refs--;
                if (entry.Refs <= 0 && Claims.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
                {
                    Claims.Remove(key);
                }
            }
        };
    }

    /// <summary>
    /// The binding of the one worker that drives an attached session: its device by id and name, the session by the address it resolved to,
    /// and <see cref="SlotBinding.Attached"/>, so no surface boots under it or closes it. Upstream's <c>attachedResource</c>.
    /// </summary>
    internal static SlotBinding AttachedBinding(AttachedSession found, string? device = null) =>
        new()
        {
            DeviceId = found.DeviceId,
            Device = device ?? found.DeviceName,
            Session = found.Address,
            Attached = true,
        };

    /// <summary>
    /// One worker on an attached session's device, whatever the run asked for. Nothing boots, no runner is prepared, and nothing in the
    /// session changes: it is the user's before the run and after. The returned release only drops the in-process claim, so the run's end
    /// leaves the session open. Upstream's <c>prepareAttached</c>.
    /// </summary>
    internal static (MobilePrepareResult Result, Action Release) PrepareAttached(
        MobileRuntime runtime,
        AttachedSession found,
        MobilePrepareInfo info
    )
    {
        var asked = info.Slots > 1 ? $" ({info.Slots} asked)" : "";
        info.Log(
            $"running inside agent-device session \"{found.Requested}\" on {found.DeviceName}: one worker{asked}, and the session stays open when the run ends"
        );
        var release = ClaimAttached(
            runtime,
            found.Address,
            $"{info.RunId}\0{info.TargetName}",
            ClaimKind.Provision,
            found.Requested
        );
        var bindings = new[] { AttachedBinding(found, info.Device) };
        return (
            new MobilePrepareResult
            {
                Workers = 1,
                Resources =
                [
                    new MobileResource
                    {
                        RunId = info.RunId,
                        TargetName = info.TargetName,
                        HostId = info.HostId,
                        WorkerSlot = 0,
                        Binding = bindings[0],
                        Session = found.Address,
                    },
                ],
                ReservedResources = [.. runtime.Pool.Reservations([found.DeviceId])],
                Limit = 1,
            },
            release
        );
    }
}

/// <summary>Whether a claim is the run's provision or a worker driving the session. Upstream's <c>'provision' | 'worker'</c>.</summary>
internal enum ClaimKind
{
    Provision,
    Worker,
}
