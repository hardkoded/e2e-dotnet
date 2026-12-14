// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.UploadPaths;

/// <summary>
/// The path policy the upload and the MCP screenshot share, ported from the <c>projectEntry</c> describe of upstream
/// <c>upload-paths.test.ts</c>: a path a model named is judged by the names the filesystem gives it.
/// </summary>
public sealed class ProjectEntryTests : IDisposable
{
    private readonly string _baseDirectory = Directory.CreateTempSubdirectory("e2e-project-entry-").FullName;
    private readonly string _root;
    private readonly bool _linked;

    public ProjectEntryTests()
    {
        _root = Path.Combine(_baseDirectory, "project");
        Directory.CreateDirectory(Path.Combine(_root, "fixtures"));
        try
        {
            File.CreateSymbolicLink(Path.Combine(_baseDirectory, "probe"), _root);
            _linked = true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            // Windows without the privilege to link: the symlink tests return early.
            _linked = false;
        }
    }

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (var locked in Directory.GetDirectories(_root, "locked-*"))
            {
                File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Directory.Delete(_baseDirectory, recursive: true);
    }

    /// <summary>Upstream stubs <c>realpathSync.native</c> to answer as NTFS does for 8.3 names, which .NET cannot do; the 8.3 names are covered by the upload test of the same kind, on Windows.</summary>
    [Fact]
    public void Partial_Judges_a_path_the_upload_and_screenshot_policies_share_by_its_on_disk_names()
    {
        Assert.Equal(
            ProjectEntryKind.Hidden,
            Paths.ProjectEntry(_root, Path.Combine(_root, "fixtures", ".hidden", "shot.png")).Kind
        );
        Assert.Equal(
            ProjectEntryKind.Outside,
            Paths.ProjectEntry(_root, Path.Combine(_root, "..", "outside.png")).Kind
        );
        Assert.Equal(ProjectEntryKind.Outside, Paths.ProjectEntry(_root, _root).Kind);
        Assert.Equal(
            new ProjectEntry(
                ProjectEntryKind.Inside,
                Path.Combine(Paths.OnDiskPath(_root), "fixtures", "shots", "new.png"),
                Path.Combine("fixtures", "shots", "new.png")
            ),
            Paths.ProjectEntry(_root, Path.Combine(_root, "fixtures", "shots", "new.png"))
        );
    }

    [Fact]
    public void Cannot_resolve_a_path_whose_symlinks_it_could_not_follow_so_nothing_is_written_through_them()
    {
        if (!_linked)
        {
            return;
        }

        var chain = Directory.CreateDirectory(Path.Combine(_root, "chain-" + Guid.NewGuid().ToString("N"))).FullName;
        File.CreateSymbolicLink(Path.Combine(chain, "link41"), Path.Combine(_baseDirectory, "escaped.png"));
        for (var hop = 40; hop >= 0; hop--)
        {
            File.CreateSymbolicLink(Path.Combine(chain, $"link{hop}"), Path.Combine(chain, $"link{hop + 1}"));
        }

        File.CreateSymbolicLink(Path.Combine(chain, "loop.png"), Path.Combine(chain, "loop.png"));

        Assert.Equal(ProjectEntryKind.Unresolvable, Paths.ProjectEntry(_root, Path.Combine(chain, "link0")).Kind);
        Assert.Equal(ProjectEntryKind.Unresolvable, Paths.ProjectEntry(_root, Path.Combine(chain, "loop.png")).Kind);
        Assert.Equal(
            ProjectEntryKind.Unresolvable,
            Paths.ProjectEntry(_root, Path.Combine(_root, "bad\0name.png")).Kind
        );
    }

    [Fact]
    public void Cannot_resolve_a_path_below_a_directory_it_cannot_search_since_what_is_there_cannot_be_checked()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            return;
        }

        var locked = Directory.CreateDirectory(Path.Combine(_root, "locked-" + Guid.NewGuid().ToString("N"))).FullName;
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        Assert.Equal(ProjectEntryKind.Unresolvable, Paths.ProjectEntry(_root, Path.Combine(locked, "shot.png")).Kind);
    }

    [Fact]
    public void Follows_a_dangling_link_s_dot_dot_from_where_the_directory_symlink_before_it_leads_as_the_os_does()
    {
        if (!_linked)
        {
            return;
        }

        var project = Directory.CreateDirectory(Path.Combine(_root, "dots-" + Guid.NewGuid().ToString("N"))).FullName;
        var sep = Path.DirectorySeparatorChar;
        Directory.CreateDirectory(Path.Combine(project, "exports", "final"));
        File.CreateSymbolicLink(Path.Combine(project, "latest"), Path.Combine(project, "exports", "final"));
        File.CreateSymbolicLink(Path.Combine(project, "new-alias.png"), string.Join(sep, "latest", "..", "new.png"));
        var followed = Paths.ProjectEntry(_root, Path.Combine(project, "new-alias.png"));
        Assert.Equal(ProjectEntryKind.Inside, followed.Kind);
        Assert.Equal(Path.Combine(Paths.OnDiskPath(project), "exports", "new.png"), followed.OnDisk);

        File.CreateSymbolicLink(Path.Combine(project, "up"), _baseDirectory);
        File.CreateSymbolicLink(
            Path.Combine(project, "escape-alias.png"),
            string.Join(sep, "up", "project", "..", "..", "escaped.png")
        );
        Assert.Equal(
            ProjectEntryKind.Outside,
            Paths.ProjectEntry(_root, Path.Combine(project, "escape-alias.png")).Kind
        );

        File.WriteAllText(Path.Combine(project, "file.txt"), "x");
        File.CreateSymbolicLink(
            Path.Combine(project, "through-file.png"),
            string.Join(sep, "file.txt", "..", "new.png")
        );
        Assert.Equal(
            ProjectEntryKind.Unresolvable,
            Paths.ProjectEntry(_root, Path.Combine(project, "through-file.png")).Kind
        );
        File.CreateSymbolicLink(Path.Combine(project, "as-directory.png"), "file.txt" + sep);
        Assert.Equal(
            ProjectEntryKind.Unresolvable,
            Paths.ProjectEntry(_root, Path.Combine(project, "as-directory.png")).Kind
        );
        File.CreateSymbolicLink(Path.Combine(project, "file-dot.png"), string.Join(sep, "file.txt", "."));
        Assert.Equal(
            ProjectEntryKind.Unresolvable,
            Paths.ProjectEntry(_root, Path.Combine(project, "file-dot.png")).Kind
        );
        // A check that only asks where a path could lead still follows both links' text.
        Assert.Equal(
            Path.Combine(project, "file.txt"),
            Paths.RealPathOfExisting(Path.Combine(project, "as-directory.png"))
        );
        Assert.Equal(
            Path.Combine(project, "new.png"),
            Paths.RealPathOfExisting(Path.Combine(project, "through-file.png"))
        );
    }
}
