// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.EngineDevice;

/// <summary>.NET-only helpers shared by the tests of <c>engine-device.test.ts</c>.</summary>
internal static class EngineDeviceHelpers
{
    public const string Udid = "5A1C0DE5-0000-4000-8000-000000000001";

    /// <summary>Compares the fake driver's described calls, with JSON's object-property order ignored.</summary>
    public static void AssertSent(FakeDriver fake, int from, string expectedJson)
    {
        ArgumentNullException.ThrowIfNull(fake);
        var actual = fake.SentJson(from);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(actual), JsonNode.Parse(expectedJson)),
            $"expected {expectedJson}, got {actual}"
        );
    }

    public static Node Submit() =>
        new("button")
        {
            Depth = 1,
            Label = "Submit",
            Rect = new Rect(0, 600, 390, 44),
        };

    public static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5_000)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                throw new TimeoutException("the condition did not hold in time");
            }

            await Task.Delay(5).ConfigureAwait(false);
        }
    }

    /// <summary>Drives a manual test clock while a task waits for its timers, without firing a distant deadline at once.</summary>
    public static async Task<T> DrivenAsync<T>(Task<T> task, TestClock clock, int stepMs = 5)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(clock);
        while (!task.IsCompleted)
        {
            clock.Advance(stepMs);
            await Task.Delay(1).ConfigureAwait(false);
        }

        return await task.ConfigureAwait(false);
    }

    public static async Task DrivenAsync(Task task, TestClock clock, int stepMs = 5)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(clock);
        while (!task.IsCompleted)
        {
            clock.Advance(stepMs);
            await Task.Delay(1).ConfigureAwait(false);
        }

        await task.ConfigureAwait(false);
    }
}
