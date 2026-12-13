// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.LoginForm;

/// <summary>Upstream's <c>test.describe('login form')</c> of <c>login-form.e2e.ts</c>.</summary>
public sealed class LoginFormTests : BenchmarkTest
{
    // The scenario's hardcoded account, declared once in the base class. Every "valid" value below comes from
    // here; only the invalid ones are literals.
    private UserCredential _account = null!;

    [SetUp]
    public async Task OpenTheLoginForm()
    {
        _account = Credentials.User("benchmark");
        await OpenScenarioAsync("Login Form");
    }

    // With the keyboard open, iOS spends the first tap on dismissing it, and an iPhone keyboard has no dismiss
    // key, so Return on the last field (which blurs a single-line input) dismisses it before every submit.
    [Test]
    [Category("RealModel")]
    public async Task Rejects_a_malformed_email()
    {
        await Screen.GetByTestId("email-input").FillAsync("not-an-email");
        await Screen.GetByTestId("password-input").FillAsync(_account.Password);
        await Screen.GetByTestId("password-input").PressAsync("Enter");
        await Screen.GetByTestId("login-button").TapAsync();
        await Expect.That(Screen.GetByTestId("error-message")).ToHaveTextAsync("Enter a valid email address");
    }

    [Test]
    [Category("RealModel")]
    public async Task Rejects_an_unknown_account()
    {
        await Screen.GetByTestId("email-input").FillAsync("someone@example.com");
        await Screen.GetByTestId("password-input").FillAsync(_account.Password);
        await Screen.GetByTestId("password-input").PressAsync("Enter");
        await Screen.GetByTestId("login-button").TapAsync();
        await Expect.That(Screen.GetByTestId("error-message")).ToHaveTextAsync("Invalid credentials");
    }

    [Test]
    [Category("RealModel")]
    public async Task Signs_in_and_logs_out()
    {
        await Screen.GetByTestId("email-input").FillAsync(_account.Username);
        await Screen.GetByTestId("password-input").FillAsync(_account.Password);
        await Screen.GetByTestId("password-input").PressAsync("Enter");
        await Screen.GetByTestId("login-button").TapAsync();
        // Submitting a secure field makes iOS offer to save the password in a sheet hosted by Safari over the
        // app, a moment after the logged-in screen is up. It is not an alert to the engine, but its buttons are
        // in the tree, and while it is up the app's are not. Android offers nothing, so the wait for the sheet
        // is bounded.
        var notNow = Screen.GetByRole("button", "Not Now");
        var offered = true;
        try
        {
            await notNow.WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(5) });
        }
        catch (TestException)
        {
            offered = false;
        }

        if (offered)
        {
            await notNow.TapAsync();
        }

        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Logged in successfully");

        await Screen.GetByTestId("logout-button").TapAsync();
        await Expect.That(Screen.GetByTestId("login-button")).ToBeVisibleAsync();
    }
}
