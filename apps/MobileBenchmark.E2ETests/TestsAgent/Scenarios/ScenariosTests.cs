// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Mobile;

namespace MobileBenchmark.E2ETests.TestsAgent.Scenarios;

/// <summary>
/// Ported from upstream's <c>apps/mobile-benchmark/tests-agent/scenarios.e2e.ts</c> (no <c>describe</c>): <c>agent.act()</c> against every
/// scenario, one step each. The step gets the catalog description as its goal and reads the rest off the screen; the deterministic check
/// on the scenario's success message decides the test. Upstream's <c>live</c> tag is the <c>live</c> category: the act cannot replay whole,
/// so a strict-cache pass leaves it out and a second pass runs it with the model.
/// </summary>
public sealed class ScenariosTests : TestsAgentTest
{
    [Test, Category("Login Form")]
    public Task Act_completes_Login_Form() =>
        CompleteAsync(
            "Login Form",
            "log in with the given username and password",
            "Logged in successfully",
            parameters: LoginParameters
        );

    // Item 137 is the fifth page; that is a few dozen scrolls, more than the default action budget.
    [Test, Category("Infinite Scroll List")]
    public Task Act_completes_Infinite_Scroll_List() =>
        CompleteAsync(
            "Infinite Scroll List",
            "scroll the paginated list until Item 137 appears, then tap it",
            "Found item 137",
            maxSteps: 60
        );

    [Test, Category("Modal Flow")]
    public Task Act_completes_Modal_Flow() =>
        CompleteAsync("Modal Flow", "open the modal, continue, and confirm the alert that follows", "Flow completed");

    [Test, Category("Bottom Tabs")]
    public Task Act_completes_Bottom_Tabs() =>
        CompleteAsync("Bottom Tabs", "go to the Actions tab and complete the action there", "Action completed");

    [Test, Category("Text Input Variations")]
    public Task Act_completes_Text_Input_Variations() =>
        CompleteAsync(
            "Text Input Variations",
            "fill the username, the 4-digit PIN, and at least ten characters of notes, then submit",
            "Form submitted"
        );

    [Test, Category("Broken Accessibility"), Category("live")]
    public Task Act_completes_Broken_Accessibility() =>
        CompleteAsync(
            "Broken Accessibility",
            "complete the flow the screen describes until it says Access granted",
            "Access granted",
            pixels: true
        );

    [Test, Category("Vision Only")]
    public Task Act_completes_Vision_Only() =>
        CompleteAsync(
            "Vision Only",
            "complete the flow the screen describes until it says Sequence complete",
            "Sequence complete",
            pixels: true
        );

    // The card is a plain View the tree does not list, so the swipe goes between two points of a screenshot (swipe_at), recorded inside the node under each and replayed with the long press and the double tap.
    [Test, Category("Gestures")]
    public Task Act_completes_Gestures() =>
        CompleteAsync(
            "Gestures",
            "long-press the first target, swipe the card left, then double-tap the last target",
            "All gestures completed"
        );

    // "Scroll up" names the grammar verb that pulls the list down; told to pull, the model reached for a free-form swipe.
    [Test, Category("Async States")]
    public Task Act_completes_Async_States() =>
        CompleteAsync(
            "Async States",
            "wait for the screen to load, scroll up on the reward area to refresh it, then claim the reward",
            "Reward claimed"
        );

    [Test, Category("Debounced Search")]
    public Task Act_completes_Debounced_Search() =>
        CompleteAsync(
            "Debounced Search",
            "search for Benchmark Target and select exactly that result once it loads",
            "Selected Benchmark Target"
        );

    // Android only: scroll_to by text pages the list as one action and the step replays. On iOS every page waits out a fling of a few seconds, the row is over forty pages down, and the step runs past its timeout.
    [Test, Category("Huge Virtualized List")]
    public Task Act_completes_Huge_Virtualized_List() =>
        CompleteAsync(
            "Huge Virtualized List",
            "scroll to Row 0512 and tap it; the list has 600 rows and off-screen rows are not in the tree",
            "Found Row 0512",
            maxSteps: 80,
            platform: MobilePlatform.Android
        );

    // The values are spelled out so the recording replays: a value the model composes after a screenshot is a gap in the trace, while one the goal names is the step's literal input. The password is not the declared credential's, which the model would see redacted.
    [Test, Category("Flattened Registration Form")]
    public Task Act_completes_Flattened_Registration_Form() =>
        CompleteAsync(
            "Flattened Registration Form",
            "fill the registration form with first name Ada, last name Lovelace, email ada@example.com, and password Lovelace1815, then sign up until it says Account created",
            "Account created",
            pixels: true
        );

    // The account is read off the screenshot, so the typed values are a gap in the recording by design and the model runs that part live: a secret can only be typed into a listed field, and this screen lists none.
    [Test, Category("Flattened Login"), Category("live")]
    public Task Act_completes_Flattened_Login() =>
        CompleteAsync(
            "Flattened Login",
            "log in with the email and password the screen shows as a hint",
            "Logged in successfully",
            pixels: true
        );

    [Test, Category("Sticky Chrome Target")]
    public Task Act_completes_Sticky_Chrome_Target() =>
        CompleteAsync(
            "Sticky Chrome Target",
            "scroll down to the Accept terms button under the sticky footer, accept the terms, then tap Continue in the footer",
            "Terms accepted"
        );

    [Test, Category("WebView Accessibility"), Category("live")]
    public Task Act_completes_WebView_Accessibility() =>
        CompleteAsync(
            "WebView Accessibility",
            "read the coupon code inside the web view, enter it in the web form, accept the terms, and apply it",
            "Coupon applied"
        );

    [Test, Category("Permission Prompt")]
    public Task Act_completes_Permission_Prompt() =>
        CompleteAsync(
            "Permission Prompt",
            "request microphone access and allow it in the system dialog",
            "Microphone enabled",
            prepare: ResetMicrophonePermissionAsync
        );

    // The receipt is seeded with `xcrun simctl addmedia`; the emulator's seeding (adb push and a media scan) is not written yet.
    [Test, Category("Photo Picker")]
    public Task Act_completes_Photo_Picker() =>
        CompleteAsync(
            "Photo Picker",
            "choose a photo and pick the most recent one from the library so it is attached as the receipt",
            new Regex("^Receipt attached"),
            platform: MobilePlatform.Ios,
            prepare: () =>
            {
                Simulators.SeedReceiptPhoto();
                return Task.CompletedTask;
            }
        );

    [Test, Category("Product Catalog")]
    public Task Act_completes_Product_Catalog() =>
        CompleteAsync(
            "Product Catalog",
            "open Trail Mix 500 g (not a look-alike), set the quantity to 2, add it to the cart, then open the cart",
            "Order ready: 2 × Trail Mix 500 g"
        );

    [Test, Category("Error Recovery")]
    public Task Act_completes_Error_Recovery() =>
        CompleteAsync("Error Recovery", "retry the failed load, then delete the draft and confirm", "Draft deleted");

    [Test, Category("Choice Controls")]
    public Task Act_completes_Choice_Controls() =>
        CompleteAsync(
            "Choice Controls",
            "order a Medium pizza with exactly Cheese and Olives, enable rush delivery, dismiss the keyboard, and place the order",
            "Order placed: Medium with Cheese, Olives (rush)"
        );

    // On Android the sheet is Stripe's Compose UI: the agent fills the card, expiry, and CVC, but the postal-code field takes no input from agent-device 0.21.13's fill and Pay stays disabled, on every run. Expiry and CVC are named so the recording replays: "any CVC" had the model type the 123 the screen shows, a value read off the screen and so a gap in the trace.
    [Test, Category("Stripe PaymentSheet")]
    public Task Act_completes_Stripe_PaymentSheet() =>
        CompleteAsync(
            "Stripe PaymentSheet",
            "open the checkout and pay with the Stripe test card 4242 4242 4242 4242, expiry 12/34, CVC 123",
            "Stripe test payment completed",
            maxSteps: 40,
            platform: MobilePlatform.Ios
        );

    // Android only: on iOS the fields the open keyboard covers stay covered after the keyboard is dismissed (agent-device cannot dismiss the iOS keyboard, and a tap while it is up only closes it), so the wizard stays on its step in two runs out of three, on a Mac and on CI alike. Android passed three live runs in a row.
    [Test, Category("Sequential Onboarding")]
    public Task Act_completes_Sequential_Onboarding() =>
        CompleteAsync(
            "Sequential Onboarding",
            "complete the signup wizard with the email, name, and phone the screen asks for, dismissing the keyboard before each Continue",
            "Onboarding complete",
            platform: MobilePlatform.Android
        );

    [Test, Category("Apple Pay")]
    public Task Act_completes_Apple_Pay() =>
        CompleteAsync(
            "Apple Pay",
            "start the Apple Pay payment and authorize it in the sheet that appears; the sheet is not in the tree, use the screenshot",
            "Payment complete: $8.99",
            platform: MobilePlatform.Ios
        );

    // On the CI simulator the Apple Pay sheet completes without its billing-address step (a fresh simulator has no Wallet state), so the scenario's own check cannot hold there; a Mac at a desk passes.
    [Test, Category("Apple Pay Billing Address")]
    public Task Act_completes_Apple_Pay_Billing_Address() =>
        CompleteAsync(
            "Apple Pay Billing Address",
            "start the Apple Pay payment, fill the billing address the sheet asks for, and pay; the sheet is not in the tree, use the screenshot",
            "Payment complete: $8.99",
            maxSteps: 40,
            platform: MobilePlatform.Ios,
            gap: Environment.GetEnvironmentVariable("CI") == "true"
                ? "the CI simulator's Apple Pay sheet skips the billing-address step, so the scenario cannot be completed there"
                : null
        );

    /// <summary>
    /// A reused simulator keeps an earlier grant, and the recorded Allow tap then has no button. CI's Android emulator starts without the grant.
    /// </summary>
    private async Task ResetMicrophonePermissionAsync()
    {
        if (Platform == MobilePlatform.Ios)
        {
            await MobileContext.SetPermissionAsync(DevicePermission.Microphone, PermissionState.Reset);
        }
    }

    // The hint on screen shows the declared credential, which reaches the model redacted, so the account comes in as params instead.
    private static IReadOnlyDictionary<string, object?> LoginParameters()
    {
        var account = Credentials.User("benchmark");
        return new Dictionary<string, object?> { ["username"] = account.Username, ["password"] = account.Password };
    }

    /// <summary>
    /// Upstream's <c>complete</c>: opens the scenario, has the agent complete it, and checks the success message. A scenario with a
    /// <paramref name="gap"/> is skipped with the reason, and one whose fixture is for another <paramref name="platform"/> is not run there.
    /// </summary>
    private async Task CompleteAsync(
        string name,
        string goal,
        TextMatch success,
        int? maxSteps = null,
        MobilePlatform? platform = null,
        bool pixels = false,
        Func<Task>? prepare = null,
        Func<IReadOnlyDictionary<string, object?>>? parameters = null,
        string? gap = null
    )
    {
        if (gap is not null)
        {
            Assert.Ignore(gap);
        }

        if (platform is not null)
        {
            Assume.That(Platform, Is.EqualTo(platform), $"{name} runs on {platform} only.");
        }

        if (Platform == MobilePlatform.Ios)
        {
            Simulators.SetSimulatorLocale();
        }

        if (prepare is not null)
        {
            await prepare();
        }

        await OpenScenarioAsync(name);
        var instruction = pixels
            ? $"Complete this scenario as the screen instructs: {goal}. The screen lists nothing useful; take a screenshot and work from it."
            : $"Complete this scenario as the screen instructs: {goal}";
        await Agent.ActAsync(instruction, new ActOptions { MaxSteps = maxSteps, Params = parameters?.Invoke() });
        if (pixels)
        {
            // The tree is merged or hidden on purpose, so the message is judged from pixels.
            await Agent.AssertAsync(
                $"the screen shows the text \"{success}\"",
                new AssertOptions { Vision = VisionMode.Only }
            );
            return;
        }

        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync(success);
    }
}
