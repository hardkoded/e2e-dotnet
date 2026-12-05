// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.KeyboardSecrets;

/// <summary>
/// .NET-only: upstream has no <c>it</c> for the <c>plainText</c> refusal of a secret in <c>electron.ts</c>. The port's keyboard takes
/// typed strings, so the refusal lives in the <see cref="Secret"/> overloads.
/// </summary>
public sealed class ElectronKeyboardSecretTests
{
    private static readonly Secret s_secret = Secret.Create("password", "hunter2-secret-value");

    private static async Task AssertDeniedAsync(Func<ElectronKeyboard, Task> call, string method)
    {
        var keyboard = new ElectronKeyboard(null!);
        var error = await Assert.ThrowsAsync<ConfigurationException>(() => call(keyboard));
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains($"electron.keyboard.{method} cannot take a secret", error.Message);
        Assert.DoesNotContain("hunter2-secret-value", error.Message);
    }

    [Fact]
    public Task Refuses_a_secret_in_press() => AssertDeniedAsync(k => k.PressAsync(s_secret), "press");

    [Fact]
    public Task Refuses_a_secret_in_down() => AssertDeniedAsync(k => k.DownAsync(s_secret), "down");

    [Fact]
    public Task Refuses_a_secret_in_up() => AssertDeniedAsync(k => k.UpAsync(s_secret), "up");

    [Fact]
    public Task Refuses_a_secret_in_type() => AssertDeniedAsync(k => k.TypeAsync(s_secret), "type");

    [Fact]
    public Task Refuses_a_secret_in_insertText() => AssertDeniedAsync(k => k.InsertTextAsync(s_secret), "insertText");
}
