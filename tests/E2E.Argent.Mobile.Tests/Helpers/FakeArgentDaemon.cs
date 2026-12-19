// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile.Tests;

/// <summary>
/// The lease's agent-device daemon, which a successful acquire starts and release stops: a stand-in that notes the stop in argent-cloud's
/// calls, to show its order against the logout (upstream's provider test mocks <c>startDaemon</c> and <c>stopDaemon</c>).
/// </summary>
internal sealed class FakeArgentDaemon(string calls) : IArgentDaemon
{
    public List<(DriverRequest Request, IReadOnlyDictionary<string, string?> Environment)> Started { get; } = [];

    public List<string> Stopped { get; } = [];

    public Task StartAsync(
        DriverRequest request,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    )
    {
        Started.Add((request, environment));
        return Task.CompletedTask;
    }

    public async Task StopAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    )
    {
        Stopped.Add(stateDirectory);
        await File.AppendAllTextAsync(calls, "agent-device daemon stop\n", cancellationToken);
    }
}
