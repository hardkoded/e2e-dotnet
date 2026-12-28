// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using CoreDoctor = E2E.MobileExperimental.Core.Android.Doctor;

namespace E2E.MobileExperimental.Tests.Core.Doctor;

/// <summary>Upstream's tests in <c>android/doctor.rs</c>.</summary>
public sealed class DoctorTests
{
    [Fact]
    public void No_device_is_a_failure_unless_one_can_be_booted()
    {
        static Listed Phone(string state) => new("R58M123", state, null);
        Assert.Equal(
            [DoctorStatus.Fail, DoctorStatus.Warn],
            new[] { CoreDoctor.Pool([], false).Status, CoreDoctor.Pool([], true).Status }
        );
        Assert.Equal(
            [DoctorStatus.Pass, DoctorStatus.Warn],
            new[]
            {
                CoreDoctor.Pool([Phone("device")], false).Status,
                CoreDoctor.Pool([Phone("offline")], false).Status,
            }
        );
    }
}
