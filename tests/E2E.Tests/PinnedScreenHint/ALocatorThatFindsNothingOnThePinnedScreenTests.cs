// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.PinnedScreenHint;

/// <summary>
/// Upstream's <c>describe('a locator that finds nothing on the pinned screen')</c> of <c>pinned-screen-hint.test.ts</c> (tester-army/e2e#2689): the hint on a
/// locator or an assertion that found nothing on the pinned <c>screen</c> while another screen is the active one.
/// </summary>
public sealed class ALocatorThatFindsNothingOnThePinnedScreenTests
{
    private static readonly SemanticNode Submit = new(
        new NodeRef("node-1", ""),
        Role: "button",
        Name: "Submit",
        States: new SemanticNodeStates(Hidden: false)
    );

    private const string Hint =
        "screen stays on the first screen, and \"Receipt\" is active: take it with context.waitForScreen() or context.screens({ title: 'Receipt' })";

    /// <summary>One Submit button matches every locator but the Download button's, which is on no screen.</summary>
    private static readonly Func<LocatorExpression, IReadOnlyList<SemanticNode>> Locate = expression =>
        expression.Describe().Contains("Download", StringComparison.Ordinal) ? [] : [Submit];

    /// <summary>An attempt whose app opened a second screen titled <paramref name="title"/>, active when <paramref name="activate"/> says so.</summary>
    private static async Task<(FakeScreensEngine Fake, E2ESession Session)> WithSecondScreen(
        string title,
        bool activate,
        FakeEngineBehavior? behavior = null
    )
    {
        var fake = new FakeScreensEngine(
            (behavior ?? new FakeEngineBehavior { Screens = true }) with
            {
                Locate = Locate,
            }
        );
        var session = await ScreenPinningSession.StartAsync(fake.Handle);
        if (fake.Windows is not null)
        {
            fake.Windows.Add(title);
            if (activate)
            {
                await (await session.Windows().ScreensAsync())[1].ActivateAsync();
            }
        }

        fake.Forget();
        return (fake, session);
    }

    private static int Listings(FakeScreensEngine fake) => fake.OperationsOf("screens.list").Count;

    private static async Task<string> MessageOf(Func<Task> work)
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(work);
        return error.Message;
    }

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

    [Fact]
    public async Task Names_the_active_screen_and_how_to_take_it_after_one_listing()
    {
        var (fake, session) = await WithSecondScreen("Receipt", true);
        await using var _ = session;

        var message = await MessageOf(() =>
            session.Screen.GetByRole("button", "Download").TapAsync(new ActionOptions { Timeout = Short })
        );

        Assert.Contains("matched 0 nodes", message, StringComparison.Ordinal);
        Assert.EndsWith(Hint, message, StringComparison.Ordinal);
        Assert.Equal(1, Listings(fake));
    }

    [Fact]
    public async Task Says_the_same_for_an_assertion_and_for_waitFor()
    {
        var (_, session) = await WithSecondScreen("Receipt", true);
        await using var _ = session;
        var missing = session.Screen.GetByRole("button", "Download");

        var asserted = await MessageOf(() => Expect.That(missing).ToBeVisibleAsync(timeout: Short));
        // The port words a miss "absent", where upstream's observed line says "no node".
        Assert.Equal(["observed: absent (match count 0)", Hint], asserted.Split('\n')[^2..]);
        var waited = await MessageOf(() => missing.WaitForAsync(new LocatorWaitForOptions { Timeout = Short }));
        Assert.EndsWith($"; {Hint}", waited, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_a_title_with_a_quote_in_it_as_a_string_a_test_file_takes_and_leaves_out_one_that_is_blank()
    {
        var (_, quoted) = await WithSecondScreen("Ada's receipt", true);
        await using var quotedSession = quoted;
        Assert.Contains(
            "and \"Ada's receipt\" is active: take it with context.waitForScreen() or context.screens({ title: \"Ada's receipt\" })",
            await MessageOf(() =>
                quotedSession.Screen.GetByRole("button", "Download").TapAsync(new ActionOptions { Timeout = Short })
            ),
            StringComparison.Ordinal
        );

        var (_, blank) = await WithSecondScreen("", true);
        await using var blankSession = blank;
        Assert.EndsWith(
            "screen stays on the first screen, and another is active: take it with context.waitForScreen() or context.screens()",
            await MessageOf(() =>
                blankSession.Screen.GetByRole("button", "Download").TapAsync(new ActionOptions { Timeout = Short })
            ),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Says_nothing_while_the_first_screen_is_the_active_one()
    {
        var (_, session) = await WithSecondScreen("Receipt", false);
        await using var _ = session;
        var missing = session.Screen.GetByRole("button", "Download");

        Assert.DoesNotContain(
            "screen stays",
            await MessageOf(() => missing.TapAsync(new ActionOptions { Timeout = Short })),
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "screen stays",
            await MessageOf(() => Expect.That(missing).ToBeVisibleAsync(timeout: Short)),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Says_nothing_on_a_screen_the_test_took_on_an_engine_with_no_screens_or_when_the_locator_matched()
    {
        var (fake, session) = await WithSecondScreen("Receipt", true);
        await using var _ = session;
        var receipt = (await session.Windows().ScreensAsync())[1];
        Assert.DoesNotContain(
            "screen stays",
            await MessageOf(() =>
                receipt.GetByRole("button", "Download").TapAsync(new ActionOptions { Timeout = Short })
            ),
            StringComparison.Ordinal
        );

        var (single, singleSession) = await WithSecondScreen("Receipt", false, new FakeEngineBehavior());
        await using var _single = singleSession;
        Assert.DoesNotContain(
            "screen stays",
            await MessageOf(() =>
                singleSession.Screen.GetByRole("button", "Download").TapAsync(new ActionOptions { Timeout = Short })
            ),
            StringComparison.Ordinal
        );
        Assert.Equal(0, Listings(single));

        // A node that is there and fails the assertion is no element looked for on the wrong screen.
        var before = Listings(fake);
        var mismatch = await MessageOf(() =>
            Expect.That(session.Screen.GetByRole("button", "Submit")).ToHaveAccessibleNameAsync("Sent", timeout: Short)
        );
        Assert.Contains("(match count 1)", mismatch, StringComparison.Ordinal);
        Assert.DoesNotContain("screen stays", mismatch, StringComparison.Ordinal);
        Assert.Equal(before, Listings(fake));
    }

    [Fact]
    public async Task Lists_no_screens_for_a_locator_that_finds_its_element()
    {
        var (fake, session) = await WithSecondScreen("Receipt", true);
        await using var _ = session;

        await session.Screen.GetByRole("button", "Submit").TapAsync();
        await Expect.That(session.Screen.GetByRole("button", "Submit")).ToBeVisibleAsync();

        Assert.Equal(0, Listings(fake));
    }

    [Fact]
    public async Task Keeps_the_error_as_it_was_when_the_listing_fails()
    {
        var (fake, session) = await WithSecondScreen("Receipt", true);
        await using var _ = session;
        fake.Windows!.Relist(_ => throw new EngineException("ENGINE_FAILURE", "the window server went away"));

        var message = await MessageOf(() =>
            session.Screen.GetByRole("button", "Download").TapAsync(new ActionOptions { Timeout = Short })
        );

        Assert.Contains("matched 0 nodes", message, StringComparison.Ordinal);
        Assert.DoesNotContain("screen stays", message, StringComparison.Ordinal);
        Assert.DoesNotContain("window server", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ends_cancelled_not_on_the_miss_when_the_attempt_ends_under_the_listing()
    {
        var (fake, session) = await WithSecondScreen("Receipt", true);
        await using var _ = session;
        using var attempt = new CancellationTokenSource();
        fake.Windows!.Relist(open =>
        {
            attempt.Cancel();
            return open;
        });
        var missing = session.Screen.GetByRole("button", "Download");

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            missing.WaitForAsync(new LocatorWaitForOptions { Timeout = Short }, attempt.Token)
        );

        Assert.True(
            error is OperationCanceledException || error is E2EException { Code: "CANCELLED" },
            error.ToString()
        );
    }
}
