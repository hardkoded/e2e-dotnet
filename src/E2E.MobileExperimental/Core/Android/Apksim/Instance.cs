// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// What an instance is on disk: `<root>/run/<instance>`, with its socket, its apps, and the report of its last crash.
// Upstream's `android/apksim/instance.rs`.

/// <summary>The instances of a user, and what a name and a package may be.</summary>
internal sealed class Instances(string root)
{
    /// <summary>What the engine takes for a name, less the ones that read as an option, a hidden file, or a window's id.</summary>
    public static bool IsName(string name) =>
        name.Length is > 0 and <= 64
        && (char.IsAsciiLetterOrDigit(name[0]) || name[0] == '_')
        && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.')
        && !name.All(char.IsAsciiDigit);

    /// <summary>An Android package, which the CLI and a path can take as it is.</summary>
    public static bool IsPackage(string package) =>
        package.Contains('.', StringComparison.Ordinal)
        && package
            .Split('.')
            .All(segment =>
                segment.Length > 0
                && char.IsAsciiLetter(segment[0])
                && segment.All(character => char.IsAsciiLetterOrDigit(character) || character == '_')
            );

    /// <summary>Where the CLI keeps them.</summary>
    public static Instances OfUser()
    {
        if (Environment.GetEnvironmentVariable("DROIDSIM_ROOT") is { Length: > 0 } named)
        {
            return new Instances(named);
        }

        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        return home.Length > 0
            ? new Instances(Path.Combine(home, ".apksim"))
            : throw new DriverFailureException(
                DriverFailure
                    .Engine("this user has no home directory, so there are no apksim instances")
                    .WithHint("set DROIDSIM_ROOT")
            );
    }

    private string Runs() => Path.Combine(root, "run");

    private List<string> Names()
    {
        try
        {
            var names = Directory
                .EnumerateFileSystemEntries(Runs())
                .Select(path => Path.GetFileName(path))
                .Where(IsName)
                .ToList();
            names.Sort(StringComparer.Ordinal);
            return names;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The instances there are, and whether an app runs in each. One that another user could have put there is left out.</summary>
    [SlopwatchSuppress("SW003", "As upstream: what is not there yet, or not this user's, is passed over")]
    [UnsupportedOSPlatform("windows")]
    public List<(string Name, bool Runs)> Found(Call call)
    {
        var instances = new List<Instance>();
        foreach (var name in Names())
        {
            try
            {
                var instance = Instance(name, call);
                if (Directory.Exists(instance.Directory))
                {
                    instances.Add(instance);
                }
            }
            catch (DriverFailureException)
            {
                // Left out.
            }
        }

        var answers = new bool[instances.Count];
        var failures = new Exception?[instances.Count];
        var asked = instances
            .Select(
                (instance, at) =>
                {
                    var thread = new Thread(() =>
                    {
                        try
                        {
                            answers[at] = instance.Control().Answers(call);
                        }
#pragma warning disable CA1031 // A failure goes to the thread that asked.
                        catch (Exception error)
#pragma warning restore CA1031
                        {
                            failures[at] = error;
                        }
                    });
                    thread.Start();
                    return thread;
                }
            )
            .ToList();
        // Every ping keeps to the call, so a join ends.
        asked.ForEach(thread => thread.Join());
        // As upstream: a ping that crashed counts as no answer, and a call that is over is a failure.
        if (failures.OfType<DriverFailureException>().FirstOrDefault() is { } failure)
        {
            throw new DriverFailureException(failure.Failure);
        }

        return instances.Select((instance, at) => (instance.Name, answers[at])).ToList();
    }

    /// <summary>
    /// One instance, which need not exist: the first install creates it. Whoever can write in its directory can stand in for
    /// the engine, and read all that is typed.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    public Instance Instance(string name, Call call)
    {
        var directory = Path.Combine(Runs(), name);
        foreach (var (path, follows) in new[] { (root, true), (Runs(), true), (directory, false) })
        {
            Look(path, follows, call);
        }

        // A Mac's disk finds `Demo` for `demo`, while the engine keeps the two apart.
        var names = Names();
        if (
            Path.Exists(directory)
            && !names.Contains(name, StringComparer.Ordinal)
            && names.FirstOrDefault(other => string.Equals(other, name, StringComparison.OrdinalIgnoreCase)) is { } twin
        )
        {
            throw new DriverFailureException(
                DriverFailure
                    .InvalidConfig($"{call.Label}: there is no apksim instance {name}, but one named {twin}")
                    .WithHint($"write {ApksimBackend.IdOf(twin)}")
            );
        }

        return new Instance(name, directory);
    }

    /// <summary>Refuses a directory that is not this user's own. One that is not there is fine.</summary>
    [SlopwatchSuppress("SW003", "As upstream: what is not there yet, or not this user's, is passed over")]
    [UnsupportedOSPlatform("windows")]
    private static void Look(string path, bool follows, Call call)
    {
        DriverFailureException Refuse(string why) =>
            new(
                DriverFailure
                    .InvalidConfig($"{call.Label}: {path} {why}, so it is not used")
                    .WithHint(
                        "apksim instances belong to one user: take the others' access away with `chmod go-w`, or remove it and install the app again"
                    )
            );

        try
        {
            var attributes = File.GetAttributes(path);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                if (!follows)
                {
                    throw Refuse("is a link");
                }

                // A link that leads nowhere is as good as nothing.
                if (!Path.Exists(new FileInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName))
                {
                    return;
                }
            }

            if (!Directory.Exists(path))
            {
                throw Refuse("is no directory");
            }

            var others = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
            if (Posix.Stat(path)?.User != Posix.EffectiveUser() || (File.GetUnixFileMode(path) & others) != 0)
            {
                throw Refuse("belongs to another user or can be written by others");
            }
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            // Not there yet.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: could not look at {path}: {error.Message}")
            );
        }
    }
}

/// <summary>Which crash report was the last one.</summary>
internal readonly record struct Report((DateTime Modified, long Length, ulong Inode)? Seen);

/// <summary>One instance. Upstream's <c>Instance</c>.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed record Instance(string Name, string Directory)
{
    /// <summary>A report starts with what happened and goes on with the engine's log, which has everything that was typed.</summary>
    private const int ReportHead = 4 * 1024;

    public Control Control() => new(Path.Combine(Directory, "control.sock"));

    /// <summary>Where an app is installed.</summary>
    public string? App(string package)
    {
        try
        {
            // A package has no `-`, and what follows the first one is random.
            return System
                .IO.Directory.EnumerateFileSystemEntries(Path.Combine(Directory, "data", "app"))
                .FirstOrDefault(path =>
                    Path.GetFileName(path) is var name
                    && name.IndexOf('-', StringComparison.Ordinal) is var dash and >= 0
                    && name[..dash] == package
                    && File.Exists(Path.Combine(path, "base.apk"))
                );
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string RequireApp(string package, Call call)
    {
        if (!Instances.IsPackage(package))
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{call.Label}: \"{package}\" is no Android package")
            );
        }

        return App(package)
            ?? throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.AppNotInstalled,
                    $"{call.Label}: {package} is not installed in {ApksimBackend.IdOf(Name)}"
                ).WithHint("each apksim instance has its own apps: install the APK in this one")
            );
    }

    /// <summary>Empties what the app keeps, and leaves the directories the engine made for it.</summary>
    /// <exception cref="IOException">The data could not be removed, or a link is on the way to it.</exception>
    public void ClearData(string package)
    {
        var data = Path.Combine(Directory, "data");
        string[] kept = [Path.Combine(data, "data", package), Path.Combine(data, "user_de", "0", package)];
        // A doubled slash in `DROIDSIM_ROOT` would keep the walk from ever meeting the instance.
        var top = Path.GetFullPath(Directory);
        foreach (var directory in kept.Select(Path.GetFullPath))
        {
            // What a link on the way leads to is no part of the instance.
            for (var path = directory; path is not null && path != top; path = Path.GetDirectoryName(path))
            {
                if (new FileInfo(path).LinkTarget is not null)
                {
                    throw new IOException($"{path} is a link");
                }
            }

            if (!Path.Exists(directory))
            {
                continue;
            }

            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                // A link is removed, and what it leads to stays.
                if (entry is DirectoryInfo folder && folder.LinkTarget is null)
                {
                    folder.Delete(recursive: true);
                }
                else
                {
                    File.Delete(entry.FullName);
                }
            }
        }
    }

    public string CrashReport() => Path.Combine(Directory, "last_crash.txt");

    public Report LastReport()
    {
        var file = new FileInfo(CrashReport());
        return file.Exists && Posix.Stat(file.FullName) is { } seen
            ? new Report((file.LastWriteTimeUtc, file.Length, seen.Inode))
            : new Report(null);
    }

    /// <summary>Why the app crashed, from the head of the report. The rest of it repeats what was typed.</summary>
    public string? CrashReason()
    {
        var head = new byte[ReportHead];
        int read;
        try
        {
            using var file = File.OpenRead(CrashReport());
            read = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var reason = AndroidBackend
            .Lines(Encoding.UTF8.GetString(head, 0, read))
            .TakeWhile(line => !line.StartsWith("-----", StringComparison.Ordinal))
            .FirstOrDefault(line => line.StartsWith("reason:", StringComparison.Ordinal))
            ?["reason:".Length..].Trim();
        return string.IsNullOrEmpty(reason) ? null : reason;
    }
}
