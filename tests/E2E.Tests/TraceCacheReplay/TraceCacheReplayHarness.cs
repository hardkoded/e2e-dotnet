// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TraceCacheReplay;

/// <summary>
/// .NET-only: the port has no runner, so the two-targets describes of upstream's <c>trace-cache-replay.test.ts</c> run one
/// test body per session over a shared cache directory. Each body is the billing flow's one act step, in the session
/// <see cref="E2ESession.StartAsync(E2ESessionOptions, CancellationToken)"/> opens.
/// </summary>
internal static class TraceCacheReplayHarness
{
    /// <summary>Runs the upgrade step once on the named target and returns the act's result and the model calls it made.</summary>
    public static async Task<(ActResult Result, int ModelCalls)> RunTargetAsync(string directory, string? target)
    {
        var calls = 0;
        var model = new ScriptedModel(request =>
        {
            var text = string.Join('\n', request.Messages.Select(message => message.Content));
            if (text.Contains("Decide whether the instruction is true", StringComparison.Ordinal))
            {
                return text.Contains("Prorated", StringComparison.Ordinal)
                    ? ModelResponses.Done("passed", "The invoice is prorated.")
                    : ModelResponses.Done("failed", "No prorated amount.", "ASSERTION_FAILED");
            }

            calls++;
            return text.Contains("Tapped", StringComparison.Ordinal)
                ? ModelResponses.Call(
                    E2E.VerdictTool.Name,
                    new
                    {
                        status = "passed",
                        summary = "Upgraded to Pro.",
                        verify = new object[]
                        {
                            new
                            {
                                role = "status",
                                name = "Pro",
                                check = "visible",
                            },
                        },
                    }
                )
                : ModelResponses.Tap("button", "Upgrade to Pro");
        });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(BillingWorld.Create("Upgrade to Pro")),
                Model = model,
                BaseUrl = "https://billing.test",
                Cache = new FileStepCache(directory),
                CacheEnabled = true,
                CacheMode = CacheMode.ReadWrite,
                TestTitle = "billing > upgrades",
                TargetName = target,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                ReplayTimeout = TimeSpan.FromMilliseconds(300),
            }
        );
        await session.Screen.NavigateAsync("/settings/billing");
        var result = await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
        await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
        session.Complete();
        return (result, calls);
    }
}
