// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace E2E.MobileExperimental.Core.IosXctest;

// The runner's own build: made once for each Xcode, version of the runner, and signature, and kept in the home folder.
// Upstream's `ios_xctest/build.rs`.
//
// The assembly carries the runner's sources, as upstream's driver does.

/// <summary>One source of the runner: its path under <c>IosRunner</c>, and what is in it.</summary>
internal sealed record Source(string Path, byte[] Content);

/// <summary>A built runner.</summary>
internal sealed class Artifact
{
    private readonly string _dir;
    private readonly bool _phone;

    private Artifact(string dir, string key, bool phone, string bundleId)
    {
        _dir = dir;
        Key = key;
        _phone = phone;
        BundleId = bundleId;
    }

    /// <summary>What it was built from, and for.</summary>
    public string Key { get; }

    public string BundleId { get; }

    internal string Dir => _dir;

    internal static Artifact At(string cache, string key, Signing? signing) =>
        new(
            System.IO.Path.Combine(cache, key),
            key,
            signing is not null,
            Signing.RunnerId(signing?.BundlePrefix ?? Build.SimulatorPrefix)
        );

    /// <summary>The app that hosts the runner.</summary>
    public string App() =>
        Path.Combine(_dir, _phone ? "Release-iphoneos" : "Release-iphonesimulator", $"{Build.Target}-Runner.app");

    /// <summary>Keeps the build where it is, together with others that install it, until the lock is disposed.</summary>
    internal FileGuard Keep(Call call) => Build.LockAs(Installs(), FileGuard.Shared, call);

    /// <summary>Puts new products in the place of the build, once nobody installs that one any more.</summary>
    [SlopwatchSuppress("SW003", "As upstream: there may be no build to move out of the way")]
    internal void Replace(string products, Call call)
    {
        using var alone = Build.Lock(Installs(), call);
        // A build that expired is in the way. A runner that still runs from it keeps its open files.
        var old = _dir + ".old";
        Build.TryRemove(old);
        try
        {
            Directory.Move(_dir, old);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // There was none.
        }

        try
        {
            Directory.Move(products, _dir);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Build.Failed("cannot move the build to", _dir, error);
        }

        Build.TryRemove(old);
    }

    internal string Plan() => System.IO.Path.Combine(_dir, "runner.xctestrun");

    public Profile? Profile() => IosXctest.Profile.Read(System.IO.Path.Combine(App(), "embedded.mobileprovision"));

    /// <summary>A copy of the test plan that carries one session's environment.</summary>
    public string SessionPlan(string udid, IReadOnlyList<(string Name, string Value)> environment)
    {
        XDocument plan;
        try
        {
            plan = Build.ReadPlan(File.ReadAllText(Plan()));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"the runner's test plan could not be read: {error.Message}")
            );
        }

        Build.Patch(plan, environment);
        // It stays beside the products, since `__TESTROOT__` in it means its own folder.
        var path = System.IO.Path.Combine(_dir, $"session-{udid}.xctestrun");
        Build.PrivateFile(path, Build.Xml(plan));
        return path;
    }

    /// <summary>Whether the build is there, and a phone would still run it.</summary>
    internal bool IsUsable(string? udid)
    {
        bool Signed() =>
            Profile() is { } profile && !profile.HasExpired() && (udid is null || profile.CoversDevice(udid));
        return File.Exists(Plan()) && (!_phone || Signed());
    }

    private string Installs() => _dir + ".installs.lock";
}

/// <summary>A lock on a file, shared or alone, until disposed. .NET-only: the <c>File</c> that upstream keeps locked.</summary>
internal sealed class FileGuard : IDisposable
{
    public const int Shared = 1;
    public const int Exclusive = 2;

    private const int NonBlocking = 4;
    private const int Unlock = 8;

    private readonly FileStream _stream;

    private FileGuard(FileStream stream)
    {
        _stream = stream;
    }

    /// <summary>Null while another holds the file in a way that this one cannot share.</summary>
    public static FileGuard? TryLock(string path, int operation)
    {
        // EWOULDBLOCK: 35 on macOS, 11 on Linux.
        var wouldBlock = OperatingSystem.IsMacOS() ? 35 : 11;
        var options = new FileStreamOptions
        {
            Mode = FileMode.OpenOrCreate,
            Access = FileAccess.Write,
            Share = FileShare.ReadWrite,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        FileStream stream;
        try
        {
            stream = new FileStream(path, options);
        }
        // .NET takes a shared lock of its own as it opens, which a lock that is held alone refuses.
        catch (IOException error) when (error.HResult == wouldBlock)
        {
            return null;
        }

        if (OperatingSystem.IsWindows() || Flock(stream.SafeFileHandle, operation | NonBlocking) == 0)
        {
            return new FileGuard(stream);
        }

        var errno = Marshal.GetLastPInvokeError();
        stream.Dispose();
        return errno == wouldBlock ? null : throw new IOException(Marshal.GetPInvokeErrorMessage(errno), errno);
    }

    public void Dispose()
    {
        // Unlocked by hand: a child that was just started may hold a copy of the file, and the lock with it.
        if (!OperatingSystem.IsWindows() && !_stream.SafeFileHandle.IsClosed)
        {
            _ = Flock(_stream.SafeFileHandle, Unlock);
        }

        _stream.Dispose();
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Flock(SafeFileHandle file, int operation);
#pragma warning restore SYSLIB1054
}

internal static class Build
{
    /// <summary>The start of the runner's bundle ids on a simulator, which needs no signature.</summary>
    internal const string SimulatorPrefix = "dev.e2e.mobile";

    internal const string Target = "E2EMobileRunner";

    /// <summary>The embedded name of a source of the runner starts with this.</summary>
    private const string Resources = "E2E.MobileExperimental.IosRunner/";

    private static readonly Lazy<IReadOnlyList<Source>> s_sources = new(ReadSources);

    /// <summary>The nine sources of the runner, by path.</summary>
    public static IReadOnlyList<Source> Sources => s_sources.Value;

    /// <summary>Makes a folder that only its owner reads: a session's token is inside.</summary>
    public static void PrivateDir(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(path);
            }
            else
            {
                // Every folder that is made, and not the last one alone, as a recursive `DirBuilder` does.
                var missing = new Stack<string>();
                for (var at = Path.GetFullPath(path); at is not null && !Directory.Exists(at); )
                {
                    missing.Push(at);
                    at = Path.GetDirectoryName(at);
                }

                foreach (var folder in missing)
                {
                    Directory.CreateDirectory(
                        folder,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    );
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Failed("cannot create", path, error);
        }
    }

    /// <summary>Writes a file that only its owner reads, whole or not at all.</summary>
    public static void PrivateFile(string path, byte[] content)
    {
        var scratch = Path.ChangeExtension(
            path,
            string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}.partial")
        );
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var file = new FileStream(scratch, options))
            {
                file.Write(content);
            }

            File.Move(scratch, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Failed("cannot write", path, error);
        }
    }

    /// <summary>The name of the build this machine needs now, which tells whether a runner that is up came from it.</summary>
    public static string CurrentKey(Signing? signing)
    {
        var (_, build) = Tool.XcodeVersion();
        return Key($"{build} {Tool.DeveloperDir()}", signing, Sources);
    }

    /// <summary>The runner, built first when it is not there. One process builds while the others that need the same build wait. No
    /// other build takes its place until the lock is disposed, so keep that until the runner is installed.</summary>
    public static (Artifact Artifact, FileGuard Installing) Ensure(
        string cache,
        string key,
        Signing? signing,
        string? udid,
        Call call
    )
    {
        var artifact = Artifact.At(cache, key, signing);
        PrivateDir(cache);
        if (Usable(artifact, udid, call) is { } built)
        {
            return (artifact, built);
        }

        using var turn = Lock(Path.Combine(cache, $"{artifact.Key}.lock"), call);
        if (Usable(artifact, udid, call) is { } meanwhile)
        {
            return (artifact, meanwhile);
        }

        var scratch = Path.Combine(cache, $"{artifact.Key}.partial");
        // What an earlier build left when its process was killed.
        TryRemove(scratch);
        try
        {
            BuildRunner(artifact, scratch, signing, udid, call);
        }
        finally
        {
            TryRemove(scratch);
        }

        return Usable(artifact, udid, call) is { } installing
            ? (artifact, installing)
            : throw new DriverFailureException(
                DriverFailure
                    .InvalidConfig(
                        $"the runner is built, and the profile that signs it does not include this device or has expired (team {signing?.Team})"
                    )
                    .WithHint(
                        "register the device at developer.apple.com and refresh the profile in Xcode, or set E2E_IOS_ALLOW_PROVISIONING_UPDATES=1 to let Xcode do both"
                    )
            );
    }

    /// <summary>A lock that every process on the machine shares, and that the system releases when its holder ends.</summary>
    public static FileGuard Lock(string path, Call call) => LockAs(path, FileGuard.Exclusive, call);

    internal static FileGuard LockAs(string path, int operation, Call call)
    {
        while (true)
        {
            try
            {
                if (FileGuard.TryLock(path, operation) is { } held)
                {
                    return held;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw Failed("cannot lock", path, error);
            }

            call.Wait(TimeSpan.FromMilliseconds(50));
        }
    }

    /// <summary>Names a build by everything that changes it.</summary>
    internal static string Key(string xcode, Signing? signing, IReadOnlyList<Source> sources)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Field(ReadOnlySpan<byte> bytes)
        {
            // Its length keeps one field from running into the next.
            Span<byte> length = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(length, (ulong)bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }

        Field(Encoding.UTF8.GetBytes(xcode));
        if (signing is null)
        {
            Field("simulator"u8);
        }
        else
        {
            Field(Encoding.UTF8.GetBytes(signing.Team));
            Field(Encoding.UTF8.GetBytes(signing.BundlePrefix));
        }

        foreach (var source in sources)
        {
            Field(Encoding.UTF8.GetBytes(source.Path));
            Field(source.Content);
        }

        var platform = signing is null ? "iphonesimulator" : "iphoneos";
        return $"{platform}-{Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, 10))}";
    }

    internal static List<string> Arguments(string project, string output, Signing? signing, string? udid)
    {
        List<string> arguments = ["build-for-testing", "-quiet", "-scheme", Target, "-project"];
        arguments.AddRange([project, "-derivedDataPath", output]);
        // The user's Xcode may put products in a folder of its own, and then not in the one above.
        arguments.Add("-IDEBuildLocationStyle=Unique");
        // Xcode registers only the phone it builds for.
        var registers = signing?.UpdateProfiles == true ? udid : null;
        var platform =
            registers is not null ? $"id={registers}"
            : signing is not null ? "generic/platform=iOS"
            : "generic/platform=iOS Simulator";
        arguments.AddRange(["-destination", platform]);
        if (registers is not null)
        {
            arguments.AddRange(["-destination-timeout", "20", "-allowProvisioningDeviceRegistration"]);
        }

        arguments.AddRange(["COMPILER_INDEX_STORE_ENABLE=NO", "DEBUG_INFORMATION_FORMAT=dwarf"]);
        // A simulator runs on this Mac, whose chip may not be an iPhone's.
        var chip = signing is null && RuntimeInformation.ProcessArchitecture == Architecture.X64 ? "x86_64" : "arm64";
        arguments.AddRange([$"ARCHS={chip}", "ONLY_ACTIVE_ARCH=NO"]);
        if (signing is not null)
        {
            arguments.AddRange([
                $"DEVELOPMENT_TEAM={signing.Team}",
                "CODE_SIGN_STYLE=Automatic",
                $"E2E_BUNDLE_PREFIX={signing.BundlePrefix}",
            ]);
            if (signing.UpdateProfiles)
            {
                arguments.Add("-allowProvisioningUpdates");
            }
        }

        return arguments;
    }

    /// <summary>.NET-only: a test plan as XML, which keeps the type of every value.</summary>
    internal static XDocument ReadPlan(string text)
    {
        using var reader = System.Xml.XmlReader.Create(
            new StringReader(text),
            new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null }
        );
        return XDocument.Load(reader);
    }

    /// <summary>Turns off what Xcode adds to a test run and a server has no use for: a screen recording that runs all along, its
    /// attachments and diagnostics, and libraries that watch the app for slow code. Sets the runner's environment.</summary>
    internal static void Patch(XDocument plan, IReadOnlyList<(string Name, string Value)> environment)
    {
        var test =
            (plan.Root?.Element("dict") is { } root ? Value(root, Target) : null) is { } found && found.Name == "dict"
                ? found
                : throw new DriverFailureException(DriverFailure.Engine($"the runner's test plan has no {Target}"));
        Set(test, "PreferredScreenCaptureFormat", new XElement("string", "screenshots"));
        Set(test, "SystemAttachmentLifetime", new XElement("string", "keepNever"));
        Set(test, "UserAttachmentLifetime", new XElement("string", "keepNever"));
        Set(test, "DiagnosticCollectionPolicy", new XElement("integer", 0));
        Remove(test, "UITargetAppPerformanceAntipatternCheckerEnabled");
        Remove(test, "ProcessNamesForCrashReportCollection");
        if (Value(test, "EnvironmentVariables") is null)
        {
            Set(test, "EnvironmentVariables", new XElement("dict"));
        }

        foreach (var place in (string[])["EnvironmentVariables", "TestingEnvironmentVariables"])
        {
            if (Value(test, place) is not { Name.LocalName: "dict" } variables)
            {
                continue;
            }

            // Xcode 27 inserts libRPAC.dylib here, which slows down every call into the app.
            if (Value(variables, "DYLD_INSERT_LIBRARIES") is not { Name.LocalName: "string" } libraries)
            {
                continue;
            }

            var kept = string.Join(
                ':',
                libraries
                    .Value.Split(':')
                    .Where(library =>
                        library.Length != 0 && !library.EndsWith("libRPAC.dylib", StringComparison.Ordinal)
                    )
            );
            if (kept.Length == 0)
            {
                Remove(variables, "DYLD_INSERT_LIBRARIES");
            }
            else
            {
                libraries.Value = kept;
            }
        }

        if (Value(test, "EnvironmentVariables") is { Name.LocalName: "dict" } set)
        {
            foreach (var (name, value) in environment)
            {
                Set(set, name, new XElement("string", value));
            }
        }
    }

    internal static byte[] Xml(XDocument plan)
    {
        using var bytes = new MemoryStream();
        var settings = new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
        using (var writer = System.Xml.XmlWriter.Create(bytes, settings))
        {
            plan.Save(writer);
        }

        return bytes.ToArray();
    }

    /// <summary>The value of a key of a plist's dictionary, which follows it.</summary>
    internal static XElement? Value(XElement dictionary, string key) =>
        Key(dictionary, key)?.ElementsAfterSelf().FirstOrDefault();

    internal static DriverFailureException Failed(string what, string path, Exception error) =>
        new(DriverFailure.Engine($"{what} {path}: {error.Message}"));

    /// <summary>.NET-only: Rust's <c>remove_dir_all</c> whose failure is ignored.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a removal that fails is ignored")]
    internal static void TryRemove(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It was not there, or something still holds it.
        }
    }

    private static XElement? Key(XElement dictionary, string key) =>
        dictionary.Elements("key").FirstOrDefault(element => element.Value == key);

    private static void Remove(XElement dictionary, string key)
    {
        if (Key(dictionary, key) is { } found)
        {
            found.ElementsAfterSelf().FirstOrDefault()?.Remove();
            found.Remove();
        }
    }

    private static void Set(XElement dictionary, string key, XElement value)
    {
        if (Value(dictionary, key) is { } old)
        {
            old.ReplaceWith(value);
        }
        else
        {
            Remove(dictionary, key);
            dictionary.Add(new XElement("key", key), value);
        }
    }

    /// <summary>The build that is there and usable, kept where it is.</summary>
    private static FileGuard? Usable(Artifact artifact, string? udid, Call call)
    {
        var installing = artifact.Keep(call);
        var usable = false;
        try
        {
            usable = artifact.IsUsable(udid);
            return usable ? installing : null;
        }
        finally
        {
            if (!usable)
            {
                installing.Dispose();
            }
        }
    }

    private static void BuildRunner(Artifact artifact, string scratch, Signing? signing, string? udid, Call call)
    {
        var project = Path.Combine(scratch, "source");
        foreach (var source in Sources)
        {
            var path = Path.Combine(project, source.Path);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? project);
                File.WriteAllBytes(path, source.Content);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw Failed("cannot write", path, error);
            }
        }

        var output = Path.Combine(scratch, "output");
        var xcodebuild = Tool.XcodeTool("xcodebuild")
            .Args(Arguments(Path.Combine(project, $"{Target}.xcodeproj"), output, signing, udid));
        var ran = Tool.Run(xcodebuild, call);
        var products = Path.Combine(output, "Build", "Products");
        var plan = Directory.Exists(products)
            ? Directory.EnumerateFiles(products).FirstOrDefault(path => Path.GetExtension(path) == ".xctestrun")
            : null;
        if (plan is null || !ran.Ok)
        {
            var log = $"{Encoding.UTF8.GetString(ran.Stdout)}\n{ran.Stderr}";
            if (signing is not null && Signing.Explain(log, signing) is { } explained)
            {
                throw new DriverFailureException(explained);
            }

            var errors = log.ReplaceLineEndings("\n")
                .Split('\n')
                .Where(line => line.Contains("error:", StringComparison.Ordinal))
                .Take(6)
                .ToList();
            var shown = errors.Count == 0 ? Tool.Tail(log, 8) : string.Join('\n', errors);
            throw new DriverFailureException(
                DriverFailure.Engine($"Xcode could not build the XCTest runner:\n{shown}")
            );
        }

        try
        {
            File.Move(plan, Path.Combine(products, "runner.xctestrun"), overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Failed("cannot move", plan, error);
        }

        artifact.Replace(products, call);
    }

    private static List<Source> ReadSources()
    {
        var assembly = typeof(Build).Assembly;
        var sources = new List<Source>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            var normal = name.Replace('\\', '/');
            if (!normal.StartsWith(Resources, StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)!;
            using var content = new MemoryStream();
            stream.CopyTo(content);
            sources.Add(new Source(normal[Resources.Length..], content.ToArray()));
        }

        return [.. sources.OrderBy(source => source.Path, StringComparer.Ordinal)];
    }
}
