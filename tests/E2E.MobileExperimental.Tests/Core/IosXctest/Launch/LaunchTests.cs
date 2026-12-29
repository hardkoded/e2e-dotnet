// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Launch;

/// <summary>Upstream's <c>ios_xctest/launch.rs</c> tests.</summary>
public sealed class LaunchTests
{
    /// <summary>A Mac with no keys, and with this team in its environment.</summary>
    private sealed class Bare(string? team) : IKeys
    {
        public string? Variable(string name) => name == "E2E_IOS_TEAM_ID" ? team : null;

        public IReadOnlyList<E2E.MobileExperimental.Core.IosXctest.Identity> Identities() => [];

        public IReadOnlyList<Profile> Profiles() => [];
    }

    [Fact]
    public void A_phone_needs_a_team_and_a_simulator_does_not()
    {
        Assert.False(Place.New("8A1B2C3D-0000-4000-8000-00000000000F", new Bare(null)).IsPhone());
        var refused = Fakes.Fails(() => Place.New("00008150-001A2B3C4D5E6F70", new Bare(null)));
        Assert.Equal(DriverErrorCode.InvalidConfig, refused.Code);
        var team = new Bare("ABCDE12345");
        Assert.Equal("dev.e2e.abcde12345", Place.New("00008150-001A2B3C4D5E6F70", team).Signing!.BundlePrefix);
        // The id is part of file names and of xcodebuild's destination.
        Assert.Throws<DriverFailureException>(() => Place.New("../x,name=y", team));
    }

    [Fact]
    public void A_runner_listens_beyond_loopback_only_for_a_phone_in_a_tunnel()
    {
        static bool Binds(bool any) => Launcher.RunnerEnvironment(4711, "secret", any).Contains(("E2E_BIND", "any"));
        Assert.True(Binds(true) && !Binds(false));
    }
}
