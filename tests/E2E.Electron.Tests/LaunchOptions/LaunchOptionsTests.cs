// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Settle;
using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.LaunchOptions;

/// <summary>Ported from <c>describe('launch options')</c> in upstream's <c>packages/electron/tests/unit/launch-options.test.ts</c>.</summary>
public sealed class LaunchOptionsTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("e2e-electron-options-").FullName;

    public void Dispose() => Directory.Delete(_data, true);

    [Fact]
    public async Task Opens_once_keeps_a_running_app_as_it_is_refuses_new_options_until_close_or_restart_and_relaunches_on_restart()
    {
        var (surface, extras) = Launching();
        var extension = ElectronExtension.Create(
            surface,
            new TestSteps(TimeSpan.FromSeconds(5)),
            TestSteps.Screen(),
            "attempt"
        );
        var context = Assert.IsType<ElectronContextMembers>(extension.Context).GetType();
        Assert.Null(context.GetMethod("CloseAsync"));
        Assert.Null(context.GetMethod("LaunchAsync"));
        await surface.OpenAppAsync(Env("bar"), Call());
        await surface.OpenAppAsync(null, Call());
        Assert.Single(extras);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() => surface.OpenAppAsync(Env("baz"), Call()));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains(
            "the app is already running; pass { restart: true } or call app.close() first",
            refused.Message
        );
        await surface.OpenAppAsync(Env("baz") with { Restart = true }, Call());
        Assert.Equal(["FOO=bar", "FOO=baz"], Envs(extras));
        await surface.CloseAppAsync(Call());
        await surface.OpenAppAsync(null, Call());
        Assert.Equal(["FOO=bar", "FOO=baz", ""], Envs(extras));
        await surface.CloseAppAsync(Call());
        await surface.OpenAppAsync(new ElectronAppOpenOptions { Env = new Dictionary<string, string>() }, Call());
        Assert.Empty(extras[^1]!.Env);
    }

    [Fact]
    public async Task Restarts_with_the_target_defaults_after_a_one_shot_override()
    {
        var (surface, extras) = Launching();
        await surface.OpenAppAsync(Env("bar"), Call());
        await surface.OpenAppAsync(new ElectronAppOpenOptions { Restart = true }, Call());
        Assert.Equal(["FOO=bar", ""], Envs(extras));
    }

    [Fact]
    public async Task Names_the_call_in_what_it_refuses()
    {
        var (surface, _) = Launching();
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            surface.OpenAppAsync(new { Bogus = true }, Call())
        );
        Assert.Matches(@"app\.open\(\) options", refused.Message);
    }

    /// <summary>Leaves out the unknown option (<c>{ timeoutMs: 5 }</c>) upstream refuses on each call, which the port's typed options cannot hold.</summary>
    [Fact]
    public async Task Partial_rejects_invalid_download_triggers_URLs_and_key_names_before_input()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var steps = new TestSteps(TimeSpan.FromSeconds(5));
        var extension = ElectronExtension.Create(surface, steps, TestSteps.Screen(), "attempt");
        var downloads = Assert.IsType<ElectronContextMembers>(extension.Context);
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => downloads.WaitForDownloadAsync(null!));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        var screen = ElectronScreenMembers.Create(surface, TestSteps.Screen(), steps);
        error = await Assert.ThrowsAnyAsync<E2EException>(() => screen.WaitForUrlAsync("relative/path"));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        var keyboard = ElectronKeyboard.Create(TestSteps.Screen().Keyboard, surface, steps);
        error = await Assert.ThrowsAnyAsync<E2EException>(() => keyboard.PressAsync("Shift+Nope"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }

    private static OperationContext Call() => SettleSupport.Operation(5000);

    private static ElectronAppOpenOptions Env(string foo) =>
        new() { Env = new Dictionary<string, string> { ["FOO"] = foo } };

    private static IEnumerable<string> Envs(List<LaunchExtra?> extras) =>
        extras.Select(extra => string.Join(",", extra!.Env.Select(pair => $"{pair.Key}={pair.Value}")));

    /// <summary>A surface whose app launches and quits at once, recording what each launch added. Upstream's <c>launching()</c>.</summary>
    private (ElectronSurface Surface, List<LaunchExtra?> Extras) Launching()
    {
        var (surface, _) = SettleSupport.NewSurface(out var app);
        surface.MidAttemptForTest(
            _data,
            new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = _data,
                ResolveSecret = (_, _) => Task.FromResult(""),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            },
            "/bin/electron"
        );
        var extras = new List<LaunchExtra?>();
        app.RunningOverride = false;
        app.QuitOverride = (_, _) =>
        {
            app.RunningOverride = false;
            return Task.CompletedTask;
        };
        app.LaunchOverride = (setup, _, _) =>
        {
            extras.Add(setup.Extra);
            app.RunningOverride = true;
            return Task.CompletedTask;
        };
        return (surface, extras);
    }
}
