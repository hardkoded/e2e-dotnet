// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;
using static E2E.MobileExperimental.Tests.Core.Android.Apksim.ApksimFakes;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>Upstream's <c>tests</c> of <c>android/apksim/doctor.rs</c>.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class DoctorTests
{
    [FactUnix]
    public void An_engine_is_known_by_the_commands_it_has()
    {
        var help = Encoding.UTF8.GetString(Fixture("comp-help"));
        Assert.Empty(ApksimDoctor.Misses(help));
        Assert.Equal(
            ["dump-views"],
            ApksimDoctor.Misses(help.Replace("dump-views", "views", StringComparison.Ordinal))
        );
    }
}
