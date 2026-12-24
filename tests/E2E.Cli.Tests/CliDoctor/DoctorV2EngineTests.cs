// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Cli.Tests.CliDoctor;

/// <summary>
/// .NET-only (#3849): <see cref="Doctor.RunAsync"/> runs the <see cref="Engine{TWorkerData}.Doctor"/> of a target that declares a v2 engine, with no
/// <see cref="EngineHandle"/> behind it. Upstream's targets only ever hold a v2 engine, so every upstream doctor test runs one.
/// </summary>
public sealed class DoctorV2EngineTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-doctor-v2-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Reports_the_findings_of_a_v2_engine_doctor_under_its_target()
    {
        var engine = new Engine<object>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "v2",
            Version = "1.0.0",
            Platform = "web",
            Doctor = _ =>
                Task.FromResult<IReadOnlyList<EngineDoctorCheck>>([
                    new EngineDoctorCheck("browser", EngineDoctorStatus.Pass, "found"),
                ]),
        };
        var report = await Doctor.RunAsync(
            new DoctorOptions
            {
                Version = "0.0.0",
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Notice = (_, _) => { },
                RawConfig = E2EConfig.Default(_dir).WithTarget("kiosk", engine),
            },
            CancellationToken.None
        );

        Assert.Contains(report.Checks, check => check.Target == "kiosk" && check.Status == DoctorStatus.Pass);
        Assert.DoesNotContain(report.Checks, check => check.Target == "kiosk" && check.Status == DoctorStatus.Fail);
    }
}
