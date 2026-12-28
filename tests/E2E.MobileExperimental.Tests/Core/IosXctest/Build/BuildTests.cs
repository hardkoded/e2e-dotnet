// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Runtime.CompilerServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreBuild = E2E.MobileExperimental.Core.IosXctest.Build;
using CoreSigning = E2E.MobileExperimental.Core.IosXctest.Signing;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Build;

/// <summary>Upstream's <c>ios_xctest/build.rs</c> tests.</summary>
public sealed class BuildTests
{
    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(
            Path.Combine(Path.GetDirectoryName(here)!, "../../../../../src/E2E.MobileExperimental/IosRunner")
        );

    [Fact]
    public void The_driver_carries_every_source_of_the_runner()
    {
        var root = Root();
        var found = Directory
            .EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(name => name is "xcuserdata" or "project.xcworkspace" or ".DS_Store"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(found, CoreBuild.Sources.Select(source => source.Path));
        Assert.Equal(9, CoreBuild.Sources.Count);
    }

    [FactUnix]
    public async Task A_new_build_waits_for_the_installs_of_the_one_it_replaces()
    {
        var cache = Directory.CreateTempSubdirectory("e2e-build-").FullName;
        var artifact = Artifact.At(cache, "iphoneos-1", null);
        var products = Path.Combine(cache, "products");
        foreach (var (directory, content) in new[] { (artifact.Dir, "old"), (products, "new") })
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(Path.Combine(directory, "runner.xctestrun"), content);
        }

        var call = Fakes.Call("boot", 60_000);
        using var first = artifact.Keep(call);
        using var second = artifact.Keep(call);
        FileGuard[] installs = [first, second];
        var replaced = Task.Run(() => artifact.Replace(products, call));
        foreach (var install in installs)
        {
            var done = await Task.WhenAny(replaced, Task.Delay(100));
            Assert.True(done != replaced, "it was replaced while a phone installed it");
            Assert.Equal("old", await File.ReadAllTextAsync(artifact.Plan()));
            install.Dispose();
        }

        await replaced;
        Assert.Equal("new", await File.ReadAllTextAsync(artifact.Plan()));
        Directory.Delete(cache, recursive: true);
    }

    [FactMac]
    public void An_event_that_raises_or_never_ends_holds_up_no_later_one()
    {
        var own = Directory.CreateTempSubdirectory("e2e-pending-").FullName;
        var header = CoreBuild.Sources.Single(source => source.Path == "Runner/Pending.h");
        File.WriteAllBytes(Path.Combine(own, "Pending.h"), header.Content);
        using (var test = typeof(BuildTests).Assembly.GetManifestResourceStream("ios_xctest.pending_test.m")!)
        using (var file = File.Create(Path.Combine(own, "pending_test.m")))
        {
            test.CopyTo(file);
        }

        var program = Path.Combine(own, "pending");
        static (bool Ok, string Said) Ran(string file, params string[] arguments)
        {
            var start = new ProcessStartInfo(file, arguments) { RedirectStandardError = true };
            using var process = Process.Start(start)!;
            var said = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromMinutes(2)) || !said.Wait(TimeSpan.FromSeconds(10)))
            {
                process.Kill(entireProcessTree: true);
                return (false, $"{file} did not end in time");
            }

            return (process.ExitCode == 0, said.Result);
        }

        var compiled = Ran(
            "/usr/bin/clang",
            "-fobjc-arc",
            "-fblocks",
            "-Wall",
            "-Werror",
            "-Wno-unused-parameter",
            "-framework",
            "Foundation",
            "-I",
            own,
            Path.Combine(own, "pending_test.m"),
            "-o",
            program
        );
        Assert.True(compiled.Ok, compiled.Said);
        var ran = Ran(program);
        Directory.Delete(own, recursive: true);
        Assert.True(ran.Ok, ran.Said);
    }

    [Fact]
    public void A_build_is_named_by_everything_that_changes_it()
    {
        static CoreSigning Team(string team, string prefix, bool update) => new(team, prefix, update);
        Source[] source = [new("a", "b"u8.ToArray())];
        var bare = CoreBuild.Key("27A1", null, source);
        Assert.StartsWith("iphonesimulator-", bare, StringComparison.Ordinal);
        Assert.Equal("iphonesimulator-".Length + 20, bare.Length);
        Assert.Equal(bare, CoreBuild.Key("27A1", null, source));
        var mine = Team("AAAAAAAAAA", "dev.e2e.a", false);
        string[] all =
        [
            bare,
            CoreBuild.Key("27A2", null, source),
            CoreBuild.Key("27A1", null, [new("ab", [])]),
            CoreBuild.Key("27A1", mine, source),
            CoreBuild.Key("27A1", Team("BBBBBBBBBB", "dev.e2e.a", false), source),
            CoreBuild.Key("27A1", Team("AAAAAAAAAA", "dev.e2e.b", false), source),
        ];
        Assert.Equal(all.Length, all.Distinct(StringComparer.Ordinal).Count());
        // It says how to get a profile, and the build is the same.
        Assert.Equal(all[3], CoreBuild.Key("27A1", Team("AAAAAAAAAA", "dev.e2e.a", true), source));
    }

    [Fact]
    public void Xcode_changes_the_apple_account_only_when_told_to()
    {
        static List<string> Built(bool update) =>
            CoreBuild.Arguments(
                "/p",
                "/o",
                new CoreSigning("AAAAAAAAAA", "dev.e2e.a", update),
                "00008150-001A2B3C4D5E6F70"
            );
        static string To(List<string> arguments) => arguments[arguments.IndexOf("-destination") + 1];
        Assert.DoesNotContain(Built(false), argument => argument.Contains("rovisioning", StringComparison.Ordinal));
        Assert.Equal("generic/platform=iOS", To(Built(false)));
        Assert.Contains("-allowProvisioningUpdates", Built(true));
        Assert.Contains("-allowProvisioningDeviceRegistration", Built(true));
        // Xcode registers no phone for a generic build.
        Assert.Equal("id=00008150-001A2B3C4D5E6F70", To(Built(true)));
        Assert.Contains("E2E_BUNDLE_PREFIX=dev.e2e.a", Built(false));
    }

    /// <summary>Xcode takes the setting only with its <c>=</c>.</summary>
    [Fact]
    public void The_products_go_where_the_driver_looks_whatever_xcode_is_set_to()
    {
        Assert.Contains("-IDEBuildLocationStyle=Unique", CoreBuild.Arguments("/p", "/o", null, null));
    }

    [Fact]
    public void A_test_plan_loses_what_xcode_adds_and_gets_the_session()
    {
        const string Text = """
            <?xml version="1.0"?><plist version="1.0"><dict><key>E2EMobileRunner</key><dict>
            <key>PreferredScreenCaptureFormat</key><string>screenRecording</string>
            <key>UITargetAppPerformanceAntipatternCheckerEnabled</key><true/>
            <key>TestBundlePath</key><string>__TESTHOST__/PlugIns/E2EMobileRunner.xctest</string>
            <key>EnvironmentVariables</key><dict><key>DYLD_INSERT_LIBRARIES</key><string>/usr/lib/libRPAC.dylib</string><key>OS_ACTIVITY_DT_MODE</key><string>YES</string></dict>
            <key>TestingEnvironmentVariables</key><dict><key>DYLD_INSERT_LIBRARIES</key><string>__TESTHOST__/Frameworks/libXCTestBundleInject.dylib:/usr/lib/libRPAC.dylib</string></dict>
            </dict><key>__xctestrun_metadata__</key><dict/></dict></plist>
            """;
        var plan = CoreBuild.ReadPlan(Text);
        CoreBuild.Patch(plan, [("E2E_PORT", "4711")]);
        var test = CoreBuild.Value(plan.Root!.Element("dict")!, "E2EMobileRunner")!;
        Assert.Equal("screenshots", CoreBuild.Value(test, "PreferredScreenCaptureFormat")!.Value);
        Assert.Equal("keepNever", CoreBuild.Value(test, "UserAttachmentLifetime")!.Value);
        Assert.Null(CoreBuild.Value(test, "UITargetAppPerformanceAntipatternCheckerEnabled"));
        Assert.NotNull(CoreBuild.Value(test, "TestBundlePath"));
        var environment = CoreBuild.Value(test, "EnvironmentVariables")!;
        Assert.Null(CoreBuild.Value(environment, "DYLD_INSERT_LIBRARIES"));
        Assert.NotNull(CoreBuild.Value(environment, "OS_ACTIVITY_DT_MODE"));
        Assert.Equal("4711", CoreBuild.Value(environment, "E2E_PORT")!.Value);
        // What injects the tests themselves has to stay.
        var injected = CoreBuild.Value(CoreBuild.Value(test, "TestingEnvironmentVariables")!, "DYLD_INSERT_LIBRARIES");
        Assert.Equal("__TESTHOST__/Frameworks/libXCTestBundleInject.dylib", injected!.Value);
        Assert.Throws<DriverFailureException>(() =>
            CoreBuild.Patch(CoreBuild.ReadPlan("<plist version=\"1.0\"><dict/></plist>"), [])
        );
    }
}
