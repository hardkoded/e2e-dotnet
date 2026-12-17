// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using WebBenchmark.E2ETests.Fixtures;

namespace WebBenchmark.E2ETests.CardFields;

/// <summary>Ported from <c>describe('card fields')</c> in upstream's <c>apps/web-benchmark/tests/card-fields.e2e.ts</c>.</summary>
public sealed class CardFieldsTests : BenchmarkTest
{
    private const string NumberFrame = "iframe[title=\"Secure card number input\"]";
    private const string ExpiryFrame = "iframe[title=\"Secure expiration date input\"]";
    private const string CvcFrame = "iframe[title=\"Secure CVC input\"]";

    [SetUp]
    public async Task OpenCardFields() => await Screen.NavigateAsync("/e/card-fields");

    [Test]
    public async Task Each_field_reformats_focus_moves_to_the_next_frame_and_Pay_enables()
    {
        var number = WebContext.FrameLocator(NumberFrame).GetByLabel("Card number");
        var expiry = WebContext.FrameLocator(ExpiryFrame).GetByLabel("Expiration (MM / YY)");
        var cvc = WebContext.FrameLocator(CvcFrame).GetByLabel("Security code");
        var pay = Screen.GetByRole("button", "Pay $96.00");

        await Expect
            .That(Screen.GetByTestId("simulation-notice"))
            .ToHaveTextAsync("Simulated checkout. Use test card details only.");
        await Expect.That(pay).ToBeDisabledAsync();
        await number.FillAsync("4242424242424242");
        await Expect.That(number).ToHaveValueAsync("4242 4242 4242 4242");
        await Expect.That(expiry).ToBeFocusedAsync();

        await expiry.FillAsync("1234");
        await Expect.That(expiry).ToHaveValueAsync("12 / 34");
        await Expect.That(cvc).ToBeFocusedAsync();

        await cvc.FillAsync("123");
        await Expect.That(pay).ToBeEnabledAsync();
        await pay.TapAsync();
        await Expect
            .That(Screen.GetByTestId("success-message"))
            .ToHaveTextAsync("Payment authorized for card ending 4242");
        await Expect
            .That(Screen.GetByTestId("card-checkout"))
            .ToHaveAttributeAsync("data-charged", "number:expected expiry:expected cvc:expected");
    }

    [Test]
    public async Task Another_valid_card_with_the_same_last_four_is_distinguished_without_exposing_full_values()
    {
        await FillCardAsync("4143424242424242", "1234", "123");
        await Screen.GetByRole("button", "Pay $96.00").TapAsync();
        await Expect
            .That(Screen.GetByTestId("success-message"))
            .ToHaveTextAsync("Payment authorized for card ending 4242");
        await Expect
            .That(Screen.GetByTestId("card-checkout"))
            .ToHaveAttributeAsync("data-charged", "number:other expiry:expected cvc:expected");
    }

    [Test]
    public async Task A_wrong_expiry_or_security_code_is_reported_independently()
    {
        await FillCardAsync("4242424242424242", "1135", "123");
        await Screen.GetByRole("button", "Pay $96.00").TapAsync();
        await Expect
            .That(Screen.GetByTestId("success-message"))
            .ToHaveTextAsync("Payment authorized for card ending 4242");
        await Expect
            .That(Screen.GetByTestId("card-checkout"))
            .ToHaveAttributeAsync("data-charged", "number:expected expiry:other cvc:expected");

        await Screen.NavigateAsync("/e/card-fields");
        await FillCardAsync("4242424242424242", "1234", "999");
        await Screen.GetByRole("button", "Pay $96.00").TapAsync();
        await Expect
            .That(Screen.GetByTestId("success-message"))
            .ToHaveTextAsync("Payment authorized for card ending 4242");
        await Expect
            .That(Screen.GetByTestId("card-checkout"))
            .ToHaveAttributeAsync("data-charged", "number:expected expiry:expected cvc:other");
    }

    [Test]
    public async Task Frame_messages_omit_full_card_values_and_keep_parent_state_minimized()
    {
        await WebContext.EvaluateAsync<bool>(
            """
            () => {
              const messages = [];
              window.cardFieldMessages = messages;
              window.addEventListener('message', (event) => {
                if (event.data && typeof event.data === 'object' && event.data.type === 'card-field') {
                  messages.push(event.data);
                }
              });
              return true;
            }
            """
        );

        await FillCardAsync("4143424242424242", "1135", "999");
        await Screen.GetByRole("button", "Pay $96.00").TapAsync();
        await Expect
            .That(Screen.GetByTestId("card-checkout"))
            .ToHaveAttributeAsync("data-charged", "number:other expiry:other cvc:other");

        var serialized = await WebContext.EvaluateAsync<string>("() => JSON.stringify(window.cardFieldMessages)") ?? "";
        var captured = JsonSerializer.Deserialize<JsonElement[]>(serialized)!;
        Assert.That(captured.Length >= 3, Is.True);
        foreach (var message in captured)
        {
            var keys = message
                .EnumerateObject()
                .Select(property => property.Name)
                .Order(StringComparer.Ordinal)
                .ToArray();
            if (message.GetProperty("field").GetString() == "number")
            {
                Assert.That(keys, Is.EqualTo(new[] { "field", "last4", "matched", "type", "valid" }));
            }
            else
            {
                Assert.That(keys, Is.EqualTo(new[] { "field", "matched", "type", "valid" }));
            }
        }

        Assert.That(serialized.Contains("4143424242424242"), Is.False);
        Assert.That(serialized.Contains("1135"), Is.False);
        Assert.That(serialized.Contains("999"), Is.False);
    }

    [Test]
    public async Task No_field_exists_until_the_page_listens_for_their_reports()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var number = WebContext.FrameLocator(NumberFrame).GetByLabel("Card number");
        var expiry = WebContext.FrameLocator(ExpiryFrame).GetByLabel("Expiration (MM / YY)");
        var cvc = WebContext.FrameLocator(CvcFrame).GetByLabel("Security code");
        var navigation = Task.CompletedTask;
        try
        {
            // The page's scripts are held back, so the server's HTML is all there is.
            await WebContext.RouteAsync("**/_framework/blazor.web.js", async route =>
            {
                await held.Task;
                await route.ContinueAsync();
            });
            // The navigation cannot finish while the script is held (a Blazor page's load waits for it), so it runs on and is awaited after the release.
            navigation = WebContext.GotoAsync("/e/card-fields");
            // Three frames, none with a document yet, so there is no field to type into.
            await Expect.That(WebContext.Locator("iframe[title^=\"Secure\"]")).ToHaveCountAsync(3);
            await Expect.That(WebContext.Locator("iframe[srcdoc]")).ToHaveCountAsync(0);
            foreach (var field in new[] { number, expiry, cvc })
            {
                await Expect.That(field).ToHaveCountAsync(0);
            }
        }
        finally
        {
            held.TrySetResult();
        }

        await navigation;

        // Each fill lands as soon as its field exists, and the page hears all three.
        await number.FillAsync("4242424242424242");
        await expiry.FillAsync("1234");
        await cvc.FillAsync("123");
        await Expect.That(Screen.GetByRole("button", "Pay $96.00")).ToBeEnabledAsync();
    }

    [Test]
    public async Task A_number_that_fails_the_checksum_keeps_Pay_disabled()
    {
        var frame = WebContext.FrameLocator(NumberFrame);
        await frame.GetByLabel("Card number").FillAsync("4242424242424241");
        await Expect.That(frame.GetByRole("alert")).ToHaveTextAsync("Your card number is invalid.");
        await WebContext.FrameLocator(ExpiryFrame).GetByLabel("Expiration (MM / YY)").FillAsync("1234");
        await WebContext.FrameLocator(CvcFrame).GetByLabel("Security code").FillAsync("123");
        await Expect.That(Screen.GetByRole("button", "Pay $96.00")).ToBeDisabledAsync();
    }

    [Test]
    public async Task An_expired_date_is_refused_in_its_frame()
    {
        var frame = WebContext.FrameLocator(ExpiryFrame);
        await frame.GetByLabel("Expiration (MM / YY)").FillAsync("0125");
        await Expect.That(frame.GetByRole("alert")).ToHaveTextAsync("Your card's expiration date is in the past.");
    }

    [Test]
    public async Task A_card_is_still_valid_in_its_expiry_month()
    {
        var now = DateTime.Now;
        var month = $"{now.Month:00}{now.Year % 100:00}";
        var frame = WebContext.FrameLocator(ExpiryFrame);
        await frame.GetByLabel("Expiration (MM / YY)").FillAsync(month);
        await Expect.That(frame.GetByLabel("Expiration (MM / YY)")).ToHaveAttributeAsync("aria-invalid", "false");
        await Expect.That(frame.GetByRole("alert")).ToHaveTextAsync("");
    }

    [Test]
    public async Task The_page_cannot_read_inside_the_sandboxed_frames()
    {
        // The Blazor page renders its frames once the circuit connects, after the page opens, so wait for the three of them.
        await Expect.That(WebContext.Locator("iframe")).ToHaveCountAsync(3);
        var readable = await WebContext.EvaluateAsync<bool[]>(
            """
            () => [...document.querySelectorAll('iframe')].map((frame) => {
              try {
                return frame.contentDocument !== null;
              } catch {
                return false;
              }
            })
            """
        );
        Assert.That(readable, Is.EqualTo(new[] { false, false, false }));
    }

    /// <summary>Fills the three frames in order, as the upstream tests do inline.</summary>
    private async Task FillCardAsync(string number, string expiry, string cvc)
    {
        await WebContext.FrameLocator(NumberFrame).GetByLabel("Card number").FillAsync(number);
        await WebContext.FrameLocator(ExpiryFrame).GetByLabel("Expiration (MM / YY)").FillAsync(expiry);
        await WebContext.FrameLocator(CvcFrame).GetByLabel("Security code").FillAsync(cvc);
    }
}
