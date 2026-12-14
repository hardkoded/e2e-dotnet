// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using PolicyDecision = E2E.Reports.PolicyDecision;

namespace E2E.Tests.UploadPaths;

/// <summary>
/// The upload policy, ported from upstream <c>upload-paths.test.ts</c>: a model-named path reaches the engine only when it is a regular
/// file inside the project root and not hidden. Everything else fails closed, with the code that says whether the path was refused or
/// merely wrong, and every refusal and the final allow is recorded on the step.
/// </summary>
public sealed class AuthorizeUploadPathsTests : IDisposable
{
    private readonly string _baseDirectory = Directory.CreateTempSubdirectory("e2e-upload-").FullName;
    private readonly string _root;
    private readonly string _outside;
    private readonly bool _linked;

    public AuthorizeUploadPathsTests()
    {
        _root = Path.Combine(_baseDirectory, "project");
        _outside = Path.Combine(_baseDirectory, "outside.txt");
        Directory.CreateDirectory(Path.Combine(_root, "fixtures", ".hidden"));
        File.WriteAllText(Path.Combine(_root, "fixtures", "a.txt"), "a");
        File.WriteAllText(Path.Combine(_root, "fixtures", ".hidden", "b.txt"), "b");
        File.WriteAllText(Path.Combine(_root, ".env"), "SECRET=1");
        File.WriteAllText(_outside, "outside");
        try
        {
            File.CreateSymbolicLink(Path.Combine(_root, "fixtures", "link.txt"), _outside);
            File.CreateSymbolicLink(
                Path.Combine(_root, "fixtures", "alias.txt"),
                Path.Combine(_root, "fixtures", "a.txt")
            );
            File.CreateSymbolicLink(Path.Combine(_root, "fixtures", "env-link.txt"), Path.Combine(_root, ".env"));
            File.CreateSymbolicLink(
                Path.Combine(_root, "fixtures", "dangling-outside.txt"),
                Path.Combine(_baseDirectory, "missing-outside.txt")
            );
            File.CreateSymbolicLink(
                Path.Combine(_root, "fixtures", "dangling-hidden.txt"),
                Path.Combine(_root, ".env-missing")
            );
            File.CreateSymbolicLink(
                Path.Combine(_root, "fixtures", "dangling-inside.txt"),
                Path.Combine(_root, "fixtures", "missing-inside.txt")
            );
            _linked = true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            // Windows without the privilege to link: the symlink entry is left out of the refusal test.
        }
    }

    public void Dispose() => Directory.Delete(_baseDirectory, recursive: true);

    [Fact]
    public void Resolves_project_relative_paths_to_regular_files_inside_the_root_keeps_them_as_given_and_records_the_allow()
    {
        var host = new RecordingHost();

        var authorized = E2E.UploadPaths.AuthorizeUploadPaths(host, ["fixtures/a.txt"], _root);

        Assert.Equal(["fixtures/a.txt"], authorized.Given);
        Assert.Equal([Path.Combine(_root, "fixtures", "a.txt")], authorized.Resolved);
        Assert.Equal(["upload.path allowed"], host.Recorded);
    }

    [Fact]
    public void Uploads_an_in_project_symlink_to_a_file_by_its_own_path_so_the_file_keeps_the_name_the_step_gave()
    {
        if (!_linked)
        {
            return;
        }

        var host = new RecordingHost();

        var authorized = E2E.UploadPaths.AuthorizeUploadPaths(host, ["fixtures/alias.txt"], _root);

        Assert.Equal(["fixtures/alias.txt"], authorized.Given);
        Assert.Equal([Path.Combine(_root, "fixtures", "alias.txt")], authorized.Resolved);
        Assert.Equal(["upload.path allowed"], host.Recorded);
    }

    [Fact]
    public void Refuses_a_path_that_leaves_the_project_by_dots_or_by_a_symlink_and_records_the_refusal()
    {
        string[] given = _linked
            ? ["../outside.txt", _outside, "fixtures/link.txt", "fixtures/dangling-outside.txt"]
            : ["../outside.txt", _outside];
        foreach (var path in given)
        {
            var (code, recorded) = Authorize([path]);

            Assert.Equal("POLICY_DENIED", code);
            Assert.Equal(["upload.path denied POLICY_DENIED"], recorded);
        }
    }

    [Fact]
    public void Refuses_hidden_files_and_anything_under_a_hidden_directory_through_symlinks_too()
    {
        string[] given = _linked
            ? [".env", "fixtures/.hidden/b.txt", "fixtures/env-link.txt", "fixtures/dangling-hidden.txt"]
            : [".env", "fixtures/.hidden/b.txt"];
        foreach (var path in given)
        {
            var (code, recorded) = Authorize([path]);

            Assert.Equal("POLICY_DENIED", code);
            Assert.Equal(["upload.path denied POLICY_DENIED"], recorded);
        }
    }

    /// <summary>Upstream stubs <c>realpathSync.native</c> to answer as NTFS does for 8.3 names, which .NET cannot do; this runs against a real short name, on Windows only.</summary>
    [Fact]
    public void Partial_Checks_dot_segments_on_the_names_the_filesystem_gives_not_the_names_as_typed()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var short_ = ShortName(Path.Combine(_root, ".env"));
        if (short_ is null || short_.StartsWith('.'))
        {
            return;
        }

        var (code, recorded) = Authorize([short_]);

        Assert.Equal("POLICY_DENIED", code);
        Assert.Equal(["upload.path denied POLICY_DENIED"], recorded);
    }

    [Fact]
    public void Reports_a_missing_file_or_a_directory_as_a_wrong_argument_not_a_policy_refusal_recording_nothing()
    {
        string[] given = _linked
            ? ["fixtures/missing.txt", "fixtures/dangling-inside.txt", "fixtures"]
            : ["fixtures/missing.txt", "fixtures"];
        foreach (var path in given)
        {
            var (code, recorded) = Authorize([path]);

            Assert.Equal("INVALID_ARGUMENT", code);
            Assert.Empty(recorded);
        }
    }

    [Fact]
    public void Reports_a_name_the_filesystem_cannot_resolve_as_a_wrong_argument_recording_no_policy_refusal()
    {
        foreach (var path in new[] { "fixtures/bad\0name.txt", $"fixtures/{new string('x', 300)}.txt" })
        {
            var (code, recorded) = Authorize([path]);

            Assert.Equal("INVALID_ARGUMENT", code);
            Assert.Empty(recorded);
        }
    }

    /// <summary>Upstream also passes a bare string where the list belongs; the typed port has no such input, so a missing list stands in for it.</summary>
    [Fact]
    public void Partial_Requires_a_non_empty_list_of_non_empty_strings_bounded()
    {
        Assert.Equal("INVALID_ARGUMENT", Authorize([]).Code);
        Assert.Equal("INVALID_ARGUMENT", Authorize(["fixtures/a.txt", ""]).Code);
        Assert.Equal("INVALID_ARGUMENT", Authorize(null).Code);
        Assert.Equal("INVALID_ARGUMENT", Authorize([.. Enumerable.Repeat("fixtures/a.txt", 17)]).Code);
    }

    [Fact]
    public void Resolves_a_sample_name_to_e2e_s_own_file_outside_the_project_kept_as_given()
    {
        var host = new RecordingHost();

        var authorized = E2E.UploadPaths.AuthorizeUploadPaths(
            host,
            ["sample:photo.png", "sample:document.pdf", "sample:empty.txt"],
            _root
        );

        Assert.Equal(["sample:photo.png", "sample:document.pdf", "sample:empty.txt"], authorized.Given);
        var png = File.ReadAllBytes(authorized.Resolved[0]);
        var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(authorized.Resolved[1]));
        Assert.Equal("PNG", Encoding.Latin1.GetString(png, 1, 3));
        Assert.StartsWith("%PDF-1.4", pdf, StringComparison.Ordinal);
        Assert.Matches(@"startxref\n\d+\n%%EOF\n$", pdf);
        Assert.Empty(File.ReadAllBytes(authorized.Resolved[2]));
        Assert.All(authorized.Resolved, file => Assert.False(file.StartsWith(_root, StringComparison.Ordinal)));
        Assert.Equal(["upload.path allowed"], host.Recorded);
    }

    [Fact]
    public void Names_the_samples_for_an_unknown_sample_never_for_a_missing_project_file_a_step_may_have_named()
    {
        var sampleError = Assert.ThrowsAny<E2EException>(() =>
            E2E.UploadPaths.AuthorizeUploadPaths(new RecordingHost(), ["sample:video.mp4"], _root)
        );
        Assert.Equal("INVALID_ARGUMENT", sampleError.Code);
        Assert.Contains(
            "sample:photo.png, sample:photo.jpg, sample:document.pdf",
            sampleError.Message,
            StringComparison.Ordinal
        );

        var missingError = Assert.ThrowsAny<E2EException>(() =>
            E2E.UploadPaths.AuthorizeUploadPaths(new RecordingHost(), ["fixtures/invoice.pdf"], _root)
        );
        Assert.Equal("INVALID_ARGUMENT", missingError.Code);
        Assert.Equal("no file at \"fixtures/invoice.pdf\" under the project root", missingError.Message);
    }

    [Fact]
    public void Checks_every_path_before_any_is_accepted()
    {
        var (code, recorded) = Authorize(["fixtures/a.txt", ".env"]);

        Assert.Equal("POLICY_DENIED", code);
        Assert.Equal(["upload.path denied POLICY_DENIED"], recorded);
    }

    // The 8.3 short name of a file, as `cmd` prints it; null where there is none.
    private static string? ShortName(string file)
    {
        using var process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("cmd.exe")
            {
                ArgumentList =
                {
                    "/d",
                    "/c",
                    "for",
                    "%I",
                    "in",
                    "(" + Path.GetFileName(file) + ")",
                    "do",
                    "@echo",
                    "%~sI",
                },
                WorkingDirectory = Path.GetDirectoryName(file)!,
                RedirectStandardOutput = true,
            }
        );
        var output = process?.StandardOutput.ReadToEnd().Trim();
        process?.WaitForExit();
        return string.IsNullOrEmpty(output) ? null : Path.GetFileName(output);
    }

    // Runs the policy against a recording host; returns the code it threw and what it recorded.
    private (string? Code, string[] Recorded) Authorize(IReadOnlyList<string?>? paths)
    {
        var host = new RecordingHost();
        try
        {
            E2E.UploadPaths.AuthorizeUploadPaths(host, paths, _root);
            return (null, [.. host.Recorded]);
        }
        catch (E2EException error)
        {
            return (error.Code, [.. host.Recorded]);
        }
    }

    private sealed class RecordingHost : IUploadPolicyHost
    {
        public List<string> Recorded { get; } = [];

        public void RecordPolicy(string name, PolicyDecision decision, string? code = null) =>
            Recorded.Add(
                string.Join(
                    ' ',
                    new[] { name, decision.ToString().ToLowerInvariant(), code }.Where(part => part is not null)
                )
            );
    }
}
