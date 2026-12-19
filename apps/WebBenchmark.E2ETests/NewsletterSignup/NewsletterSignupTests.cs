// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebBenchmark.E2ETests.Fixtures;

namespace WebBenchmark.E2ETests.NewsletterSignup;

/// <summary>Ported from upstream's <c>apps/web-benchmark/tests/newsletter-signup.e2e.ts</c>: its one test is outside any <c>describe</c>.</summary>
public sealed class NewsletterSignupTests : BenchmarkTest
{
    [Test]
    public async Task Subscribe_renders_no_feedback_and_logs_a_TypeError_planted_bug()
    {
        await Screen.NavigateAsync("/e/newsletter-signup");
        var email = Screen.GetByPlaceholder("you@example.com");
        await email.FillAsync("maria.novak@example.com");
        var logged = ((WindowScreen)Screen).Logs.Watch();
        await Screen.GetByRole("button", "Subscribe").TapAsync();

        await Expect
            .Poll(async () =>
                string.Join(
                    '\n',
                    (await logged.SnapshotAsync())
                        .Where(entry => entry.Level == AppLogLevel.Error)
                        .Select(entry => entry.Text)
                )
            )
            .ToMatchAsync(
                Does.Contain("Uncaught TypeError: Cannot read properties of undefined (reading 'subscribe')")
            );
        // Read once the handler has run: a negation passes on the first read.
        await Expect.That(Screen.GetByTestId("success-message")).Not.ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("error-message")).Not.ToBeVisibleAsync();
        await Expect.That(email).ToHaveValueAsync("maria.novak@example.com");
    }
}
