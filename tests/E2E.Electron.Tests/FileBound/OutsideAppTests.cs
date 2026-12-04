// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Bound = E2E.Electron.FileBound;

namespace E2E.Electron.Tests.FileBound;

/// <summary>Ported from <c>describe('outsideApp')</c> in upstream's <c>packages/electron/tests/unit/file-bound.test.ts</c>.</summary>
public sealed class OutsideAppTests(BoundFixture fixture) : IClassFixture<BoundFixture>
{
    [Fact]
    public void Passes_the_apps_own_pages_and_every_location_that_is_no_local_file()
    {
        Assert.Null(Bound.OutsideApp(fixture.Page, fixture.App));
        Assert.Null(Bound.OutsideApp($"{fixture.Page}?tab=2#top", fixture.App));
        foreach (
            var location in new[]
            {
                "https://example.com/",
                "about:blank",
                "data:text/html,hi",
                "app://bundle/index.html",
                "",
            }
        )
        {
            Assert.Null(Bound.OutsideApp(location, fixture.App));
        }
    }

    [Fact]
    public void Refuses_a_local_file_outside_the_apps_directory_however_the_path_gets_there()
    {
        Assert.Matches(
            @"left the app's directory for file://.*secret\.txt",
            Bound.OutsideApp(BoundFixture.FileUrl(Path.Combine(fixture.Root, "secret.txt")), fixture.App)
        );
        Assert.Matches(
            "outside it",
            Bound.OutsideApp(BoundFixture.FileUrl(Path.Combine(fixture.App, "..", "secret.txt")), fixture.App)
        );
        Assert.Matches(
            "outside it",
            Bound.OutsideApp(BoundFixture.FileUrl($"{fixture.App}-sibling/index.html"), fixture.App)
        );
        File.CreateSymbolicLink(Path.Combine(fixture.App, "link.txt"), Path.Combine(fixture.Root, "secret.txt"));
        Assert.Matches(
            "outside it",
            Bound.OutsideApp(BoundFixture.FileUrl(Path.Combine(fixture.App, "link.txt")), fixture.App)
        );
    }

    [Fact]
    public void Refuses_every_local_file_when_the_apps_directory_is_not_known()
    {
        Assert.Matches("not known", Bound.OutsideApp(fixture.Page, null));
        Assert.Null(Bound.OutsideApp("https://example.com/", null));
    }
}
