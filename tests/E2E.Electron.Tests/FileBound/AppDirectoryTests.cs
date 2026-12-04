// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Bound = E2E.Electron.FileBound;

namespace E2E.Electron.Tests.FileBound;

/// <summary>Ported from <c>describe('appDirectory')</c> in upstream's <c>packages/electron/tests/unit/file-bound.test.ts</c>.</summary>
public sealed class AppDirectoryTests(BoundFixture fixture) : IClassFixture<BoundFixture>
{
    private string App => fixture.App;

    private string Page => fixture.Page;

    [Fact]
    public void Is_what_the_main_process_reports_else_the_declared_app_path_else_where_the_first_local_page_is()
    {
        Assert.Equal(App, Bound.AppDirectory(new(App, "/elsewhere", Page, App)));
        Assert.Equal(App, Bound.AppDirectory(new(null, App, Page, App)));
        Assert.Equal(App, Bound.AppDirectory(new(null, Path.Combine(App, "main.js"), Page, App)));
        Assert.Equal(Path.Combine(App, "renderer"), Bound.AppDirectory(new(null, null, Page, App)));
    }

    [Fact]
    public void Is_the_package_a_declared_main_script_is_in_past_a_manifest_that_only_sets_the_module_type_though_the_main_process_reports_the_scripts_own_directory()
    {
        var script = Path.Combine(App, "out", "main", "index.js");
        var reported = Path.Combine(App, "out", "main");
        Assert.Equal(App, Bound.AppDirectory(new(reported, script, Page, App)));
        Assert.Null(Bound.OutsideApp(Page, Bound.AppDirectory(new(reported, script, Page, App))));
    }

    [Fact]
    public void Looks_for_a_main_scripts_package_no_higher_than_the_project_whose_root_may_sit_under_another_package()
    {
        // A project with no manifest of its own beside its script, inside a directory that has one (a home directory, a monorepo).
        var project = Path.Combine(App, "loose");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "main.js"), "");
        Assert.Equal(project, Bound.AppDirectory(new(project, Path.Combine(project, "main.js"), Page, project)));
        Assert.Matches("outside it", Bound.OutsideApp(BoundFixture.FileUrl(Path.Combine(App, "main.js")), project));
    }

    [Fact]
    public void Is_the_archive_an_app_path_names_as_Electron_reports_it_not_the_package_it_sits_in()
    {
        var archive = Path.Combine(App, "releases", "app.asar");
        Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
        File.WriteAllText(archive, "");
        Assert.Equal(archive, Bound.AppDirectory(new(archive, archive, Page, App)));
        Assert.Matches("outside it", Bound.OutsideApp(Page, archive));
    }

    [Fact]
    public void Is_the_archive_a_packaged_app_shows_its_first_page_from_and_nothing_for_an_app_that_shows_no_local_page()
    {
        var archive = Path.Combine(fixture.Root, "Resources", "app.asar");
        Assert.Equal(
            archive,
            Bound.AppDirectory(new(null, null, BoundFixture.FileUrl(Path.Combine(archive, "dist", "index.html")), App))
        );
        Assert.Null(Bound.AppDirectory(new(null, null, "http://localhost:3000/", App)));
    }
}
