// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>
/// Upstream's <c>MobileFixtures</c> type (<c>mobile/fixtures.ts</c>), whose <c>context</c> and <c>screen</c> a standalone launch hands out. Upstream has no
/// <c>it</c> for it, so these are .NET-only tests of the port's <see cref="Session{TFixtures}.Fixtures"/>.
/// </summary>
public sealed class MobileFixturesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-mobile-fixtures").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Hands_a_launched_session_its_mobile_context_and_screen()
    {
        var harness = Harness.Create();
        await using var host = await Launch.LaunchHostAsync(
            harness.Engine,
            new LaunchOptions
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                App = new LaunchApp { BundleId = "Settings" },
            }
        );
        await using var session = await host.NewSessionAsync();

        var fixtures = session.Fixtures;

        Assert.Same(session.Screen, fixtures.Screen);
        Assert.Equal("ios", session.Platform);
        var raw = fixtures.Context.UnstableRaw;
        Assert.Equal(new MobileMetadata(raw.DeviceId, raw.DeviceName, raw.Session), fixtures.Context.Metadata);
    }
}
