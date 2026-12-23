// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.TUnit;

namespace E2E.TUnit.Sample;

/// <summary>
/// The tests of <c>samples/E2E.Sample</c>, written for TUnit. They drive the Ledger demo in <c>site/server.cs</c>, which <see cref="Config"/> starts on http://localhost:5197.
/// The app keeps its data in memory, so the tests only read and check its structure.
/// </summary>
public sealed class LedgerTests : E2ETest
{
    // The site is a server() service, which code declares. To drive it with the e2e CLI, start it yourself first:
    // dotnet run --file site/server.cs --urls http://localhost:5197
    private static readonly E2EConfig Ledger = E2EConfig
        .Discover()
        .WithService(
            "ledger",
            Define.Server(
                new ServerOptions
                {
                    Executable = "dotnet",
                    Args = ["run", "--file", "site/server.cs", "--urls", "http://localhost:5197"],
                    Host = "localhost",
                    Port = 5197,
                    ReuseExisting = true,
                }
            )
        );

    protected override E2EConfig Config => Ledger;

    [Test]
    public async Task The_dashboard_links_to_the_transaction_register()
    {
        await Screen.NavigateAsync("/");
        await Expect.That(Screen.GetByRole("heading", "Dashboard")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("demo-banner")).ToContainTextAsync("Local demo");
        await Expect.That(Screen.GetByText("Net worth")).ToBeVisibleAsync();

        await Screen.GetByRole("link", "Transactions").ClickAsync();
        await Expect.That(Screen.GetByRole("heading", "Transactions")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("button", "Filter")).ToBeVisibleAsync();
    }

    [Test]
    [Category("RealModel")]
    public async Task An_agent_filters_the_register_by_category()
    {
        await Screen.NavigateAsync("/transactions");
        await Agent.ActAsync("filter the register to show only the Groceries category");
        await Agent.AssertAsync(
            "every transaction listed is in the Groceries category, or the register says no transactions match"
        );
        await Expect.That(Screen.GetByRole("heading", "Transactions")).ToBeVisibleAsync();
    }
}
