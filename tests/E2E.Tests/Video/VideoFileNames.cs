// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Video;

/// <summary>Where an in-tree engine wrote a <see cref="VideoFile"/>: the file its <see cref="Blob"/> reads, and that file's name under a <c>video</c> directory.</summary>
internal static class VideoFileNames
{
    public static string Relative(this VideoFile file) => "video/" + Path.GetFileName(file.Data.SourceFile);

    public static string Absolute(this VideoFile file) => file.Data.SourceFile!;
}
