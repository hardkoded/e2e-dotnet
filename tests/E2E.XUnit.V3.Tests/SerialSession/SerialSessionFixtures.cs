// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Xunit.Sdk;
using Xunit.v3;

namespace E2E.XUnit.V3.Tests.SerialSession;

/// <summary>Orders the members of a serial fixture by name, so a test can say which one comes first.</summary>
public sealed class NameTestMethodOrderer : ITestMethodOrderer
{
    public IReadOnlyCollection<TTestMethod?> OrderTestMethods<TTestMethod>(
        IReadOnlyCollection<TTestMethod?> testMethods
    )
        where TTestMethod : ITestMethod =>
        [.. testMethods.OrderBy(method => method?.MethodName, StringComparer.Ordinal)];
}

/// <summary>Where the serial fixture of the nested run writes its results, so the parent test reads the report of the run it started.</summary>
internal static class SerialSessionResults
{
    private const string RootVariable = "E2E_SERIAL_SESSION_ROOT";

    // The nested run is a process of its own: it finds the directory its parent chose through the environment it inherits.
    private static readonly string Root = ChooseRoot();

    private static string ChooseRoot()
    {
        var inherited = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(inherited))
        {
            return inherited;
        }

        var root = Path.Combine(Path.GetTempPath(), "e2e-serial-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(RootVariable, root);
        return root;
    }

    public static string Results => Path.Combine(Root, "results");

    public static string ReportPath => Path.Combine(Root, "report.json");

    public static string MarkerOf(string name) => Path.Combine(Root, name);

    public static void Prepare() => _ = Root;

    public static void Clear()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

[Serial]
[TestMethodOrderer(typeof(NameTestMethodOrderer))]
public sealed class SerialFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override string? ResultsDirectory => SerialSessionResults.Results;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Fact(Explicit = true)]
    public async Task A_opens_the_page()
    {
        await Screen.NavigateAsync("/wizard");
        await Expect.That(Screen.GetByLabel("Workspace name")).ToBeVisibleAsync();
    }

    [Fact(Explicit = true)]
    public async Task B_sees_the_page_the_first_opened()
    {
        await Expect.That(Screen.GetByLabel("Workspace name")).ToBeVisibleAsync();
    }

    [Fact(Explicit = true)]
    public void C_fails() => Assert.Fail("the serial group fails here");

    [Fact(Explicit = true)]
    public void D_is_skipped_after_the_failure() => File.WriteAllText(SerialSessionResults.MarkerOf("d-ran"), "");
}
