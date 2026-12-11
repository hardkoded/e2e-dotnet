// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.DesktopDriver;

/// <summary>Ported from <c>describe('driverCall')</c> in upstream's <c>packages/electron/tests/unit/desktop-driver.test.ts</c>.</summary>
public sealed class DriverCallTests
{
    private static OperationContext Operation(CancellationToken signal = default, int timeoutMs = 5_000) =>
        OperationContext.Test with
        {
            Signal = signal,
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
        };

    private static global::E2E.Electron.Budget Budget(string label = "press", CancellationToken signal = default) =>
        new(Operation(signal), label);

    private static Func<global::E2E.Electron.DriverCallOptions, Task<Envelope<T>>> Failed<T>(
        string code,
        string delivery
    ) =>
        _ =>
            Task.FromResult(
                Envelope<T>.Failure(new DriverError(code, "no", new global::E2E.Desktop.Disposition(delivery)))
            );

    private static async Task<string?> CodeOf(Task work)
    {
        try
        {
            await work;
            return null;
        }
        catch (EngineException error)
        {
            return error.Code;
        }
    }

    private static async Task<string?> TimedOutAfter(
        global::E2E.Electron.Budget budget,
        Func<global::E2E.Electron.DriverCallOptions, Task<Envelope<Nothing>>> answer
    )
    {
        var driver = new FakeDesktopDriver();
        return await CodeOf(
            budget.RunAsync(async () =>
            {
                try
                {
                    await global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(driver, budget, true, answer);
                }
                catch (EngineException refused)
                {
                    // Upstream's `.catch(() => undefined)`: the refusal is the driver's answer, then this throws.
                    _ = refused.Code;
                }

                throw new EngineException(EngineErrorCodes.OperationTimeout, "later read timed out", retryable: false);
            })
        );
    }

    [Fact]
    public async Task Answers_the_data_giving_an_input_an_id_and_the_budget_that_is_left()
    {
        var driver = new FakeDesktopDriver();
        global::E2E.Electron.DriverCallOptions? seen = null;
        var data = await global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(driver, Budget(), true, call =>
        {
            seen = call;
            return Task.FromResult(Envelope<string>.Success("done"));
        });
        Assert.Equal("done", data);
        Assert.Equal<uint?>(1, seen!.InputId);
        Assert.True(seen.TimeoutMs > 4_000, seen.TimeoutMs.ToString());
        global::E2E.Electron.DriverCallOptions? read = null;
        await global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(driver, Budget("menu"), false, call =>
        {
            read = call;
            return Task.FromResult(Envelope<IReadOnlyList<RawMenuItem>>.Success([]));
        });
        Assert.Null(read!.InputId);
    }

    [Fact]
    public async Task Leaves_the_budget_unsent_after_an_input_the_driver_refused_with_nothing_sent()
    {
        Assert.Equal(
            "OPERATION_TIMEOUT",
            await TimedOutAfter(Budget("menu.click"), Failed<Nothing>("ACTION_FAILED", "not_delivered"))
        );
        Assert.Equal(
            "ACTION_MAY_HAVE_COMMITTED",
            await TimedOutAfter(Budget("menu.click"), Failed<Nothing>("ACTION_FAILED", "delivered_unverified"))
        );
    }

    [Fact]
    public async Task Maps_a_failure_by_whether_the_driver_says_the_input_was_sent()
    {
        var driver = new FakeDesktopDriver();
        Assert.Equal(
            "NOT_ACTIONABLE",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    true,
                    Failed<Nothing>("ACTION_FAILED", "not_delivered")
                )
            )
        );
        Assert.Equal(
            "ACTION_MAY_HAVE_COMMITTED",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    true,
                    Failed<Nothing>("ACTION_FAILED", "delivered_unverified")
                )
            )
        );
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    true,
                    Failed<Nothing>("POLICY_DENIED", "not_delivered")
                )
            )
        );
        Assert.Equal(
            "OPERATION_TIMEOUT",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    false,
                    Failed<Nothing>("TIMEOUT", "not_delivered")
                )
            )
        );
        Assert.Equal(
            "ENGINE_FAILURE",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    false,
                    Failed<Nothing>("PERM_DENIED", "not_delivered")
                )
            )
        );
        Assert.Equal(
            "INVALID_STATE",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    false,
                    Failed<Nothing>("APP_NOT_FOUND", "not_delivered")
                )
            )
        );
        Assert.Equal(
            "ENGINE_FAILURE",
            await CodeOf(
                global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                    driver,
                    Budget(),
                    false,
                    Failed<Nothing>("INTERNAL", "not_delivered")
                )
            )
        );
        var hidden = await Assert.ThrowsAsync<EngineException>(() =>
            global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                driver,
                Budget(),
                true,
                Failed<Nothing>("WINDOW_NOT_FOUND", "not_delivered")
            )
        );
        Assert.Equal("NOT_ACTIONABLE", hidden.Code);
        Assert.Contains("not on screen", hidden.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tells_how_an_Electron_test_brings_the_app_forward_when_a_shortcuts_menu_item_is_disabled_in_the_background()
    {
        var details = new Dictionary<string, object?>
        {
            ["cause"] = "menu_item_disabled_in_background",
            ["menuItem"] = new[] { "File", "Close" },
        };
        const string message =
            "the shortcut's menu item \"File › Close\" is disabled while the app is in the background, so the key would do nothing; nothing was sent. Bring the app to the front (open it headed, or with physicalInput) and press again";
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
                new FakeDesktopDriver(),
                Budget("keyboard.press"),
                true,
                _ =>
                    Task.FromResult(
                        Envelope<Nothing>.Failure(
                            new DriverError(
                                "ACTION_FAILED",
                                message,
                                new global::E2E.Desktop.Disposition("not_delivered"),
                                details
                            )
                        )
                    )
            )
        );
        Assert.Equal("NOT_ACTIONABLE", refused.Code);
        Assert.Contains(
            "\"File › Close\" is disabled while the app is in the background",
            refused.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("app.focus({ steal: true })", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("headed", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("physicalInput", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancels_an_input_once_the_operation_is_cancelled_so_it_sends_nothing_more()
    {
        var driver = new FakeDesktopDriver();
        using var controller = new CancellationTokenSource();
        var call = global::E2E.Electron.DesktopDriverCalls.DriverCallAsync(
            driver,
            Budget(signal: controller.Token),
            true,
            _ => new TaskCompletionSource<Envelope<Nothing>>().Task
        );
        controller.Cancel();
        // The call never answers, as upstream's pending promise does not; its later failure is nobody's.
        _ = call.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        Assert.Equal([1u], driver.Cancelled);
    }
}
