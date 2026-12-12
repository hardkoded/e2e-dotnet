// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.Engine;

public sealed class DeviceFixtureTests
{
    private static Task Tap(DeviceSession session, SemanticNode node) =>
        session.PerformAsync(node, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None);

    /// <summary>One <c>tv_remote</c> call, as the agent makes it.</summary>
    private static Task<string> RemoteTool(Harness h, string key) =>
        MobileTools
            .TvTools(h.Engine)["tv_remote"]
            .ExecuteAsync(new JsonObject { ["key"] = key }, CancellationToken.None);

    private static Harness Android(string? bundleId = null, bool pinned = true) =>
        Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            pinned,
            app => bundleId is null ? app : app with { BundleId = bundleId }
        );

    private static void AssertSelected(JsonObject selection, JsonNode? args)
    {
        foreach (var (key, value) in selection)
        {
            Assert.True(
                JsonNode.DeepEquals(value, args?[key]),
                $"expected {key} {value} in {args?.ToJsonString() ?? "null"}"
            );
        }
    }

    private static async Task NamesThePinnedDevice(Harness h, string artifactsDir, string udid)
    {
        var session = await OpenAttempt(h, artifactsDir);
        var before = h.Fake.Calls.Count;
        try
        {
            var device = session.Device;

            // closeApp ends agent-device's session, so from here on only the selection says which device is meant.
            await device.CloseAppAsync();
            await device.ClearKeychainAsync();
            await device.SetAppearanceAsync(Appearance.Dark);
            await session.StartVideoAsync(CancellationToken.None);
            await session.ClearStateAsync(CancellationToken.None);

            // These read the app the session has open: with a selection, Android would answer for the launcher after a closeApp.
            await device.ForegroundAppAsync();
            await session.ObserveAsync(CancellationToken.None);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }

        await session.DisposeAsync();
        var selection = "\"platform\":\"ios\",\"udid\":\"" + udid + "\"";
        // Disposing the session stops the recording it started, which is a second record call.
        var recording = h.Fake.Calls.First(call => call.Method == DeviceMethods.RecordingRecord);
        AssertSelected(JsonNode.Parse("{" + selection + "}")!.AsObject(), recording.Args);
        Assert.Equal("start", recording.Args?["action"]?.GetValue<string>());
        JsonAssert.Calls(
            h.Fake.Calls.Where(call => call.Method != DeviceMethods.RecordingRecord),
            before,
            ("apps.close", "{" + selection + ",\"app\":\"com.apple.Preferences\"}"),
            ("settings.update", "{" + selection + ",\"setting\":\"reset-keychain\",\"state\":\"clear\"}"),
            ("settings.update", "{" + selection + ",\"setting\":\"appearance\",\"state\":\"dark\"}"),
            (
                "settings.update",
                "{" + selection + ",\"setting\":\"clear-app-state\",\"state\":\"clear\",\"app\":\"Settings\"}"
            ),
            ("apps.open", "{" + selection + ",\"app\":\"Settings\",\"relaunch\":true}"),
            ("command.appState", "{}"),
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            ("sessions.close", "null")
        );
    }

    private static async Task<(Harness H, DeviceSession Session, Screen Screen)> WithSteps()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var screen = new Screen(
            session.ObserveAsync,
            session.PerformAsync,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            locate: async (expression, timeout, token) =>
                (await session.LocateAsync(expression, timeout, token)).ToArray()
        )
        {
            Steps = new StepRecorder("attempt"),
        };
        ((IEngineFixtureHost)session).CreateFixtures(new EngineFixtureContext(screen));
        return (h, session, screen);
    }

    private static JsonObject LocaleResult(JsonObject? args, string? previous) =>
        new() { ["locale"] = args?["state"]?.DeepClone(), ["previousLocale"] = previous };

    private static string LocaleCalls(Harness h, int skip) =>
        string.Join(
            ",",
            h.Fake.Calls.Skip(skip).Select(call => call.Method + ":" + call.Args?["state"]?.GetValue<string>())
        );

    // .NET-only: upstream's engine.test.ts has no `it` for context.locator. The attempt's context reaches the fixture through IEngineFixtureHost,
    // which upstream has as EngineFixtureContext handed to the engine's fixture factory.
    [Fact]
    public async Task Mints_a_locator_from_an_agent_device_selector_on_the_attempts_screen()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var cold = Assert.Throws<EngineException>(() => session.Device.Locator("id=ABOUT"));
        Assert.Equal("INVALID_STATE", cold.Code);
        var screen = new Screen(
            session.ObserveAsync,
            session.PerformAsync,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            locate: async (expression, timeout, token) =>
                (await session.LocateAsync(expression, timeout, token)).ToArray()
        );
        ((IEngineFixtureHost)session).CreateFixtures(new EngineFixtureContext(screen));

        var about = session.Device.Locator("id=ABOUT").First();
        Assert.Equal(1, await about.CountAsync());
        Assert.Equal(0, await session.Device.Locator("id=NOPE").CountAsync());
        Assert.Equal(1, await session.Device.Locator("id=NOPE || label=\"About\"").First().CountAsync());
        await about.TapAsync();
        JsonAssert.Args("""{"ref":"@e4","settle":true,"settleQuietMs":150}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Spells_a_launch_argument_object_for_the_platform_on_every_fresh_launch_of_the_pinned_app_and_sends_nothing_for_an_empty_object()
    {
        var ios = Harness.Create(app: app =>
            app with
            {
                BundleId = "com.example.app",
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["AppleLanguages"] = new[] { "fr", "en-GB" },
                    ["AppleLocale"] = "fr_FR",
                    ["e2e"] = true,
                    ["retries"] = 3,
                },
            }
        );
        var iosSession = await OpenAttempt(ios);
        await iosSession.RestartAsync(CancellationToken.None);
        Assert.Equal(
            JsonNode
                .Parse(
                    """{"platform":"ios","app":"com.example.app","relaunch":true,"launchArgs":["-AppleLanguages","(fr, en-GB)","-AppleLocale","fr_FR","-e2e","YES","-retries","3"]}"""
                )!
                .ToJsonString(),
            ios.Fake.LastArgs("apps.open")!.ToJsonString()
        );

        var android = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            app: app =>
                app with
                {
                    BundleId = "com.example.app",
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                    {
                        ["e2e"] = true,
                        ["locale"] = "fr_FR",
                        ["retries"] = 3,
                        ["tags"] = new[] { "a", "b" },
                    },
                }
        );
        var androidSession = await OpenAttempt(android);
        await androidSession.RestartAsync(CancellationToken.None);
        Assert.Equal(
            JsonNode
                .Parse(
                    """{"platform":"android","app":"com.example.app","relaunch":true,"launchArgs":["--ez","e2e","true","--es","locale","fr_FR","--ei","retries","3","--esa","tags","a,b"]}"""
                )!
                .ToJsonString(),
            android.Fake.LastArgs("apps.open")!.ToJsonString()
        );

        var empty = Harness.Create(app: app =>
            app with
            {
                BundleId = "com.example.app",
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>(),
            }
        );
        var emptySession = await OpenAttempt(empty);
        await emptySession.RestartAsync(CancellationToken.None);
        Assert.Equal(
            JsonNode.Parse("""{"platform":"ios","app":"com.example.app","relaunch":true}""")!.ToJsonString(),
            empty.Fake.LastArgs("apps.open")!.ToJsonString()
        );
    }

    [Fact]
    public async Task Fails_an_unleased_close_when_a_locale_cannot_be_put_back_even_if_the_session_close_never_answers()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
            args?["state"]?.GetValue<string>() == "en-GB"
                ? throw new AgentDeviceError("COMMAND_FAILED", "simctl spawn failed")
                : LocaleResult(args, "en-GB")
        );
        h.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
        var session = await OpenAttempt(h);
        await session.Device.SetLocaleAsync("fr-FR");
        await Assert.ThrowsAsync<EngineException>(() =>
            session.Surface.CloseAsync(TimeSpan.FromMilliseconds(400), CancellationToken.None)
        );
    }
}
