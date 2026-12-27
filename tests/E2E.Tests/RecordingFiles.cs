// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Tests;

/// <summary>The recording files of a file store, and the key each names.</summary>
internal static partial class RecordingFiles
{
    public const string Pattern = "*.replay.yaml";

    [GeneratedRegex(@"^  key: ([a-f0-9]{64})$", RegexOptions.Multiline)]
    private static partial Regex KeyLine();

    public static string KeyOf(string file) => KeyLine().Match(File.ReadAllText(file)).Groups[1].Value;

    public static string FileOf(string directory, string key) =>
        Assert.Single(Directory.GetFiles(directory, "*." + key[..16] + ".replay.yaml"));

    /// <summary>Changes the one recording in the directory, as if it had been recorded that way.</summary>
    public static void Rewrite(string directory, Action<CacheEntry> change)
    {
        var file = Assert.Single(Directory.GetFiles(directory, Pattern));
        var key = KeyOf(file);
        var store = new FileStepCache(directory);
        var entry = store.Read(key).Entry!;
        change(entry);
        File.Delete(file);
        Assert.NotNull(store.Write(key, entry));
    }

    /// <summary>
    /// The recording with the call it was made for spelled out again, which its file keeps only as one digest, so a test can change the
    /// instruction, params, repeat, agent, test or target and have the store digest the changed call.
    /// </summary>
    public static CacheEntry WithCall(CacheEntry entry)
    {
        var stored = entry.CallDigest;
        entry.CallDigest = null;
        entry.ParamsDigest = CacheKeys.ParamsDigest(null);
        entry.CallIndex ??= 0;
        entry.Agent = "default";
        Assert.Equal(stored, Identity.CallDigest(entry));
        return entry;
    }

    public static CacheEntry ReadFile(string file) =>
        new FileStepCache(Path.GetDirectoryName(file)!).Read(KeyOf(file)).Entry!;

    public static CacheEntry Entry(string directory) =>
        new FileStepCache(directory).Read(KeyOf(Assert.Single(Directory.GetFiles(directory, Pattern)))).Entry!;

    /// <summary>
    /// Sets the line of one field, <c>target</c> or <c>metadata</c>'s <c>  repeat</c>, as a person editing the file would, or removes it
    /// when <paramref name="value"/> is null.
    /// </summary>
    public static void SetLine(string file, string field, string? value)
    {
        var text = File.ReadAllText(file);
        var line = new Regex("^" + field + ":.*\n", RegexOptions.Multiline, TimeSpan.FromSeconds(1));
        var replacement = value is null ? "" : field + ": " + value + "\n";
        File.WriteAllText(
            file,
            line.IsMatch(text)
                ? line.Replace(text, _ => replacement, 1)
                : text.Replace("\nmetadata:\n", "\nmetadata:\n" + replacement, StringComparison.Ordinal)
        );
    }
}
