// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace ElectronTestbed.E2ETests.Fixtures;

/// <summary>
/// The suite's base class, the port of upstream's <c>@e2e-dev/electron</c> <c>test</c> with the testbed's <c>e2e.config.ts</c>: the windows stay
/// hidden unless <c>E2E_ELECTRON_HEADED=1</c> (the app reads <c>E2E_ELECTRON_HIDDEN</c>), and the credential <c>ada</c> is declared.
/// </summary>
public abstract class TestbedTest : ElectronTest
{
    static TestbedTest()
    {
        Environment.SetEnvironmentVariable("E2E_USER_ADA_USERNAME", "ada");
        Environment.SetEnvironmentVariable("E2E_USER_ADA_PASSWORD", "hunter2");
    }

    /// <summary>
    /// The test's context: the app with every window it has open as a screen, which <c>Screen</c> stays off but the first. Upstream's <c>context</c>
    /// fixture, a <c>WindowContext</c> on the Electron engine.
    /// </summary>
    protected WindowContext ScreenContext => (WindowContext)Context.Context!;

    /// <summary>The window that is active now, as a screen. Throws <c>INVALID_STATE</c> while the app has no open window.</summary>
    protected async Task<WindowScreen> ActiveScreenAsync()
    {
        foreach (var each in await ScreenContext.ScreensAsync())
        {
            if (await each.IsActiveAsync())
            {
                return each;
            }
        }

        throw new E2EException("INVALID_STATE", "the app has no active window");
    }

    /// <summary>Upstream's <c>expect(screen)</c> on an Electron window.</summary>
    protected static IElectronExpectation ExpectScreen(Screen screen) =>
        E2E.Expect.Of<IElectronExpectation>(screen.Members<ElectronScreenMembers>());

    /// <summary>Upstream's <c>screen.keyboard</c> on an Electron window.</summary>
    protected static ElectronKeyboard KeyboardOf(Screen screen) => (ElectronKeyboard)screen.Keyboard;

    /// <summary>Upstream's <c>screen.mouse</c>.</summary>
    protected static ElectronMouse MouseOf(Screen screen) => screen.Members<ElectronScreenMembers>().Mouse;

    /// <summary>Hides the windows as upstream's <c>electron({ env })</c> does.</summary>
    protected override ElectronOptions CreateElectronOptions() =>
        new()
        {
            Env = new Dictionary<string, string>
            {
                ["E2E_ELECTRON_HIDDEN"] = Environment.GetEnvironmentVariable("E2E_ELECTRON_HEADED") == "1" ? "0" : "1",
            },
        };

    /// <summary>What a step threw, or null: upstream's <c>failure</c>, which turns a rejected promise into a value. A refusal thrown before the first await counts too.</summary>
    protected static async Task<E2EException?> FailureAsync(Func<Task> step)
    {
        try
        {
            await step();
            return null;
        }
        catch (E2EException error)
        {
            return error;
        }
    }

    /// <summary>What a step that must fail threw: <see cref="FailureAsync"/>, failing the test when the step passed.</summary>
    protected static async Task<E2EException> RefusedAsync(Func<Task> step)
    {
        var error = await FailureAsync(step);
        Assert.NotNull(error);
        return error;
    }

    /// <summary>A result of <c>evaluate</c> as JSON text, so a test compares it as vitest's <c>toEqual</c> does.</summary>
    protected static string Json(object? value) => JsonSerializer.Serialize(value);
}
