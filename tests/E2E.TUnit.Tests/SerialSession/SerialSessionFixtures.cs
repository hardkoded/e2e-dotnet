// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.TUnit.Tests.SerialSession;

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
[NotInParallel]
public sealed class SerialFixture : E2E.TUnit.E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override string? ResultsDirectory => SerialSessionResults.Results;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test, Explicit]
    public async Task A_opens_the_page()
    {
        await Screen.NavigateAsync("/wizard");
        await Expect.That(Screen.GetByLabel("Workspace name")).ToBeVisibleAsync();
    }

    [Test, Explicit, DependsOn(nameof(A_opens_the_page))]
    public async Task B_sees_the_page_the_first_opened()
    {
        await Expect.That(Screen.GetByLabel("Workspace name")).ToBeVisibleAsync();
    }

    [Test, Explicit, DependsOn(nameof(B_sees_the_page_the_first_opened))]
    public void C_fails() => throw new InvalidOperationException("the serial group fails here");

    [Test, Explicit, DependsOn(nameof(C_fails), ProceedOnFailure = true)]
    public void D_is_skipped_after_the_failure() => File.WriteAllText(SerialSessionResults.MarkerOf("d-ran"), "");
}
