// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace DesktopTestbed.Windows.E2ETests.Fixtures;

/// <summary>
/// The suite's base class, the port of upstream's <c>@e2e-dev/desktop</c> <c>test</c> with <c>e2e.windows.config.ts</c>: <see cref="DesktopTest"/>
/// over the Windows Forms sign-in form, skipped off Windows, with the credential <c>ada</c> that upstream's <c>e2e.config.ts</c> declares.
/// </summary>
public abstract class TestbedTest : DesktopTest
{
    /// <summary>Skips the whole fixture before a session starts: the engine drives Windows apps only.</summary>
    [OneTimeSetUp]
    public void RequireWindowsAndDeclareAda()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("This suite drives a Windows app.");
        }

        Environment.SetEnvironmentVariable("E2E_USER_ADA_USERNAME", "ada");
        Environment.SetEnvironmentVariable("E2E_USER_ADA_PASSWORD", "hunter2");
    }

    /// <summary>
    /// The test's context: the app with every window it has open as a screen, which <c>Screen</c> stays off but the first. Upstream's <c>context</c>
    /// fixture, a <c>WindowContext</c> on the desktop engine.
    /// </summary>
    protected WindowContext ScreenContext => (WindowContext)Context.Context!;

    /// <summary>Runs a step that must fail and returns what it threw, as upstream's <c>.then(() =&gt; undefined, (cause) =&gt; cause)</c> does.</summary>
    protected static async Task<Exception> RefusedAsync(Func<Task> step)
    {
        var refused = await Assert.CatchAsync<Exception>(async () => await step());
        return refused!;
    }
}
