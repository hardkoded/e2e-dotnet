// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.Telemetry;

/// <summary><c>describe('runsFromCheckout')</c> of upstream <c>tests/unit/telemetry.test.ts</c>.</summary>
public sealed class RunsFromCheckoutTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-checkout-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Is_true_only_where_the_CLI_source_sits_above_the_build_this_repository_not_an_install_or_an_unpacked_package()
    {
        // The real thing: this test runs from the checkout, whose src/E2E.Cli/E2E.Cli.csproj is above the test build.
        Assert.True(Checkout.RunsFromCheckout(AppContext.BaseDirectory));

        // A tool installed under the NuGet store, or unpacked anywhere else, ships the assemblies without the project file.
        foreach (
            var packageDir in new[]
            {
                ".dotnet/tools/.store/e2e.cli/1.0.0/e2e.cli/1.0.0/tools/net10.0/any",
                "opt/e2e/tools",
            }
        )
        {
            var tools = Path.Combine(_root, packageDir);
            Directory.CreateDirectory(tools);
            File.WriteAllText(Path.Combine(tools, "E2E.Cli.dll"), "");
            Assert.False(Checkout.RunsFromCheckout(tools));
        }

        // The same layout with the source above it is a checkout, wherever it lives.
        var source = Path.Combine(_root, "opt", "e2e", "src", "E2E.Cli");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "E2E.Cli.csproj"), "");
        Assert.True(Checkout.RunsFromCheckout(Path.Combine(_root, "opt", "e2e", "tools")));
        Assert.False(
            Checkout.RunsFromCheckout(Path.Combine(_root, "does-not-exist-" + Guid.NewGuid().ToString("N"), "bin"))
        );
    }
}
