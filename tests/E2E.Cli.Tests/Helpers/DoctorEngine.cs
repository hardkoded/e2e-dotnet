// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Cli.Tests.Helpers;

/// <summary>An engine whose doctor runs <paramref name="doctor"/>, for the <c>e2e doctor</c> tests. It starts no session.</summary>
internal sealed class DoctorEngine(
    string name,
    Func<EngineDoctorInfo, CancellationToken, Task<IReadOnlyList<EngineDoctorCheck>>> doctor
)
{
    /// <summary>This engine.</summary>
    public Engine<object> Engine =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = name,
            Version = "1.0.0",
            Platform = "web",
            Doctor = info => doctor(info, info.Signal),
        };
}
