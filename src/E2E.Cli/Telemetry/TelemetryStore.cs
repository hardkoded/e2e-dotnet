// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>
/// The user-level telemetry preferences: <c>~/.config/e2e/telemetry.json</c> (<c>$XDG_CONFIG_HOME/e2e</c> when set, <c>%APPDATA%\e2e</c> on
/// Windows), upstream's <c>telemetry/store.ts</c>. The file holds the opt-out, the random id every event from this machine is attributed to,
/// and which notice was shown when. Nothing in it names the person or the machine: the id is random bytes, generated here and never derived.
/// A complete file also holds a random salt that nothing is hashed with anymore: older versions hashed paths with it and replace the id of a
/// file without one, and a machine often has several versions installed.
/// The store fails closed. <see cref="Open"/> completes the file in one write when the id or the salt is missing, and when that write cannot
/// happen there is no store: telemetry treats the absence as an opt-out. After <see cref="Open"/>, only the user's own choice and the notice
/// mark write, so an ordinary command never rewrites the file while another process may be saving a choice to it.
/// </summary>
internal sealed partial class TelemetryStore
{
    private const string FileName = "telemetry.json";

    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    private Preferences _preferences;

    private TelemetryStore(string path, Preferences preferences, bool fresh)
    {
        Path = path;
        _preferences = preferences;
        Fresh = fresh;
    }

    /// <summary>The preferences file, for messages that tell the user where a choice was saved.</summary>
    public string Path { get; }

    /// <summary>True when this open generated the ids: the first e2e command on this machine.</summary>
    public bool Fresh { get; }

    /// <summary>The user's choice; unset means participating.</summary>
    public bool Enabled => _preferences.Enabled != false;

    /// <summary>The random per-machine id every event from this machine is attributed to.</summary>
    public string AnonymousId => _preferences.AnonymousId!;

    /// <summary>The preferences file inside a config directory (upstream's <c>preferencesPath</c>).</summary>
    public static string PreferencesPath(string directory) => System.IO.Path.Combine(directory, FileName);

    /// <summary>Where the preferences live for this platform and environment (upstream's <c>telemetryConfigDir</c>).</summary>
    public static string ConfigDir(Func<string, string?> env, bool? windows = null)
    {
        ArgumentNullException.ThrowIfNull(env);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (windows ?? OperatingSystem.IsWindows())
        {
            var appData = Env.Value(env, "APPDATA") ?? System.IO.Path.Combine(home, "AppData", "Roaming");
            return System.IO.Path.Combine(appData, "e2e");
        }

        var configHome = Env.Value(env, "XDG_CONFIG_HOME") ?? System.IO.Path.Combine(home, ".config");
        return System.IO.Path.Combine(configHome, "e2e");
    }

    /// <summary>
    /// Opens the store in <paramref name="directory"/>. A complete file is only read, so a read-only preferences file keeps working, and a
    /// file from before the creation time was recorded stays as it is: its age is unknown, not today. A missing file, a file that is not JSON,
    /// or one without an id or a salt is completed in one write that also creates the directory. Returns null when that write fails, which the
    /// caller reads as off.
    /// </summary>
    public static TelemetryStore? Open(string directory)
    {
        var path = PreferencesPath(directory);
        var read = ReadPreferences(path);
        if (read?.AnonymousId is not null && read.Salt is not null)
        {
            return new TelemetryStore(path, read, fresh: false);
        }

        var store = new TelemetryStore(
            path,
            (read ?? new Preferences()) with
            {
                AnonymousId = RandomHex(),
                Salt = RandomHex(),
                CreatedAt = Ids.Timestamp(),
            },
            fresh: true
        );
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }

        return store.Write() ? store : null;
    }

    /// <summary>Whole days since the ids were generated; null for a file from before the time was recorded.</summary>
    public int? AgeDays(DateTimeOffset? now = null)
    {
        if (
            _preferences.CreatedAt is not { } created
            || !DateTimeOffset.TryParse(
                created,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            return null;
        }

        return (int)Math.Max(0, Math.Floor(((now ?? DateTimeOffset.UtcNow) - parsed) / Day));
    }

    /// <summary>Saves the choice; false when the file could not be written and the choice stayed in memory.</summary>
    public bool SaveEnabled(bool value)
    {
        _preferences = _preferences with { Enabled = value };
        return Write();
    }

    /// <summary>Re-reads the file, so a choice another process saved since <see cref="Open"/> is seen before anything is sent. An unreadable file changes nothing.</summary>
    public void Reload()
    {
        var read = ReadPreferences(Path);
        if (read is null)
        {
            return;
        }

        _preferences = read with
        {
            AnonymousId = read.AnonymousId ?? _preferences.AnonymousId,
            Salt = read.Salt ?? _preferences.Salt,
        };
    }

    /// <summary>Whether this version of the notice has been shown.</summary>
    public bool WasNotified(int version) =>
        _preferences.NotifiedAt is not null && (_preferences.NoticeVersion ?? 0) >= version;

    /// <summary>Records that the notice was shown; a failed write only means it may show once more.</summary>
    public void MarkNotified(int version, string at)
    {
        _preferences = _preferences with { NotifiedAt = at, NoticeVersion = version };
        Write();
    }

    /// <summary>The file's preferences, or null when it is missing or not JSON (upstream's <c>readPreferences</c>).</summary>
    private static Preferences? ReadPreferences(string path)
    {
        try
        {
            return Sanitize(JsonNode.Parse(File.ReadAllText(path)));
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Keeps only the fields this version knows, each with the type it expects (upstream's <c>sanitize</c>).</summary>
    private static Preferences Sanitize(JsonNode? value)
    {
        if (value is not JsonObject raw)
        {
            return new Preferences();
        }

        string? Text(string name) => raw[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

        var preferences = new Preferences();
        if (raw["enabled"] is JsonValue enabled && enabled.TryGetValue<bool>(out var flag))
        {
            preferences = preferences with { Enabled = flag };
        }

        if (Text("anonymousId") is { } id && Hex().IsMatch(id))
        {
            preferences = preferences with { AnonymousId = id };
        }

        if (Text("salt") is { } salt && Hex().IsMatch(salt))
        {
            preferences = preferences with { Salt = salt };
        }

        if (
            Text("createdAt") is { } created
            && DateTimeOffset.TryParse(created, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _)
        )
        {
            preferences = preferences with { CreatedAt = created };
        }

        if (Text("notifiedAt") is { } notified)
        {
            preferences = preferences with { NotifiedAt = notified };
        }

        if (raw["noticeVersion"] is JsonValue version && version.TryGetValue<int>(out var number))
        {
            preferences = preferences with { NoticeVersion = number };
        }

        return preferences;
    }

    private static string RandomHex() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    [GeneratedRegex(@"\A[a-f0-9]{16,128}\z", RegexOptions.None, 1000)]
    private static partial Regex Hex();

    private bool Write()
    {
        try
        {
            var json = new JsonObject();
            if (_preferences.Enabled is { } enabled)
            {
                json["enabled"] = enabled;
            }

            json["anonymousId"] = _preferences.AnonymousId;
            json["salt"] = _preferences.Salt;
            if (_preferences.CreatedAt is not null)
            {
                json["createdAt"] = _preferences.CreatedAt;
            }

            if (_preferences.NotifiedAt is not null)
            {
                json["notifiedAt"] = _preferences.NotifiedAt;
            }

            if (_preferences.NoticeVersion is { } version)
            {
                json["noticeVersion"] = version;
            }

            AtomicWrite.WriteFileAtomic(
                Path,
                json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n",
                UnixFileMode.UserRead | UnixFileMode.UserWrite
            );
            return true;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private sealed record Preferences
    {
        public bool? Enabled { get; init; }

        public string? AnonymousId { get; init; }

        public string? Salt { get; init; }

        /// <summary>When the ids were generated: the first time e2e ran on this machine.</summary>
        public string? CreatedAt { get; init; }

        /// <summary>When the notice was printed, and which version of it.</summary>
        public string? NotifiedAt { get; init; }

        public int? NoticeVersion { get; init; }
    }
}
