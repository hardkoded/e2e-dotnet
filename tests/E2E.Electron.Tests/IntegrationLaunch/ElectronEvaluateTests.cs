// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Numerics;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('electron.evaluate')</c> of <c>tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronEvaluateTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    /// <summary>
    /// Partial: upstream also hands <c>{ id: 1, extra: undefined }</c>, which C# has no value for (a null is JSON's own null and is sent as it is),
    /// so that argument is not checked.
    /// </summary>
    [Fact]
    public async Task Returns_a_number_JSON_has_no_word_for_and_refuses_an_argument_that_is_not_JSON_as_the_tests_own_mistake_Partial_no_undefined_argument()
    {
        var launched = _apps.AppWith($"app.whenReady().then(() => {{ {LaunchApp.Loaded}; }});");
        await launched.LaunchAsync();
        var app = launched.App;
        Assert.True(double.IsNaN((double)(await app.EvaluateAsync("() => Number.NaN", null))!));
        Assert.Equal(
            double.PositiveInfinity,
            (double)(await app.EvaluateAsync("() => Number.POSITIVE_INFINITY", null))!
        );
        Assert.Equal(
            "object",
            DomReads.Text(
                await app.EvaluateAsync("({ BrowserWindow }) => typeof BrowserWindow.getAllWindows()[0]", null)
            )
        );
        Assert.Equal(
            JsonValueKind.Object,
            (
                (JsonElement)(await app.EvaluateAsync("({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]", null))!
            ).ValueKind
        );
        var cyclic = new Dictionary<string, object?>();
        cyclic["self"] = cyclic;
        Assert.Equal("INVALID_ARGUMENT", (await RefusedAsync(app, cyclic)).Code);
        Assert.Equal("INVALID_ARGUMENT", (await RefusedAsync(app, new BigInteger(10))).Code);
        // The protocol would send these as null, or leave them out: the function would run on other data than the test's.
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await RefusedAsync(app, new Dictionary<string, object?> { ["value"] = double.PositiveInfinity })).Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await RefusedAsync(app, new Dictionary<string, object?> { ["fn"] = new Func<int>(() => 42) })).Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await RefusedAsync(app, new Dictionary<string, object?> { ["at"] = DateTime.UnixEpoch })).Code
        );
        var thrown = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.EvaluateAsync("() => { throw new Error('mine'); }", null)
        );
        Assert.Equal("EVALUATE_FAILED", thrown.Code);
        Assert.Equal("electron.evaluate: Error: mine", thrown.Message);
    }

    private static async Task<E2EException> RefusedAsync(AppProcess app, object? argument) =>
        await Assert.ThrowsAnyAsync<E2EException>(() => app.EvaluateAsync("() => 1", argument));
}
