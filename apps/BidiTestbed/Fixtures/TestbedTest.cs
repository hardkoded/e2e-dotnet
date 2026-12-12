// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace BidiTestbed.E2ETests.Fixtures;

/// <summary>
/// The suite's base class, the port of upstream's <c>@e2e-dev/bidi</c> <c>test</c> with the testbed's <c>e2e.config.ts</c>: the browser is the
/// one <c>E2E_BIDI_BROWSER</c> names (<c>chromium</c>, the default, or <c>firefox</c>), the credentials <c>ada</c> and <c>grace</c> are declared,
/// and so is the secret <c>apiToken</c>.
/// </summary>
public abstract class TestbedTest : BidiTest
{
    /// <summary>The secret <c>apiToken</c> of upstream's config, which <c>Secrets.Get("apiToken")</c> reads.</summary>
    protected const string ApiToken = "bidi-secret-token-7742";

    static TestbedTest()
    {
        Environment.SetEnvironmentVariable("E2E_USER_ADA_USERNAME", "ada");
        Environment.SetEnvironmentVariable("E2E_USER_ADA_PASSWORD", "ada-password-9421");
        Environment.SetEnvironmentVariable("E2E_USER_GRACE_USERNAME", "grace");
        Environment.SetEnvironmentVariable("E2E_USER_GRACE_PASSWORD", "grace-password-3817");
        Environment.SetEnvironmentVariable("E2E_SECRET_APITOKEN", ApiToken);
    }

    /// <summary>The members a bidi target adds to <c>screen</c>: <c>url</c>, <c>goto</c>, <c>evaluate</c>, <c>locator</c>, and <c>frameLocator</c>. Upstream's <c>screen.locator()</c> and its kin, which the port reads as <c>Members&lt;BidiScreenMembers&gt;()</c>.</summary>
    protected BidiScreenMembers ScreenMembers => BidiContext.Screen.Members<BidiScreenMembers>();

    /// <summary>The browser the run drives: <c>E2E_BIDI_BROWSER</c>, <c>chromium</c> or <c>firefox</c>. Upstream's <c>selectTargets</c>, whose <c>all</c> runs both.</summary>
    protected static BrowserName Browser =>
        Environment.GetEnvironmentVariable("E2E_BIDI_BROWSER") switch
        {
            null or "" or "chromium" => BrowserName.Chromium,
            "firefox" => BrowserName.Firefox,
            var other => throw new InvalidOperationException(
                $"Invalid E2E_BIDI_BROWSER: \"{other}\". Expected \"chromium\" or \"firefox\"."
            ),
        };

    /// <summary>
    /// The engine's options: the browser the run names. .NET-only: <c>E2E_BIDI_EXECUTABLE_PATH</c> names a browser to launch instead of the pinned
    /// build, and <c>E2E_BIDI_NO_SANDBOX=1</c> adds <c>--no-sandbox</c> for a run as root, where upstream's testbed has neither.
    /// </summary>
    protected override BidiOptions CreateBidiOptions() =>
        new()
        {
            Browser = Browser,
            ExecutablePath = Environment.GetEnvironmentVariable("E2E_BIDI_EXECUTABLE_PATH") is { Length: > 0 } path
                ? path
                : null,
            Args = Environment.GetEnvironmentVariable("E2E_BIDI_NO_SANDBOX") == "1" ? ["--no-sandbox"] : null,
        };

    /// <summary>
    /// The result of <c>context.evaluate</c> as a <typeparamref name="T"/>: upstream's <c>context.evaluate&lt;T&gt;(fn, arg)</c>, whose type parameter is
    /// the shape the page's JSON has.
    /// </summary>
    protected async Task<T> EvaluateAsync<T>(string function, object? arg = null)
    {
        var result = await BidiContext.EvaluateAsync(function, arg);
        return JsonSerializer.Deserialize<T>(result ?? default, JsonSerializerOptions.Web)!;
    }

    /// <summary>What a step threw, or null: upstream's <c>rejects.toMatchObject</c>, which turns a rejected promise into a value.</summary>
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
}
