// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Numerics;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('app.evaluate')</c> of <c>packages/electron/tests/integration/app-evaluate.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronEvaluateTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Returns_NaN_Infinity_and_an_object_through_its_toJSON_from_the_main_process_refuses_a_Map_result_and_an_argument_that_JSON_cannot_represent_and_reports_an_error_that_the_function_throws()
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
        Assert.Equal(
            "https://example.com/a",
            DomReads.Text(
                (
                    (JsonElement)(await app.EvaluateAsync("() => ({ link: new URL('https://example.com/a') })", null))!
                ).GetProperty("link")
            )
        );
        Assert.Equal(
            JsonValueKind.Object,
            (
                (JsonElement)
                    (await app.EvaluateAsync("({ ipcMain }) => ipcMain.on('e2e-probe', () => undefined)", null))!
            ).ValueKind
        );
        var page = launched.Windows.Current()!.Page;
        Assert.Equal(
            "{}",
            ((JsonElement)(await page.EvaluateInPageAsync("() => document.body.dataset", null))!).GetRawText()
        );
        var nodes = await Assert.ThrowsAnyAsync<E2EException>(() =>
            page.EvaluateInPageAsync("() => document.querySelectorAll('title')", null)
        );
        Assert.Equal("INVALID_ARGUMENT", nodes.Code);
        Assert.Contains("screen.evaluate: the result is a NodeList", nodes.Message, StringComparison.Ordinal);
        var map = await Assert.ThrowsAnyAsync<E2EException>(() => app.EvaluateAsync("() => new Map([['a', 1]])", null));
        Assert.Equal("INVALID_ARGUMENT", map.Code);
        Assert.Contains(
            "app.evaluate: the result is a Map, which is not plain JSON",
            map.Message,
            StringComparison.Ordinal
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
        // Upstream's `{ id: 1, extra: undefined }`: C# has no undefined, so a test passes `Expect.Undefined`.
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await RefusedAsync(app, new Dictionary<string, object?> { ["id"] = 1, ["extra"] = Expect.Undefined })).Code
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
        Assert.Equal("app.evaluate: Error: mine", thrown.Message);
        var lines = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.EvaluateAsync(
                "() => { throw new Error('config invalid:\\n - port is missing\\n - host is missing'); }",
                null
            )
        );
        Assert.Contains(
            "app.evaluate: Error: config invalid:\n - port is missing\n - host is missing",
            lines.Message,
            StringComparison.Ordinal
        );
        var plain = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.EvaluateAsync("() => Promise.reject({ code: 'E_LOCKED', message: 'the file is locked' })", null)
        );
        Assert.Contains("app.evaluate: the file is locked", plain.Message, StringComparison.Ordinal);
        var converting = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.EvaluateAsync("() => ({ toJSON() { throw new Error('config invalid:\\n - port is missing'); } })", null)
        );
        Assert.Contains(
            "app.evaluate: Error: config invalid:\n - port is missing",
            converting.Message,
            StringComparison.Ordinal
        );
    }

    private static async Task<E2EException> RefusedAsync(AppProcess app, object? argument) =>
        await Assert.ThrowsAnyAsync<E2EException>(() => app.EvaluateAsync("() => 1", argument));
}
