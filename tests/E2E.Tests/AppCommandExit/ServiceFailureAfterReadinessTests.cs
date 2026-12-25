// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using static E2E.Tests.AppCommandExit.ServerExits;

namespace E2E.Tests.AppCommandExit;

/// <summary>Upstream's <c>describe('service failure after readiness')</c> in <c>app-command-exit.test.ts</c> (e2e-inc/e2e#3168).</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ServiceFailureAfterReadinessTests
{
    // The targets run one after another here, not side by side.
    [Fact]
    public async Task Partial_Stops_only_the_targets_that_need_a_service_directly_or_through_another_one_once_it_reports_a_failure()
    {
        var project = RunProject.CreateProject();
        try
        {
            Action? crash = null;
            var queue = Define.DefineService(context => Started(context, value => crash = value), autoStart: false);
            var consumer = Define.DefineService(
                _ => Consuming(),
                autoStart: false,
                needs: new Dictionary<string, Service> { ["queue"] = queue }
            );
            var outcome = await RunAsync(
                project,
                """
                { "cache": "off", "targets": [
                  { "name": "a", "app": { "url": "https://counter.test" }, "needs": { "queue": {} } },
                  { "name": "b", "app": { "url": "https://counter.test" } },
                  { "name": "c", "app": { "url": "https://counter.test" }, "needs": { "consumer": {} } }
                ] }
                """,
                new Dictionary<string, Service> { ["queue"] = queue, ["consumer"] = consumer },
                new InMemoryTest("running test", async session =>
                {
                    if (session.Target == "a")
                    {
                        // Upstream's targets run at once and the failure waits for `c` to use the service. Here they run one after another,
                        // so `c` is left out where upstream interrupts it.
                        crash!();
                        await Forever();
                    }
                }),
                new InMemoryTest("queued test", _ => Task.CompletedTask)
            );

            Assert.Equal(3, outcome.ExitCode);
            Assert.Equal(
                [("APP_UNREACHABLE", "service \"queue\" failed: the queue disconnected")],
                outcome.Report.Run.Errors.Select(error => (error.Code, error.Message))
            );
            Assert.Equal([ResultStatus.Interrupted, ResultStatus.Skipped], StatusesOf(outcome, "a"));
            Assert.Equal([ResultStatus.Passed, ResultStatus.Passed], StatusesOf(outcome, "b"));
            Assert.Equal([ResultStatus.Skipped, ResultStatus.Skipped], StatusesOf(outcome, "c"));
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static async IAsyncEnumerable<object> Consuming()
    {
        await Task.Yield();
        yield return new object();
    }

    private static async IAsyncEnumerable<object> Started(ServiceStartContext context, Action<Action> expose)
    {
        await Task.Yield();
        expose(() => context.Fail(new InvalidOperationException("the queue disconnected")));
        yield return new object();
    }
}
