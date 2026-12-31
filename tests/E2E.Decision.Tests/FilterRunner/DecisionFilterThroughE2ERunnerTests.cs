// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Reports;
using static E2E.Decision.Tests.FilterHelpers;

namespace E2E.Decision.Tests.FilterRunner;

/// <summary>
/// Upstream's <c>describe('decisionFilter through e2e/runner')</c> in <c>tests/filter-runner.test.ts</c>. Upstream calls the runner's
/// <c>list</c> over test files it links to <c>e2e</c>; here <c>HostTestFilters.ExcludeAsync</c>, the seam a host runs the filters through, takes
/// the tests an adapter found by reflection.
/// </summary>
public sealed class DecisionFilterThroughE2ERunnerTests : IDisposable
{
    private readonly List<ChangedRepo> _repos = [];

    public void Dispose()
    {
        foreach (var repo in _repos)
        {
            repo.Dispose();
        }
    }

    private ChangedRepo Repo(Dictionary<string, string> baseFiles, Dictionary<string, string> change)
    {
        var repo = ChangedRepoOf(baseFiles, change);
        _repos.Add(repo);
        return repo;
    }

    private static E2EConfig ConfigOf(ChangedRepo repo, string json) =>
        E2EConfig.Parse(json, Directory.ResolveLinkTarget(repo.Root, true)?.FullName ?? repo.Root, _ => null);

    private static DiscoveredTest Found(string ns, string type, string method) =>
        new($"{ns}.{type}.{method}", ns, type, method, []);

    [Fact]
    public async Task Leaves_out_the_tests_it_rates_unlikely_so_the_runner_accepts_its_scores_along_with_its_exclusions()
    {
        using var repo = Repo(
            new Dictionary<string, string>
            {
                ["tests/Cart/CartTests.cs"] = "class CartTests { void Adds_an_item() {} }\n",
                ["tests/Login/LoginTests.cs"] = "class LoginTests { void Signs_in() {} }\n",
                ["src/Cart.cs"] = "class Cart { const int Total = 1; }\n",
            },
            new Dictionary<string, string> { ["src/Cart.cs"] = "class Cart { const int Total = 2; }\n" }
        );
        var model = ScriptedJudge(text => text.Contains("Signs_in", StringComparison.Ordinal) ? 0.05 : 0.9);
        var selection = await HostTestFilters.ExcludeAsync(
            ConfigOf(repo, "{}"),
            [E2E.Decision.Filter.DecisionFilter(new DecisionFilterOptions { Model = model })],
            repo.Base,
            [Found("App.Tests.Cart", "CartTests", "Adds_an_item"), Found("App.Tests.Login", "LoginTests", "Signs_in")],
            _ => { },
            CancellationToken.None
        );

        // A runner that refused the result would leave nothing out.
        var left = Assert.Single(selection.Excluded);
        Assert.Equal(("App.Tests.Login.LoginTests.Signs_in", "5% likely affected"), (left.Key, left.Value));
        var result = Assert.Single(selection.Results);
        Assert.Equal(ResultStatus.Skipped, result.Status);
        Assert.Equal(new ReportSkip("filtered", "5% likely affected", "decision"), result.Skip);
    }

    [Fact]
    public async Task Sends_a_diff_with_the_configured_secret_in_it_masked()
    {
        const string secret = "deploy-key-83910";
        static string Source(int retries) => $"export const key = '{secret}';\nexport const retries = {retries};\n";
        using var repo = Repo(
            new Dictionary<string, string>
            {
                ["tests/Login/LoginTests.cs"] = "class LoginTests { void Signs_in() {} }\n",
                ["src/deploy.ts"] = Source(1),
            },
            new Dictionary<string, string> { ["src/deploy.ts"] = Source(2) }
        );
        var model = ScriptedJudge(_ => 0.9);
        var config = ConfigOf(repo, JsonSerializer.Serialize(new { secrets = new { deployKey = secret } }));
        await HostTestFilters.ExcludeAsync(
            config,
            [E2E.Decision.Filter.DecisionFilter(new DecisionFilterOptions { Model = model })],
            repo.Base,
            [Found("App.Tests.Login", "LoginTests", "Signs_in")],
            _ => { },
            CancellationToken.None
        );
        var request = Assert.Single(model.Requests);
        var diff = request.State!.Value.GetProperty("diff").GetString()!;
        Assert.Contains(
            " export const key = '<secret:deployKey>';\n-export const retries = 1;\n+export const retries = 2;\n",
            diff,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(secret, request.State!.Value.GetRawText(), StringComparison.Ordinal);
    }
}
