// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Cli.Tests.Helpers;
using TelemetryClient = global::E2E.Cli.Telemetry;

namespace E2E.Cli.Tests.TelemetryStore;

/// <summary><c>describe('telemetry store')</c> of upstream <c>tests/unit/telemetry-store.test.ts</c>.</summary>
public sealed class TelemetryStoreTests : IDisposable
{
    private readonly TelemetryHarness _harness = new();

    private readonly List<(string Directory, UnixFileMode Mode)> _restores = [];

    /// <summary>Root ignores file modes and Windows has none to speak of, so a read-only directory proves nothing there.</summary>
    private static bool CannotRevokeWrite => OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess;

    public void Dispose()
    {
        foreach (var (directory, mode) in _restores)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(directory, mode);
            }
        }

        _harness.Dispose();
    }

    private static string FileOf(string dir) => global::E2E.Cli.TelemetryStore.PreferencesPath(dir);

    private static JsonObject Saved(string dir) => JsonNode.Parse(File.ReadAllText(FileOf(dir)))!.AsObject();

    /// <summary>Takes write permission away from <paramref name="dir"/> until the test ends.</summary>
    private void MakeReadOnly(string dir)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        _restores.Add((dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
    }

    [Fact]
    public void Writes_a_complete_file_on_open_and_keeps_the_id_salt_and_creation_time_across_opens()
    {
        var dir = _harness.TempDir();
        var store = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.True(store.Enabled);
        Assert.True(store.Fresh);
        Assert.Matches(@"\A[a-f0-9]{32}\z", store.AnonymousId);
        var saved = Saved(dir);
        Assert.True(DateTimeOffset.TryParse((string)saved["createdAt"]!, out _));

        // Older versions replace the id of a file without a salt, so it is still written.
        Assert.Matches(@"\A[a-f0-9]{32}\z", (string)saved["salt"]!);
        Assert.NotEqual(store.AnonymousId, (string)saved["salt"]!);
        Assert.Equal(
            ["anonymousId", "createdAt", "salt"],
            saved.Select(entry => entry.Key).Order(StringComparer.Ordinal)
        );
        Assert.Equal(store.AnonymousId, (string)saved["anonymousId"]!);
        Assert.Equal(0, store.AgeDays());

        var reopened = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.False(reopened.Fresh);
        Assert.Equal(store.AnonymousId, reopened.AnonymousId);
        Assert.True(reopened.SaveEnabled(true));
        Assert.Equal((string)saved["salt"]!, (string)Saved(dir)["salt"]!);
        Assert.Equal(
            3,
            reopened.AgeDays(
                DateTimeOffset
                    .Parse((string)saved["createdAt"]!, System.Globalization.CultureInfo.InvariantCulture)
                    .AddDays(3.5)
            )
        );
        Assert.True(reopened.SaveEnabled(false));
        Assert.False(global::E2E.Cli.TelemetryStore.Open(dir)!.Enabled);
    }

    [Fact]
    public void Starts_over_from_a_file_that_is_not_JSON()
    {
        var dir = _harness.TempDir();
        File.WriteAllText(FileOf(dir), "{not json");
        var store = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.True(store.Enabled);
        Assert.True(store.Fresh);
        var saved = Saved(dir);
        Assert.Equal(store.AnonymousId, (string)saved["anonymousId"]!);
        Assert.Matches(@"\A[a-f0-9]{32}\z", (string)saved["salt"]!);
    }

    [Fact]
    public void Leaves_a_file_from_before_the_creation_time_alone_with_the_age_unknown()
    {
        var dir = _harness.TempDir();
        var legacy = new JsonObject
        {
            ["anonymousId"] = new string('a', 32),
            ["salt"] = new string('b', 32),
            ["enabled"] = true,
        }.ToJsonString();
        File.WriteAllText(FileOf(dir), legacy);
        var store = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.False(store.Fresh);
        Assert.Equal(new string('a', 32), store.AnonymousId);
        Assert.Null(store.AgeDays());
        Assert.Equal(legacy, File.ReadAllText(FileOf(dir)));

        File.WriteAllText(
            FileOf(dir),
            new JsonObject
            {
                ["anonymousId"] = new string('a', 32),
                ["salt"] = new string('b', 32),
                ["createdAt"] = "yesterday",
            }.ToJsonString()
        );
        Assert.Null(global::E2E.Cli.TelemetryStore.Open(dir)!.AgeDays());
    }

    [Fact]
    public void Drops_fields_it_does_not_know_or_that_have_the_wrong_shape()
    {
        var dir = _harness.TempDir();
        File.WriteAllText(
            FileOf(dir),
            new JsonObject
            {
                ["enabled"] = "yes",
                ["anonymousId"] = "not hex",
                ["salt"] = 42,
                ["notifiedAt"] = 5,
                ["extra"] = true,
            }.ToJsonString()
        );
        var store = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.True(store.Enabled);
        Assert.False(store.WasNotified(TelemetryClient.NoticeVersion));
        Assert.Matches(@"\A[a-f0-9]{32}\z", store.AnonymousId);
        Assert.False(Saved(dir).ContainsKey("extra"));
    }

    [Fact]
    public void Is_absent_when_the_directory_cannot_be_created() =>
        Assert.Null(global::E2E.Cli.TelemetryStore.Open(_harness.UnwritableDir()));

    [Fact]
    public void Is_absent_when_the_file_lacks_its_ids_and_the_directory_cannot_be_written()
    {
        if (CannotRevokeWrite)
        {
            return;
        }

        var dir = _harness.TempDir();
        File.WriteAllText(FileOf(dir), new JsonObject { ["enabled"] = true }.ToJsonString());
        MakeReadOnly(dir);
        Assert.Null(global::E2E.Cli.TelemetryStore.Open(dir));
    }

    [Fact]
    public void Reads_a_complete_file_in_a_directory_that_cannot_be_written()
    {
        if (CannotRevokeWrite)
        {
            return;
        }

        var dir = _harness.TempDir();
        var first = global::E2E.Cli.TelemetryStore.Open(dir)!;
        MakeReadOnly(dir);
        var second = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.True(second.Enabled);
        Assert.Equal(first.AnonymousId, second.AnonymousId);

        // A choice that cannot reach the file says so.
        Assert.False(second.SaveEnabled(false));
    }

    [Fact]
    public void Keeps_an_opt_out_another_process_saved_after_this_one_opened_the_store()
    {
        var dir = _harness.TempDir();
        var running = global::E2E.Cli.TelemetryStore.Open(dir)!;
        var disabler = global::E2E.Cli.TelemetryStore.Open(dir)!;
        Assert.True(disabler.SaveEnabled(false));

        // Reading the ids writes nothing, so the file still says off.
        Assert.Equal(disabler.AnonymousId, running.AnonymousId);
        Assert.False(global::E2E.Cli.TelemetryStore.Open(dir)!.Enabled);
        Assert.True(running.Enabled);
        running.Reload();
        Assert.False(running.Enabled);
    }

    [Fact]
    public void Remembers_the_notice_per_version()
    {
        var store = global::E2E.Cli.TelemetryStore.Open(_harness.TempDir())!;
        Assert.False(store.WasNotified(1));
        store.MarkNotified(1, "2026-09-08T10:00:00.000Z");
        Assert.True(store.WasNotified(1));
        Assert.False(store.WasNotified(2));
    }

    [Fact]
    public void Resolves_the_config_directory_from_XDG_CONFIG_HOME_the_home_directory_or_APPDATA()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(
            Path.Combine("/xdg", "e2e"),
            global::E2E.Cli.TelemetryStore.ConfigDir(
                TelemetryHarness.EnvOf(("XDG_CONFIG_HOME", "/xdg")),
                windows: false
            )
        );
        Assert.Equal(
            Path.Combine(home, ".config", "e2e"),
            global::E2E.Cli.TelemetryStore.ConfigDir(TelemetryHarness.EnvOf(("XDG_CONFIG_HOME", "  ")), windows: false)
        );
        Assert.Equal(
            Path.Combine("C:\\Users\\me\\AppData\\Roaming", "e2e"),
            global::E2E.Cli.TelemetryStore.ConfigDir(
                TelemetryHarness.EnvOf(("APPDATA", "C:\\Users\\me\\AppData\\Roaming")),
                windows: true
            )
        );
    }
}
