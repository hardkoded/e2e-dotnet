// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.Services.ServerHelpers;

namespace E2E.Tests.Services;

/// <summary>Upstream's <c>describe('the start context of a service')</c> in <c>services.test.ts</c>.</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class TheStartContextOfAServiceTests
{
    // Partial: the `e2e run` output part has no counterpart (the port has no run command), and a basic-auth password is registered as `<target>.basicAuth.password`.
    [Fact]
    public async Task Partial_Gives_a_service_the_project_root_and_the_runner_environment_and_redacts_the_secrets_in_its_notices()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var config = E2EConfig
            .Parse(
                """
                { "secrets": { "apiToken": "tok-svc-7731" }, "targets": [
                  { "name": "local", "platform": "web", "app": { "url": "http://127.0.0.1:4173" } },
                  { "name": "staging", "platform": "web", "app": { "url": "https://staging.example.com",
                    "basicAuth": { "username": "qa", "password": "pw-basic-4821" } } } ] }
                """,
                dir,
                name => name == "E2E_TARGET" ? "local" : null
            )
            .WithService("seed", Define.DefineService(Seeding));
        var notices = new List<string>();
        using var subscription = Notices(notices);
        var env = new Dictionary<string, string?>(PreparedEngines.ProcessEnvironment(), StringComparer.Ordinal)
        {
            ["CI"] = "",
            ["SEED_USER"] = "ada",
        };

        var outcome = await RunInProcess(config, env);

        Assert.Empty(RunErrors(outcome));
        Assert.Contains(
            $"service:service(seed):Info: seeded {config.ProjectRoot} for ada with token <secret:apiToken> behind <secret:staging.basicAuth.password>",
            notices
        );
    }

    [Theory]
    [InlineData("an error", "APP_UNREACHABLE", "service \"queue\" failed: the queue disconnected")]
    [InlineData("a test error", "APP_UNREACHABLE", "service \"queue\" failed: the queue disconnected")]
    [InlineData("a config error", "INVALID_CONFIG", "service \"queue\": the queue has no topic")]
    public async Task Fails_the_run_once_when_a_service_reports_an_error_after_it_starts_and_ignores_a_report_before_it_starts(
        string kind,
        string code,
        string message
    )
    {
        Exception cause = kind switch
        {
            "a test error" => new TestException("ASSERTION_FAILED", "the queue disconnected"),
            "a config error" => new ConfigurationException("INVALID_CONFIG", "the queue has no topic"),
            _ => new InvalidOperationException("the queue disconnected"),
        };
        Action? crash = null;
        var queue = Define.DefineService(context =>
        {
            context.Fail(new InvalidOperationException("reported before the queue started"));
            crash = () =>
            {
                context.Fail(cause);
                context.Fail(new InvalidOperationException("reported again"));
            };
            return Once(new object());
        });

        var outcome = await Runner.RunDiscoveredAsync(ServerConfig(("queue", queue)), [Passes], _ =>
        {
            crash!();
            return Task.CompletedTask;
        });

        Assert.Equal([(code, message)], RunErrors(outcome));
        Assert.Equal(RunStatus.Failed, outcome.Status);
    }

    private static async IAsyncEnumerable<object> Seeding(ServiceStartContext context)
    {
        context.Notice(
            $"seeded {context.ProjectRoot} for {context.Env["SEED_USER"]} with token tok-svc-7731 behind pw-basic-4821"
        );
        await Task.Yield();
        yield return new object();
    }

    private static async IAsyncEnumerable<object> Once(object value)
    {
        await Task.Yield();
        yield return value;
    }
}
