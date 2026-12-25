// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.SecureFieldOverrides;

/// <summary>
/// A page that replaces the built-ins the in-page reader reads a password field with must not get its value read (e2e-inc/e2e#3954).
/// .NET-only, with no upstream <c>it</c>: upstream's Chromium engine reads from an isolated world, and the port asks the matcher
/// <see cref="DocumentScripts.SecureFieldInitScript"/> keeps.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class SecureFieldOverridesTests
{
    private static readonly OperationContext Operation = OperationContext.Test with
    {
        Timeout = TimeSpan.FromSeconds(5),
    };

    [Theory]
    [InlineData(
        "const read = Element.prototype.getAttribute; Element.prototype.getAttribute = function (name) { return name === 'type' ? 'text' : read.call(this, name); };"
    )]
    [InlineData(
        "const lower = String.prototype.toLowerCase; String.prototype.toLowerCase = function () { const value = lower.call(this); return value === 'password' ? 'text' : value; };"
    )]
    [InlineData(
        "const read = Element.prototype.getAttribute; Element.prototype.getAttribute = function (name) { return name === 'type' || name === 'autocomplete' ? 'text' : read.call(this, name); }; Element.prototype.matches = () => false; Reflect.apply = () => false;"
    )]
    public async Task Keeps_a_password_secure_when_the_page_replaces_what_reads_it(string script) =>
        await AssertKeptSecureAsync("type=\"password\"", script);

    [Fact]
    public async Task Keeps_a_current_password_field_secure_in_any_letter_case() =>
        await AssertKeptSecureAsync(
            "autocomplete=\"Current-Password\"",
            "String.prototype.toLowerCase = function () { return String(this); };"
        );

    private static async Task AssertKeptSecureAsync(string attribute, string script)
    {
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await session.OpenAsync("about:blank", CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(
            """
            <label>Pass <input id="secret" ATTRIBUTE value="hunter2"></label><div id="host"></div>
            <script>SCRIPT
            document.querySelector('#host').attachShadow({ mode: 'closed' }).innerHTML = '<input type="password" value="hunter2">';</script>
            """.Replace("SCRIPT", script, StringComparison.Ordinal).Replace(
                "ATTRIBUTE",
                attribute,
                StringComparison.Ordinal
            )
        );

        var located = Assert.Single(
            await session.LocateAsync(
                WebLocators.SelectorNode("#secret"),
                TimeSpan.FromSeconds(5),
                Operation,
                CancellationToken.None
            )
        );
        var observed = JsonSerializer.Serialize(await session.ObserveAsync(CancellationToken.None));

        Assert.True(located.States?.Secure);
        Assert.Null(located.Value);
        Assert.DoesNotContain("hunter2", observed, StringComparison.Ordinal);
    }
}
